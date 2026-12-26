using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a picture seen large, over the whole screen it was opened on. The wheel makes it larger where the pointer is, the hand moves it,
/// a double click shows it dot for dot and back; arrows go to the next one, Esc or a click beside it closes. Copy, save, take away.
/// </summary>
public sealed class PictureViewer : Window
{
    private readonly List<string> _names;
    private int _at;
    private readonly Action<string>? _take;
    private readonly Image _image = new() { Stretch = Stretch.Fill, SnapsToDevicePixels = true };
    private readonly Grid _stage = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private readonly TextBlock _says = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Foreground = Brushes.White, Margin = new Thickness(6, 0, 0, 0) };
    private readonly StackPanel _keys = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _move = new();
    private BitmapSource? _picture;
    private double _zoom = 1;          // of the picture's own dots
    private Point? _held;
    private bool _moved;

    /// <summary>The pictures and which to begin with; <paramref name="take"/>: takes one away where it belongs (null: it can't be).</summary>
    public PictureViewer(IEnumerable<string> names, int at, Action<string>? take = null)
    {
        (_names, _take) = ([.. names], take);
        _at = Math.Clamp(at, 0, Math.Max(0, _names.Count - 1));
        (WindowStyle, ResizeMode, ShowInTaskbar, Topmost) = (WindowStyle.None, ResizeMode.NoResize, false, true);
        Title = L.T("Картинка") + " — Atoll";
        Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0E));
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        WindowStartupLocation = WindowStartupLocation.Manual;

        _image.RenderTransform = new TransformGroup { Children = { _scale, _move } };
        (_image.HorizontalAlignment, _image.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _stage.Children.Add(_image);

        Key(_keys, "\uE738", L.T("Меньше (−)"), () => ZoomBy(1 / 1.25));
        Key(_keys, "\uE710", L.T("Больше (+)"), () => ZoomBy(1.25));
        Key(_keys, "\uE8C8", L.T("Копировать (Ctrl+C)"), CopyIt);
        Key(_keys, "\uE74E", L.T("Сохранить как… (Ctrl+S)"), SaveIt);
        if (take != null) Key(_keys, "\uE74D", L.T("Убрать картинку (Delete)"), TakeAway);
        Key(_keys, "\uE711", L.T("Закрыть (Esc)"), Close);
        var bar = new Grid { Height = 48, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0x99, 0x0B, 0x0B, 0x0E)), Children = { new Border { Child = _says, Padding = new Thickness(14, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left }, _keys } };
        var root = new Grid { Children = { _stage, bar } };
        if (_names.Count > 1)
        {
            root.Children.Add(Side("\uE76B", L.T("Предыдущая (←)"), HorizontalAlignment.Left, () => Go(-1)));
            root.Children.Add(Side("\uE76C", L.T("Следующая (→)"), HorizontalAlignment.Right, () => Go(1)));
        }
        Content = root;

        _stage.MouseWheel += (_, e) => { e.Handled = true; ZoomBy(Math.Pow(1.18, e.Delta / 120.0), e.GetPosition(_stage)); };
        _stage.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2 && _image.IsMouseOver) { Zoom(Math.Abs(_zoom - Fits) < 0.001 ? DotForDot : Fits, e.GetPosition(_stage)); _held = null; return; }
            (_held, _moved) = (e.GetPosition(_stage), false);
            _stage.CaptureMouse();
        };
        _stage.MouseMove += (_, e) =>
        {
            if (_held is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
            var to = e.GetPosition(_stage);
            if (!_moved && (to - from).Length < 4) return;
            _moved = true;
            (_move.X, _move.Y) = (_move.X + to.X - from.X, _move.Y + to.Y - from.Y);
            _held = to;
            KeepInSight();
        };
        _stage.MouseLeftButtonUp += (_, e) =>
        {
            bool click = _held != null && !_moved;
            _held = null;
            _stage.ReleaseMouseCapture();
            if (click && !InPicture(e.GetPosition(_stage))) Close();
        };
        _stage.SizeChanged += (_, _) => Fit();
        PreviewKeyDown += Pressed;
        Loaded += (_, _) => { Activate(); Focus(); };
        Show(_at);
    }

    /// <summary>Over the whole of the screen this window is on (else the first one).</summary>
    public void OpenOn(IntPtr window)
    {
        var bounds = System.Windows.Forms.Screen.FromHandle(window).Bounds;
        var h = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        MoveWindow(h, bounds.X, bounds.Y, bounds.Width, bounds.Height, false);
        Show();
        MoveWindow(h, bounds.X, bounds.Y, bounds.Width, bounds.Height, true);   // (another screen may have another scale: said again once it is there)
    }

    [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool draw);

    private static void Key(Panel into, string glyph, string tip, Action act)
    {
        var b = new Button { Content = glyph, ToolTip = tip, Focusable = false, Foreground = Brushes.White, Margin = new Thickness(0, 0, 6, 0) };
        b.SetResourceReference(StyleProperty, "IconButton");
        b.Foreground = Brushes.White;
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => act();
        into.Children.Add(b);
    }

    private static Button Side(string glyph, string tip, HorizontalAlignment side, Action act)
    {
        var b = new Button { Content = glyph, ToolTip = tip, Focusable = false, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14) };
        b.SetResourceReference(StyleProperty, "IconButton");
        b.Foreground = Brushes.White;
        b.Background = new SolidColorBrush(Color.FromArgb(0x66, 0x30, 0x30, 0x38));
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => act();
        return b;
    }

    // ================================================================ which one

    private void Show(int at)
    {
        _at = at;
        _picture = _names.Count > 0 ? PictureStore.Read(_names[at]) : null;
        _image.Source = _picture;
        if (_picture != null) (_image.Width, _image.Height) = (_picture.PixelWidth, _picture.PixelHeight);
        Fit();
    }

    private void Go(int by) { if (_names.Count > 1) Show((_at + by + _names.Count) % _names.Count); }

    private void TakeAway()
    {
        if (_take == null || _names.Count == 0) return;
        _take(_names[_at]);
        _names.RemoveAt(_at);
        if (_names.Count == 0) { Close(); return; }
        Show(Math.Min(_at, _names.Count - 1));
    }

    // ================================================================ how large

    /// <summary>One dot of the picture is one of the screen.</summary>
    private double DotForDot => 1 / VisualTreeHelper.GetDpi(this).DpiScaleX;
    /// <summary>All of it is seen; a small one isn't made larger.</summary>
    private double Fits => _picture == null || _stage.ActualWidth < 1 ? 1 : Math.Min(DotForDot, Math.Min((_stage.ActualWidth - 40) / _picture.PixelWidth, (_stage.ActualHeight - 116) / _picture.PixelHeight));

    private void Fit() { _zoom = 0; Zoom(Fits, null); }

    private void ZoomBy(double by, Point? around = null) => Zoom(_zoom * by, around ?? new Point(_stage.ActualWidth / 2, _stage.ActualHeight / 2));

    private void Zoom(double to, Point? around)
    {
        if (_picture == null) { _says.Text = L.T("Картинки больше нет"); return; }
        to = Math.Clamp(to, Math.Min(Fits, 0.05), 16 * DotForDot);
        if (around is { } p && _zoom > 0) (_move.X, _move.Y) = (p.X - (p.X - _move.X) * to / _zoom, p.Y - (p.Y - _move.Y) * to / _zoom);
        _zoom = _scale.ScaleX = _scale.ScaleY = to;
        KeepInSight();
        _says.Text = (_names.Count > 1 ? L.F("{0} из {1}", _at + 1, _names.Count) + "   ·   " : "") + $"{_picture.PixelWidth}×{_picture.PixelHeight}   ·   {_zoom / DotForDot:0%}";
    }

    /// <summary>In the middle where there is room to spare; else its edge doesn't come away from the screen's.</summary>
    private void KeepInSight()
    {
        if (_picture == null) return;
        double w = _picture.PixelWidth * _zoom, h = _picture.PixelHeight * _zoom, vw = _stage.ActualWidth, vh = _stage.ActualHeight;
        _move.X = w <= vw ? (vw - w) / 2 : Math.Clamp(_move.X, vw - w, 0);
        _move.Y = h <= vh - 96 ? 48 + (vh - 96 - h) / 2 : Math.Clamp(_move.Y, Math.Min(48, vh - h), 48);
    }

    private bool InPicture(Point p) => _picture != null && p.X >= _move.X && p.Y >= _move.Y && p.X <= _move.X + _picture.PixelWidth * _zoom && p.Y <= _move.Y + _picture.PixelHeight * _zoom;

    // ================================================================ keys

    private void Pressed(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        Action? act = e.Key switch
        {
            System.Windows.Input.Key.Escape => Close, System.Windows.Input.Key.Left => () => Go(-1), System.Windows.Input.Key.Right or System.Windows.Input.Key.Space => () => Go(1),
            System.Windows.Input.Key.Add or System.Windows.Input.Key.OemPlus => () => ZoomBy(1.25), System.Windows.Input.Key.Subtract or System.Windows.Input.Key.OemMinus => () => ZoomBy(1 / 1.25),
            System.Windows.Input.Key.D0 or System.Windows.Input.Key.NumPad0 => Fit, System.Windows.Input.Key.D1 or System.Windows.Input.Key.NumPad1 => () => Zoom(DotForDot, new Point(_stage.ActualWidth / 2, _stage.ActualHeight / 2)),
            System.Windows.Input.Key.C when ctrl => CopyIt, System.Windows.Input.Key.S when ctrl => SaveIt, System.Windows.Input.Key.Delete => TakeAway, _ => null,
        };
        if (act == null) return;
        e.Handled = true;
        act();
    }

    private void Say(string what)
    {
        var was = _says.Text;
        _says.Text = what;
        var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
        back.Tick += (_, _) => { back.Stop(); if (_says.Text == what) _says.Text = was; };
        back.Start();
    }

    private void CopyIt()
    {
        if (_picture == null) return;
        try { Clipboard.SetImage(_picture); Say(L.T("Скопировано")); }
        catch (Exception ex) when (ex is COMException or ExternalException) { Say(L.T("Буфер обмена занят")); }
    }

    private void SaveIt() { if (_names.Count > 0) SaveAs(_names[_at], this); }

    /// <summary>A copy of a picture where the user wants it.</summary>
    public static void SaveAs(string name, Window owner)
    {
        var from = PictureStore.PathOf(name);
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = name, Filter = L.T("Картинки") + "|*" + Path.GetExtension(name), DefaultExt = Path.GetExtension(name) };
        if (dlg.ShowDialog(owner) != true) return;
        try { File.Copy(from, dlg.FileName, overwrite: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("picture: save: " + ex.Message); MessageBox.Show(owner, L.T("Не удалось сохранить") + ": " + ex.Message, "Atoll"); }
    }
}
