using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a colour chosen by eye. A row of ready ones, a ring round the chosen; the rainbow dot at its end opens three bars (hue,
/// saturation, lightness) and a field for the colour's code. What it colours changes at once, while a bar is still dragged.
/// </summary>
public sealed class ColorChooser : StackPanel
{
    private readonly Func<string> _get;
    private readonly Action<string> _set;
    private readonly List<(string Id, Border Ring)> _dots = [];
    private readonly Border _own;
    private readonly StackPanel _bars = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 4) };
    private readonly ColorBar _hue = new(L.T("Оттенок")), _saturation = new(L.T("Насыщенность")), _value = new(L.T("Светлота"));
    private readonly TextBox _code;
    private bool _syncing;

    /// <param name="ready">the ready ones: what is kept when it is chosen (a colour's code, or a word), its name, how its dot looks</param>
    /// <param name="get">the one chosen now</param>
    /// <param name="set">another was chosen (a code like #30D158, or a word of a ready one)</param>
    public ColorChooser(IEnumerable<(string Id, string Name, Brush Look)> ready, Func<string> get, Action<string> set)
    {
        (_get, _set) = (get, set);
        var row = new WrapPanel();
        foreach (var (id, name, look) in ready)
        {
            var ring = Dot(look, name);
            ring.MouseLeftButtonUp += (_, _) => { _set(id); Refresh(); };
            _dots.Add((id, ring));
            row.Children.Add(ring);
        }
        _own = Dot(Wheel.Value, L.T("Свой цвет"));
        _own.MouseLeftButtonUp += (_, _) =>
        {
            _bars.Visibility = _bars.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (_bars.Visibility == Visibility.Visible) ShowBars(Theme.Parse(_get()) ?? Color.FromRgb(0x4A, 0x7D, 0xFF));
        };
        row.Children.Add(_own);
        Children.Add(row);

        _code = new TextBox { Style = (Style)Application.Current.FindResource("SoftBox"), Width = 96, Height = 28, MaxLength = 7, VerticalAlignment = VerticalAlignment.Center };
        _code.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            var hex = "#" + _code.Text.Trim().TrimStart('#');
            if (hex.Length != 7 || Theme.Parse(hex) is not { } c) return;   // not all of it yet
            Choose(c);
            ShowBars(c, typed: true);
        };
        foreach (var bar in new[] { _hue, _saturation, _value })
        {
            bar.Moved += () => { var c = ColorTools.FromHsv(_hue.At * 360, _saturation.At, _value.At); Paint(); Choose(c); Write(c); };
            _bars.Children.Add(bar);
        }
        _bars.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { _code } });
        Children.Add(_bars);
        IsVisibleChanged += (_, _) => { if (IsVisible) Refresh(); };   // it may have been changed elsewhere meanwhile
        Refresh();
    }

    private void Choose(Color c)
    {
        _set($"#{c.R:X2}{c.G:X2}{c.B:X2}");
        Mark();
    }

    /// <summary>What is chosen now is marked, and the bars stand where it is.</summary>
    public void Refresh()
    {
        Mark();
        if (_bars.Visibility == Visibility.Visible && Theme.Parse(_get()) is { } c && c != ColorTools.FromHsv(_hue.At * 360, _saturation.At, _value.At)) ShowBars(c);
    }

    private void Mark()
    {
        string now = _get();
        bool known = false;
        foreach (var (id, ring) in _dots)
        {
            bool on = string.Equals(id, now, StringComparison.OrdinalIgnoreCase);
            known |= on;
            Ring(ring, on);
        }
        Ring(_own, !known && Theme.Parse(now) != null);
    }

    private static void Ring(Border ring, bool on)
    {
        if (on) ring.SetResourceReference(Border.BorderBrushProperty, "Fg"); else ring.BorderBrush = Brushes.Transparent;
    }

    private void ShowBars(Color c, bool typed = false)
    {
        var (h, s, v) = ColorTools.ToHsv(c);
        // a grey has no hue: the bar stays where it was
        if (s > 0.001) _hue.At = h / 360;
        _saturation.At = s;
        _value.At = v;
        Paint();
        if (!typed) Write(c);
    }

    private void Write(Color c)
    {
        _syncing = true;
        _code.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        _syncing = false;
    }

    /// <summary>Each bar shows what it would change the colour to.</summary>
    private void Paint()
    {
        double h = _hue.At * 360, s = _saturation.At, v = _value.At;
        _hue.Show([.. Enumerable.Range(0, 7).Select(i => ColorTools.FromHsv(i * 60, 1, 1))], ColorTools.FromHsv(h, 1, 1));
        _saturation.Show([ColorTools.FromHsv(h, 0, Math.Max(0.35, v)), ColorTools.FromHsv(h, 1, Math.Max(0.35, v))], ColorTools.FromHsv(h, s, Math.Max(0.35, v)));
        _value.Show([Colors.Black, ColorTools.FromHsv(h, s, 1)], ColorTools.FromHsv(h, s, v));
    }

    private static Border Dot(Brush look, string name)
    {
        var ring = new Border
        {
            Width = 27, Height = 27, CornerRadius = new CornerRadius(13.5), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 3, 4), Cursor = Cursors.Hand, ToolTip = name, Background = Brushes.Transparent,
            Child = new Border { Margin = new Thickness(2), CornerRadius = new CornerRadius(10), Background = look, BorderThickness = new Thickness(1), BorderBrush = Rim },
        };
        System.Windows.Automation.AutomationProperties.SetName(ring, name);
        return ring;
    }

    /// <summary>A dot of one colour.</summary>
    public static (string Id, string Name, Brush Look) Ready(string hex, string? name = null) => (hex, name ?? hex, new SolidColorBrush(Theme.Parse(hex) ?? Colors.Gray));

    private static readonly Brush Rim = Frozen(new SolidColorBrush(Color.FromArgb(0x44, 0x90, 0x90, 0x90)));

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>All the hues round a circle: WPF has no brush that goes round.</summary>
    private static readonly Lazy<Brush> Wheel = new(() =>
    {
        const int n = 48;
        var px = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double dx = x - (n - 1) / 2.0, dy = y - (n - 1) / 2.0;
                var c = ColorTools.FromHsv(Math.Atan2(dy, dx) * 180 / Math.PI, Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / (n * 0.36)), 1);
                int i = (y * n + x) * 4;
                (px[i], px[i + 1], px[i + 2], px[i + 3]) = (c.B, c.G, c.R, 255);
            }
        return Frozen(new ImageBrush(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4)));
    });
}

