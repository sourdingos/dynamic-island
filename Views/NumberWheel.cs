using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a number on a drum (hours, minutes, seconds): the next one is seen above it, the one before below. The mouse
/// wheel over it, a drag, a click on a neighbour, the arrows or typed digits change it; it goes round past its ends.
/// A RangeBase, so everything on the island that leaves a slider alone leaves this alone too.
/// </summary>
public sealed class NumberWheel : RangeBase
{
    /// <summary>What a notch of the mouse wheel adds (it stops on multiples of it); with Ctrl it is always one.</summary>
    public int Step { get; set; } = 1;
    /// <summary>The size of the digits; everything else follows from it.</summary>
    public double Digits { get; set; } = 28;
    /// <summary>The colours by their names in the resources: the digits, and the plate behind the middle one.</summary>
    public string Ink { get; set; } = "Fg";
    public string Plate { get; set; } = "ChipBg";
    /// <summary>A leading zero ("05").</summary>
    public bool TwoDigits { get; set; } = true;

    /// <summary>Two digits were typed, or an arrow left or right: on to the next one (+1) or back (-1).</summary>
    public event Action<int>? Leave;

    private double _at, _to;                   // where the drum stands and where it goes, in numbers, not brought back into the range
    private bool _turning, _pressed, _dragged;
    private double _pressY, _pressAt;
    private TimeSpan _last;
    private int _typed = -1;                   // the first digit typed, waiting for a second
    private long _typedAt;
    private double _notches;

    static NumberWheel()
    {
        FocusableProperty.OverrideMetadata(typeof(NumberWheel), new FrameworkPropertyMetadata(true));
        MaximumProperty.OverrideMetadata(typeof(NumberWheel), new FrameworkPropertyMetadata(59.0));
    }

    public NumberWheel()
    {
        Cursor = Cursors.SizeNS;
        FocusVisualStyle = null;
        MouseEnter += (_, _) => InvalidateVisual();
        MouseLeave += (_, _) => InvalidateVisual();
        GotKeyboardFocus += (_, _) => { _typed = -1; InvalidateVisual(); };
        LostKeyboardFocus += (_, _) => { _typed = -1; InvalidateVisual(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) { Stop(); _at = _to; } };
    }

    private double RowHeight => Math.Round(Digits * 1.3);
    private int Count => (int)(Maximum - Minimum) + 1;
    private int Wrap(double n) { int c = Count, m = (int)Math.Round(n) % c; return (int)Minimum + (m < 0 ? m + c : m); }

