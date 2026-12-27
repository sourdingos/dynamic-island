using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// A notice while the island is open: a little island of its own beside the open one, so the open island stays as
/// it is (a message, "widget removed — undo", a liked track, repeat). It never takes the focus; a click does what
/// the notice does; the pointer on it holds it.
/// </summary>
public sealed class SideToast : Window
{
    private readonly Border _badge = new() { Width = 32, Height = 32, CornerRadius = new CornerRadius(16) };
    private readonly TextBlock _glyph = new() { FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _text = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    private readonly Border _pill;
    private readonly DockPanel _row;
    private readonly Border _own = new() { Visibility = Visibility.Collapsed };
    private readonly ScaleTransform _scale = new(0.7, 0.7);
    private readonly DispatcherTimer _timer = new();
    private readonly Image _picture = new() { Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    // how much of its time is left: a line along its lower edge, running out; it stands while the pointer holds the card
    private readonly Border _bar = new() { Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 4, -3), RenderTransformOrigin = new Point(0, 0.5) };
    private readonly ScaleTransform _barLeft = new(1, 1);
    private double _all, _left;     // its whole time and what is left of it (ms)
    private long _since;            // …counted from here
    private Action? _action;
    private bool _shown, _sticky;
    private Point _pressed;

    /// <summary>It went away: by a click, a button, or its time ran out.</summary>
    public event Action? Gone;

    private bool _hideFromCapture;

    /// <summary>Whether it stays out of screenshots and screen sharing, as the island does (changed with the island's setting).</summary>
    public bool HideFromCapture
    {
        get => _hideFromCapture;
        set
        {
            _hideFromCapture = value;
            var h = new WindowInteropHelper(this).Handle;
            if (h != IntPtr.Zero) Native.SetWindowDisplayAffinity(h, value ? Native.WDA_EXCLUDEFROMCAPTURE : 0);
        }
    }

    public SideToast()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Opacity = 0;

        _bar.RenderTransform = _barLeft;
        _bar.SetResourceReference(Border.BackgroundProperty, "Accent");
        RenderOptions.SetBitmapScalingMode(_picture, BitmapScalingMode.HighQuality);
        _title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var words = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 280, Children = { _title, _text } };
        _row = new DockPanel { Children = { _badge, _buttons, words } };
        DockPanel.SetDock(_badge, Dock.Left);
        DockPanel.SetDock(_buttons, Dock.Right);
        _pill = new Border
        {
            CornerRadius = new CornerRadius(24), Padding = new Thickness(6, 6, 16, 6), BorderThickness = new Thickness(1), Child = new Grid { Children = { _row, _own, _bar } },
            Margin = new Thickness(8), Cursor = Cursors.Hand, RenderTransformOrigin = new Point(0, 0.5), RenderTransform = _scale,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.45, Color = Colors.Black },
        };
        _pill.SetResourceReference(Border.BackgroundProperty, "IslandBg");
        _pill.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        Content = _pill;

        _timer.Tick += (_, _) => { _timer.Stop(); if (!IsMouseOver) Hide(animate: true); };
        MouseEnter += (_, _) =>
        {
            if (_sticky) return;
            _timer.Stop();
            _left = Math.Max(0, _left - (Environment.TickCount64 - _since));
            RunBar(false);
        };
        // a sticky one whose time ran out under the pointer goes too, once the pointer has left it
        MouseLeave += (_, _) => { if (_shown && (!_sticky || !_timer.IsEnabled)) Run(Counts ? Math.Max(_left, 1500) : 1500); };
        MouseLeftButtonDown += (_, e) => _pressed = e.GetPosition(this);
        MouseMove += (_, e) =>
        {
            if (Carries is not { } file || e.LeftButton != MouseButtonState.Pressed || _pressed == default || (e.GetPosition(this) - _pressed).Length < 6) return;
            _pressed = default;
            try { if (System.IO.File.Exists(file) && DragDrop.DoDragDrop(this, new DataObject(DataFormats.FileDrop, new[] { file }), DragDropEffects.Copy) != DragDropEffects.None) Hide(animate: true); }
            catch (Exception ex) { Log.Write("side notice: dragging its file: " + ex.GetType().Name + ": " + ex.Message); }
        };
        MouseLeftButtonUp += (_, _) =>
        {
            if (_own.Child != null) return;   // it is answered with what is in it
            var a = _action;
            _action = null;
            Hide(animate: true);
            try { a?.Invoke(); } catch (Exception ex) { Log.Write("side notice: " + ex.GetType().Name + ": " + ex.Message); }
        };
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | 0x08000000);   // WS_EX_NOACTIVATE
            if (_hideFromCapture) Native.SetWindowDisplayAffinity(h, Native.WDA_EXCLUDEFROMCAPTURE);
        };
    }

    /// <summary>In place of the usual line, something of its own (a question with its answers): shown by <see cref="Show"/> as before, but a click beside it doesn't put it away.</summary>
    public FrameworkElement? Inside
    {
        get => _own.Child as FrameworkElement;
        set
        {
            _own.Child = value;
            _own.Visibility = value != null ? Visibility.Visible : Visibility.Collapsed;
            _row.Visibility = value != null ? Visibility.Collapsed : Visibility.Visible;
            _pill.Padding = value != null ? new Thickness(16, 13, 16, 13) : new Thickness(6, 6, 16, 6);
            _pill.Cursor = value != null ? Cursors.Arrow : Cursors.Hand;
            _bar.Margin = value != null ? new Thickness(4, 0, 4, -7) : new Thickness(14, 0, 4, -3);
        }
    }

    /// <summary>It stays so long from now on (ms), with the line that shows it or without.</summary>
    public void Stay(double ms, bool counts)
    {
        if (!_shown) return;
        _bar.Visibility = counts ? Visibility.Visible : Visibility.Collapsed;
        _all = ms;
        Run(ms);
    }

    /// <summary>A file it is about: it can be dragged off the card into another program.</summary>
    public string? Carries { get; set; }

    private bool Counts => _bar.Visibility == Visibility.Visible;

    private void Run(double ms)
    {
        _left = ms;
        _since = Environment.TickCount64;
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms));
        _timer.Start();
        RunBar(true);
    }

    private void RunBar(bool on)
    {
        if (!Counts) return;
        double part = _all > 0 ? Math.Clamp(_left / _all, 0, 1) : 0;
        _barLeft.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _barLeft.ScaleX = part;
        if (!on) return;
        var run = new DoubleAnimation(part, 0, TimeSpan.FromMilliseconds(_left));
        Timeline.SetDesiredFrameRate(run, 30);   // a slow line: no need to draw the card for every frame of the screen
        _barLeft.BeginAnimation(ScaleTransform.ScaleXProperty, run);
    }

    /// <summary>
    /// Shows the notice beside <paramref name="island"/> (screen pixels): to its right, level with its top, or to its
    /// left when the right side has no room on that monitor; with <paramref name="under"/> centred below it (above it
    /// at the bottom of the screen). Another notice while one is up replaces it. Buttons go at its right end; a
    /// sticky one stays its whole time even when the pointer leaves it (an alarm). <paramref name="counts"/>: a line shows
    /// how long it still stays. <paramref name="picture"/>: instead of the glyph (a file's own icon).
    /// </summary>
    public void Show(Rect island, string glyph, Brush? badge, string title, string? text, Action? onClick, int ms,
                     IReadOnlyList<(string Label, Action Do)>? buttons = null, bool under = false, bool sticky = false, bool counts = false, ImageSource? picture = null)
    {
        _sticky = sticky;
        _pressed = default;
        _bar.Visibility = counts ? Visibility.Visible : Visibility.Collapsed;
        _picture.Source = picture;
        _badge.Child = picture != null ? _picture : _glyph;
        _buttons.Children.Clear();
        foreach (var (label, act) in buttons ?? [])
        {
            var t = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var b = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5, 12, 6), Margin = new Thickness(4, 0, 0, 0), Cursor = Cursors.Hand, Child = t };
            b.SetResourceReference(Border.BackgroundProperty, "ChipBg");
            System.Windows.Automation.AutomationProperties.SetName(b, label);
            var go = act;
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; Answer(go); };   // not the notice's own click as well
            _buttons.Children.Add(b);
        }
        TestPress = i => Answer(buttons![i].Do);
        TestButtons = buttons?.Select(b => b.Label).ToArray() ?? [];
        _buttons.Visibility = _buttons.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        _glyph.Text = glyph;
        // Fluent glyphs live in the private-use area; ✳ and ◎ are ordinary symbols the icon font lacks
        if (glyph.Length > 0 && glyph[0] >= '' && glyph[0] <= '') _glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        else _glyph.ClearValue(TextBlock.FontFamilyProperty);
        if (picture != null) _badge.Background = Brushes.Transparent;
        else if (badge != null) { _badge.Background = badge; _glyph.Foreground = Brushes.White; }
        else { _badge.SetResourceReference(Border.BackgroundProperty, "ChipBg"); _glyph.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); }
        _title.Text = title;
        _text.Text = text ?? "";
        _text.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        _action = onClick;

        if (!IsVisible) { BeginAnimation(TopProperty, null); Left = -10000; Top = -10000; base.Show(); }
        UpdateLayout();
        if (under) Follow(island);
        else
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var screen = ScreenOf(island);
            double w = ActualWidth * dpi.DpiScaleX, gap = 2 * dpi.DpiScaleX;
            bool right = island.Right + gap + w <= screen.Right;
            double x = right ? island.Right + gap : island.Left - gap - w;
            _pill.RenderTransformOrigin = new Point(right ? 0 : 1, 0.5);
            Left = Math.Max(screen.Left, x) / dpi.DpiScaleX;
            Top = island.Top / dpi.DpiScaleY - _pill.Margin.Top + 2;
        }

        bool again = _shown;
        _shown = true;
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 180)));
        var pop = new DoubleAnimation(again ? 1.06 : 0.7, 1, TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 380))
        { EasingFunction = new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut } };
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        _all = ms;
        Run(ms);
        if (!sticky && IsMouseOver) { _timer.Stop(); RunBar(false); }   // it came up under the pointer: held already
    }

    internal static System.Drawing.Rectangle ScreenOf(Rect at) =>
        System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle((int)at.X, (int)at.Y, (int)Math.Max(1, at.Width), (int)Math.Max(1, at.Height))).WorkingArea;

    /// <summary>How much height it takes in a column of cards, with the gap before it (screen pixels).</summary>
    public double Step => (ActualHeight - _pill.Margin.Top + 2) * VisualTreeHelper.GetDpi(this).DpiScaleY;

    /// <summary>
    /// Under <paramref name="at"/> (screen pixels): the island, or the card above this one; or above it: where the others
    /// are, by itself where there is room only there. Returns where its own pill is now.
    /// </summary>
    /// <param name="slide">It glides there (a card above it has gone); otherwise at once, with the island.</param>
    public Rect Follow(Rect at, bool? above = null, bool slide = false)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var screen = ScreenOf(at);
        double w = ActualWidth * dpi.DpiScaleX, h = ActualHeight * dpi.DpiScaleY, gap = 2 * dpi.DpiScaleX;
        double y = at.Bottom + gap;
        double mx = _pill.Margin.Left * dpi.DpiScaleX, my = _pill.Margin.Top * dpi.DpiScaleY;   // (its shadow may go past the edge of the screen)
        bool up = above ?? y + h - my > screen.Bottom && at.Top - gap - h + my >= screen.Top;
        if (up) y = at.Top - gap - h;
        double x = Math.Clamp(at.Left + at.Width / 2 - w / 2, screen.Left, Math.Max(screen.Left, screen.Right - w));
        y = Math.Clamp(y, screen.Top - my, Math.Max(screen.Top - my, screen.Bottom - h + my));
        _pill.RenderTransformOrigin = new Point(0.5, up ? 1 : 0);
        double left = x / dpi.DpiScaleX, top = y / dpi.DpiScaleY, was = Top;
        if (Math.Abs(Left - left) > 0.4) Left = left;
        if (Math.Abs(was - top) > 0.4)
        {
            BeginAnimation(TopProperty, null);
            Top = top;
            if (slide && !Motion.Reduced && was > -5000)
                BeginAnimation(TopProperty, new DoubleAnimation(was, top, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
        return new Rect(x + mx, y + my, Math.Max(1, w - 2 * mx), Math.Max(1, h - 2 * my));
    }

    private void Answer(Action go)
    {
        _action = null;
        Hide(animate: true);
        try { go(); } catch (Exception ex) { Log.Write("side notice: button: " + ex.GetType().Name + ": " + ex.Message); }
    }

    public void Hide(bool animate)
    {
        if (!_shown) return;
        _shown = false;
        _timer.Stop();
        try { Gone?.Invoke(); } catch (Exception ex) { Log.Write("side notice: gone: " + ex.GetType().Name + ": " + ex.Message); }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(animate && !Motion.Reduced ? 160 : 1));
        fade.Completed += (_, _) => { if (!_shown) base.Hide(); };
        BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Tests: shown, its place, what it says.</summary>
    internal (bool Shown, double Left, double Top, string Title) TestState => (_shown, Left, Top, _title.Text);
    /// <summary>Tests: the part of its time left as the line shows it (null: no line), and whether it is running out.</summary>
    internal (double? Part, bool Running) TestBar => (Counts ? _barLeft.ScaleX : null, _timer.IsEnabled);
    internal void TestHold(bool on)
    {
        if (on) RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = MouseEnterEvent });
        else RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = MouseLeaveEvent });
    }
    internal void TestClick() => RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
    /// <summary>Tests: its buttons, one of them pressed.</summary>
    internal string[] TestButtons { get; private set; } = [];
    internal Action<int> TestPress { get; private set; } = _ => { };
}