/// <summary>Own: a bar of colours with a round handle: grab it anywhere, the arrow keys step.</summary>
public sealed class ColorBar : FrameworkElement
{
    private const double Bar = 14, Knob = 9;
    private readonly LinearGradientBrush _brush = new() { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
    private Brush _knob = Brushes.White;

    /// <summary>The handle was moved by hand.</summary>
    public event Action? Moved;

    /// <summary>Where the handle is, 0…1.</summary>
    public double At { get; set { field = Math.Clamp(value, 0, 1); InvalidateVisual(); } }

    public ColorBar(string name)
    {
        Height = 24;
        Cursor = Cursors.Hand;
        Focusable = true;
        FocusVisualStyle = null;
        ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(this, name);
    }

    public void Show(Color[] colours, Color now)
    {
        _brush.GradientStops = [.. colours.Select((c, i) => new GradientStop(c, i / (double)(colours.Length - 1)))];
        _knob = new SolidColorBrush(now);
        InvalidateVisual();
    }

    private void To(double x)
    {
        double room = ActualWidth - 2 * Knob;
        if (room <= 0) return;
        At = (x - Knob) / room;
        Moved?.Invoke();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { e.Handled = true; Focus(); CaptureMouse(); To(e.GetPosition(this).X); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) To(e.GetPosition(this).X); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; e.Handled = true; ReleaseMouseCapture(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right)) { base.OnKeyDown(e); return; }
        e.Handled = true;
        At += e.Key == Key.Left ? -0.01 : 0.01;
        Moved?.Invoke();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 2 * Knob) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // all of it takes the mouse
        dc.DrawRoundedRectangle(_brush, null, new Rect(Knob - Bar / 2, (h - Bar) / 2, w - 2 * Knob + Bar, Bar), Bar / 2, Bar / 2);
        var at = new Point(Knob + At * (w - 2 * Knob), h / 2);
        dc.DrawEllipse(Shade, null, at + new Vector(0, 0.8), Knob + 0.6, Knob + 0.6);
        dc.DrawEllipse(Brushes.White, null, at, Knob, Knob);
        dc.DrawEllipse(_knob, null, at, Knob - 2.4, Knob - 2.4);
    }

    private static readonly Brush Shade = MakeShade();
    private static Brush MakeShade() { var b = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)); b.Freeze(); return b; }

    public override string ToString() => At.ToString("0.00", CultureInfo.InvariantCulture);
}