    public int Number { get => (int)Value; set => Value = value; }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        double n = newValue - Minimum;
        if (Wrap(_to) != (int)newValue)
        {
            // set from outside: the nearer way round
            double way = (n - _to) % Count;
            if (way > Count / 2.0) way -= Count;
            if (way < -Count / 2.0) way += Count;
            _to += way;
        }
        Turn();
    }

    /// <summary>By so many numbers, the way the user turned it.</summary>
    private void By(double n)
    {
        _to = Math.Round(_to) + n;
        int v = Wrap(_to);
        if (v == (int)Value) Turn(); else Value = v;
    }

    protected override Size MeasureOverride(Size avail) => new(Math.Ceiling(Digits * 1.5), RowHeight * 3);

    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, row = RowHeight, mid = h / 2;
        bool on = IsMouseOver || IsKeyboardFocused || _dragged;
        if (TryFindResource(Plate) is Brush plate)
        {
            dc.PushOpacity(on ? 1 : 0.6);
            dc.DrawRoundedRectangle(plate, null, new Rect(0, mid - row / 2, w, row), row * 0.3, row * 0.3);
            dc.Pop();
        }
        if (IsKeyboardFocused && TryFindResource("AccentBlue") is Brush ring)
            dc.DrawRoundedRectangle(null, new Pen(ring, 1.5), new Rect(0.75, mid - row / 2 + 0.75, w - 1.5, row - 1.5), row * 0.3, row * 0.3);

        var ink = TryFindResource(Ink) as Brush ?? Foreground;
        var face = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        int near = (int)Math.Round(_at);
        for (int i = near - 2; i <= near + 2; i++)
        {
            // the next number above, the one before below: turning the mouse wheel up brings more
            double off = (_at - i) * row, far = Math.Abs(off) / row;
            if (far > 1.6) continue;
            double size = Digits * (1 - Math.Min(far, 1) * 0.36);
            var text = new FormattedText(Wrap(i).ToString(TwoDigits ? "00" : "0", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, ink, dpi);
            dc.PushOpacity(Math.Clamp(1 - far * (on ? 0.62 : 0.74), 0, 1));
            dc.DrawText(text, new Point((w - text.Width) / 2, mid + off - text.Height / 2));
            dc.Pop();
        }
        dc.Pop();
    }

    // ---------------------------------------------------------------- the mouse

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        // the page is being scrolled and this only came under the cursor
        if (Environment.TickCount64 - ClipScroll.LastScrolled < 350) return;
        e.Handled = true;
        _typed = -1;
        _notches += e.Delta / 120.0;
        int n = (int)_notches;
        if (n == 0) return;
        _notches -= n;
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 1 : Math.Max(1, Step);
        if (step == 1) { By(n); return; }
        // to the next multiple: 07 → 10 → 15
        double at = Math.Round(_to);
        double next = n > 0 ? Math.Floor(at / step) * step + n * step : Math.Ceiling(at / step) * step + n * step;
        By(next - at);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        Focus();
        _pressed = true; _dragged = false;
        _pressY = e.GetPosition(this).Y;
        _pressAt = _to;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_pressed) return;
        double d = e.GetPosition(this).Y - _pressY;
        if (!_dragged && Math.Abs(d) < 5) return;
        _dragged = true;
        // it goes with the hand: pulled down, the number above comes to the middle
        _to = _pressAt + d / RowHeight;
        _at = _to;
        int v = Wrap(_to);
        if (v != (int)Value) Value = v;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        e.Handled = true;
        bool dragged = _dragged;
        ReleaseMouseCapture();
        if (dragged) return;
        double y = e.GetPosition(this).Y, mid = ActualHeight / 2;
        if (y < mid - RowHeight / 2) By(1);
        else if (y > mid + RowHeight / 2) By(-1);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_pressed) return;
        _pressed = _dragged = false;
        _to = Math.Round(_to);
        Turn();
    }

    // ---------------------------------------------------------------- the keyboard

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0) return;
        int digit = e.Key is >= Key.D0 and <= Key.D9 ? e.Key - Key.D0 : e.Key is >= Key.NumPad0 and <= Key.NumPad9 ? e.Key - Key.NumPad0 : -1;
        if (digit >= 0) { e.Handled = true; Type(digit); return; }
        switch (e.Key)
        {
            case Key.Up: By(1); break;
            case Key.Down: By(-1); break;
            case Key.PageUp: By(Step > 1 ? Step : 10); break;
            case Key.PageDown: By(Step > 1 ? -Step : -10); break;
            case Key.Back or Key.Delete: _typed = -1; Value = Minimum; break;
            case Key.Right: Leave?.Invoke(1); break;
            case Key.Left: Leave?.Invoke(-1); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>A digit typed: the second one within a moment makes two of them (tests call it too).</summary>
    internal void Type(int digit)
    {
        long now = Environment.TickCount64;
        if (_typed >= 0 && now - _typedAt < 1500 && _typed * 10 + digit is var two && two >= Minimum && two <= Maximum)
        {
            _typed = -1;
            Value = two;
            Leave?.Invoke(1);
            return;
        }
        _typed = digit;
        _typedAt = now;
        if (digit >= Minimum && digit <= Maximum) Value = digit;
        if (digit * 10 > Maximum) { _typed = -1; Leave?.Invoke(1); }   // no second digit can follow ("7" of the minutes: 70)
    }

    // ---------------------------------------------------------------- turning

    private void Turn()
    {
        if (_dragged) { Stop(); InvalidateVisual(); return; }   // it is in the hand
        if (Motion.Reduced || !IsVisible) { Stop(); _at = _to; InvalidateVisual(); return; }
        if (_turning) return;
        _turning = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void Stop()
    {
        if (!_turning) return;
        _turning = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return;
        double dt = _last == TimeSpan.Zero ? 1 / 60.0 : Math.Min((now - _last).TotalSeconds, 0.05);
        _last = now;
        _at += (_to - _at) * (1 - Math.Exp(-dt * 17));
        if (Math.Abs(_to - _at) < 0.004)
        {
            // still: back into the range, so it never counts away
            _at = _to = Value - Minimum;
            Stop();
        }
        InvalidateVisual();
    }
}
