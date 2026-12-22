using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// The New Year garland around the folded pill (Settings > Appearance > New Year), shown only while the pill is
/// folded and can be seen (not open, in a game or anything full screen). WPF draws it once; its lights twinkle in
/// Windows' composition over the island's window, on the graphics card, so the island is not drawn again for it
/// (where composition can't be had, WPF twinkles them ten times a second as before). Light graphics: steady.
/// </summary>
public partial class MainWindow
{
    // below input: a click or a key is never kept waiting for the lights
    private readonly DispatcherTimer _garlandTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
    private DateTime _garlandLast;
    private bool _garlandShown;
    private Mode _garlandOn;       // …round the folded pill, or round a notice
    private Size _garlandSize;     // …and it was made for this size

    private void ApplyGarland()
    {
        var kind = Array.IndexOf(Views.GarlandView.Kinds, GarlandKind) >= 0 ? GarlandKind : "";
        Garland.Kind = kind;
        Garland.Docked = TopNotch;
        Garland.NoStrands = _edge == Edge.Bottom;   // in a taskbar along the bottom (or at the bottom edge) they would hang off the screen
        Garland.Still = Lite;
        Garland.GlowElsewhere = kind.Length > 0 && GlowLayer() != null;
        // standing still, it is kept as a ready picture: the island is drawn again for its music and its waves many
        // times a second, and the garland's hundreds of little lines were drawn again with it each time
        Garland.CacheMode = Garland.GlowElsewhere || Lite ? new BitmapCache { RenderAtScale = Dpi, SnapsToDevicePixels = true } : null;
        HideGlows();
        Garland.BeginAnimation(OpacityProperty, null);
        Garland.Visibility = Visibility.Collapsed;   // shown by GarlandTick when the folded pill can be seen
        if (Math.Abs(Island.Margin.Top - IslandTopMargin) > 0.1) ApplyDock(animate: false);   // room above for its upper lights
        if (_garlandTimer.Tag == null)
        {
            _garlandTimer.Tag = true;
            _garlandTimer.Tick += (_, _) => Measure("garland", GarlandTick);
        }
        _garlandShown = false;
        _garlandSize = default;
        Garland.Opacity = 0;
        _garlandLast = DateTime.UtcNow;
        if (kind.Length > 0) _garlandTimer.Start(); else _garlandTimer.Stop();
        GarlandTick();
    }

    private void GarlandTick()
    {
        if (Garland.Kind.Length == 0) { _garlandTimer.Stop(); return; }
        var now = DateTime.UtcNow;
        double dt = Math.Min((now - _garlandLast).TotalSeconds, 0.2);
        _garlandLast = now;
        bool show = _mode is Mode.Compact or Mode.Toast && !_hidden && !_fullscreenHidden && !_gameMode && IsVisible;
        // it hangs round one size: away at once when the island sets out for another (opens, folds, a notice comes or
        // goes) and back once it has got there. Shown as the island set out, it flashed round the whole open island
        if (_garlandShown && (!show || _garlandOn != _mode || Math.Abs(_h.Target - _garlandSize.Height) > 1))
        {
            _garlandShown = false;
            HideGlows();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(90));
            fade.Completed += (_, _) => { if (!_garlandShown) Garland.Visibility = Visibility.Collapsed; };   // not drawn while it can't be seen
            Garland.BeginAnimation(OpacityProperty, fade);
        }
        if (!show) return;
        if (_dragging || _posActive) { HideGlows(); _glowsFadeIn = true; return; }   // carried along: the lights on the card would stay where they were
        if (!AtItsSize) return;
        var size = new Size(_w.Target, _h.Target);
        bool anew = size != _garlandSize;
        if (anew) { _garlandSize = size; Garland.Round(size); StretchGarland(); }
        if (!_garlandShown)
        {
            _garlandShown = _glowsFadeIn = anew = true;
            _garlandOn = _mode;
            Garland.Visibility = Visibility.Visible;
            Garland.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, GarlandIn));
        }
        if (anew) Garland.UpdateLayout();   // built now: the lights on the card are placed by it
        if (Garland.GlowElsewhere) { ShowGlows(); return; }   // nothing to draw here: the lights twinkle on the card
        Garland.Still = Lite;
        if (Lite) return;
        _garlandTimer.Interval = TimeSpan.FromMilliseconds(100);   // a slow twinkle: ten pictures a second are plenty
        Garland.Step(dt);
    }

    private static readonly TimeSpan GarlandIn = TimeSpan.FromMilliseconds(350);

    /// <summary>The island has come to the size it was going to (or is a hair from it).</summary>
    private bool AtItsSize => Math.Abs(_w.Value - _w.Target) < 3 && Math.Abs(_h.Value - _h.Target) < 2;

    /// <summary>
    /// With every frame of the island: the pill gets longer or shorter by itself (a song's line, a status), and the garland
    /// is stretched along with it, as it is; it is made anew once the pill stands.
    /// </summary>
    private void StretchGarland()
    {
        double k = _garlandOn == _mode && _garlandSize.Width > 1 ? _w.Value / _garlandSize.Width : 1;
        if (Math.Abs(k - 1) < 0.01) k = 1;
        if (k == _garlandK) return;
        _garlandK = k;
        Garland.RenderTransformOrigin = new Point(0.5, 0.5);
        Garland.RenderTransform = k == 1 ? Transform.Identity : new ScaleTransform(k, 1);
        if (_glowLayer is { } layer) layer.Scale = new System.Numerics.Vector3((float)k, 1, 1);
    }
    private double _garlandK = 1;

    // ---------------------------------------------------------------- the lights' glow in Windows' composition

    private Windows.UI.Composition.ContainerVisual? _glowLayer;
    private bool _glowsFadeIn;
    private double _glowsK;
    private int _glowsBuilt = -1;
    private Matrix _glowsAt;
    private string _glowsKind = "";
    private bool _glowsStill;
    private int _glowRebuilds;
    private readonly Dictionary<Color, Windows.UI.Composition.CompositionBrush> _glowBrushes = [];

    private Windows.UI.Composition.ContainerVisual? GlowLayer() => Layer(ref _glowLayer);

    private void HideGlows()
    {
        if (_glowLayer != null) _glowLayer.IsVisible = false;
    }

    /// <summary>
    /// The glows where the lights are now: made again when the garland was built anew, moved when the pill moved in
    /// its window, each twinkling by itself (an animation DWM runs: nothing here is done per frame).
    /// </summary>
    private void ShowGlows()
    {
        if (GlowLayer() is not { } layer || Composition.Compositor is not { } c) return;
        Matrix m;
        try { m = Garland.TransformToAncestor(this) is Transform t ? t.Value : Matrix.Identity; }
        catch (InvalidOperationException) { return; }
        double k = Dpi;
        bool still = Lite;
        if (Garland.Builds != _glowsBuilt || Garland.Kind != _glowsKind || m != _glowsAt || still != _glowsStill || k != _glowsK)
        {
            _glowsBuilt = Garland.Builds; _glowsKind = Garland.Kind; _glowsAt = m; _glowsStill = still; _glowsK = k;
            _glowRebuilds++;
            foreach (var old in layer.Children.ToList()) { layer.Children.Remove(old); old.Dispose(); }
            layer.CenterPoint = new System.Numerics.Vector3((float)(m.Transform(new Point(Garland.ActualWidth / 2, 0)).X * k), 0, 0);   // stretched from its middle
            var linear = c.CreateLinearEasingFunction();
            foreach (var g in Garland.Glows)
            {
                var at = m.Transform(g.At);
                double r = g.Radius * Math.Sqrt(Math.Abs(m.Determinant));
                var v = c.CreateSpriteVisual();
                v.Brush = GlowBrush(c, g.Color);
                v.Size = new System.Numerics.Vector2((float)(r * 2 * k));
                v.Offset = new System.Numerics.Vector3((float)((at.X - r) * k), (float)((at.Y - r) * k), 0);
                if (still) v.Opacity = (float)Math.Clamp(g.Base + g.Amp * 0.75, 0, 1);
                else
                {
                    // one turn of its sine, round and round
                    var twinkle = c.CreateScalarKeyFrameAnimation();
                    const int steps = 12;
                    for (int i = 0; i <= steps; i++)
                    {
                        float f = i / (float)steps;
                        twinkle.InsertKeyFrame(f, (float)Math.Clamp(g.Base + g.Amp * Math.Sin(g.Phase + f * Math.Tau), 0, 1), linear);
                    }
                    twinkle.Duration = TimeSpan.FromSeconds(Math.Tau / Math.Max(0.2, g.Speed));
                    twinkle.IterationBehavior = Windows.UI.Composition.AnimationIterationBehavior.Forever;
                    v.StartAnimation("Opacity", twinkle);
                }
                layer.Children.InsertAtTop(v);
            }
        }
        if (!layer.IsVisible)
        {
            layer.IsVisible = true;
            if (_glowsFadeIn)
            {
                // in with the garland drawn by WPF (450 ms after 150 ms)
                var fade = c.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(0, 0);
                fade.InsertKeyFrame(1, 1);
                fade.Duration = TimeSpan.FromMilliseconds(450);
                fade.DelayTime = TimeSpan.FromMilliseconds(150);
                fade.DelayBehavior = Windows.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
                layer.StartAnimation("Opacity", fade);
            }
        }
        _glowsFadeIn = false;
    }

    /// <summary>A glow of this colour: strong in the middle, a soft skirt to nothing at the rim (as the garland drew it).</summary>
    private Windows.UI.Composition.CompositionBrush GlowBrush(Windows.UI.Composition.Compositor c, Color color)
    {
        if (_glowBrushes.TryGetValue(color, out var b)) return b;
        var g = c.CreateRadialGradientBrush();
        g.ColorStops.Add(c.CreateColorGradientStop(0, Windows.UI.Color.FromArgb(0xB0, color.R, color.G, color.B)));
        g.ColorStops.Add(c.CreateColorGradientStop(0.45f, Windows.UI.Color.FromArgb(0x40, color.R, color.G, color.B)));
        g.ColorStops.Add(c.CreateColorGradientStop(1, Windows.UI.Color.FromArgb(0, color.R, color.G, color.B)));
        _glowBrushes[color] = g;
        return g;
    }
}
