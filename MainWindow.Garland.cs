using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// What hangs round the folded pill: the New Year's garland (Settings > Appearance > New Year) or a decoration for any day (Own:
/// Settings > Appearance > Decorations), shown only while the pill is folded and can be seen (not open, in a game or anything
/// full screen). WPF draws it once; its lights twinkle and its small things move in Windows' composition over the island's
/// window, on the graphics card, so the island is not drawn again for it (where composition can't be had, WPF draws them
/// itself, a few times a second). Light graphics: all of it stands still.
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
        var kind = GarlandKind;
        if (!Views.GarlandView.Known(kind)) kind = "";
        Garland.Kind = kind;
        Garland.Tint = GarlandTint(kind);
        Garland.Sound = [];
        Garland.Docked = TopNotch;
        Garland.NoStrands = _edge == Edge.Bottom;   // in a taskbar along the bottom (or at the bottom edge) they would hang off the screen
        Garland.Still = GarlandPace == 0;
        Garland.GlowElsewhere = kind.Length > 0 && GlowLayer() != null;
        // standing still, it is kept as a ready picture: the island is drawn again for its music and its waves many
        // times a second, and the garland's hundreds of little lines were drawn again with it each time
        Garland.CacheMode = Garland.GlowElsewhere || Garland.Still && kind != "music" ? new BitmapCache { RenderAtScale = Dpi, SnapsToDevicePixels = true } : null;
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
        if (_sidesShown) PlaceSides();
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
        if (Garland.Still != (GarlandPace == 0)) { ApplyGarland(); return; }   // light graphics have come or gone meanwhile
        if (!AtItsSize) { _garlandTimer.Interval = TimeSpan.FromMilliseconds(60); return; }   // back soon after it has got there
        var size = new Size(_w.Target, _h.Target);
        bool anew = size != _garlandSize;
        if (Garland.CacheMode is BitmapCache kept && kept.RenderAtScale != Dpi) kept.RenderAtScale = Dpi;   // on another screen now
        if (anew) { _garlandSize = size; Garland.Corner = RestRadius(size.Height); Garland.Round(size); StretchGarland(); }
        if (!_garlandShown)
        {
            _garlandShown = _glowsFadeIn = anew = true;
            _garlandOn = _mode;
            Garland.Visibility = Visibility.Visible;
            Garland.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, GarlandIn));
        }
        if (anew) Garland.UpdateLayout();   // built now: the lights on the card are placed by it
        // nothing to draw here: the lights twinkle on the card. Now it is only watched that the pill is still seen, and where
        _garlandTimer.Interval = TimeSpan.FromMilliseconds(Garland.GlowElsewhere ? 200 : Garland.Moves ? 40 : 100);
        if (Garland.GlowElsewhere) ShowGlows();
        else if (!Garland.Still && !(_beating && Garland.Moves)) Garland.Step(dt * GarlandPace);   // (what moves goes with the capsule's beat; lights alone twinkle here)
    }

    /// <summary>How fast it lives: 0 stands still (light graphics, or chosen so), 1 as it was made. The New Year's garlands know only these two.</summary>
    private double GarlandPace => Lite ? 0 : Views.GarlandView.Decors.Contains(Garland.Kind) ? _settings.DecorPace switch { "none" => 0, "calm" => 0.55, "lively" => 1.7, _ => 1 } : 1;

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
    }
    private double _garlandK = 1;

    // ---------------------------------------------------------------- the lights' glow in Windows' composition

    private Windows.UI.Composition.ContainerVisual? _glowLayer;
    private bool _glowsFadeIn;
    private (int Built, string Kind, double Dpi, double Pace) _glowsOf = (-1, "", 0, 0);   // what they were made of
    private Matrix _glowsMade, _glowsAt;   // where the garland was then, and where they have followed it
    private int _glowRebuilds;
    private long _glowsSince;
    private readonly List<Windows.UI.Composition.SpriteVisual> _soundBars = [];
    private readonly Dictionary<Color, Windows.UI.Composition.CompositionBrush> _glowBrushes = [];

    private Windows.UI.Composition.ContainerVisual? GlowLayer() => Layer(ref _glowLayer);

    private void HideGlows()
    {
        if (_glowLayer != null) _glowLayer.IsVisible = false;
    }

    /// <summary>Where the garland is in the window: the pill leans to the pointer, gives way under it, stretches.</summary>
    private Matrix? GarlandAt()
    {
        try { return Garland.TransformToAncestor(this) is Transform t ? t.Value : null; }
        catch (InvalidOperationException) { return null; }   // not in the window yet
    }

    /// <summary>With every frame of the island: what Windows draws of it goes along with the pill, as it is.</summary>
    private void FollowGlows()
    {
        if (_glowLayer is not { IsVisible: true } layer || GarlandAt() is not { } now || now == _glowsAt || !_glowsMade.HasInverse) return;
        _glowsAt = now;
        var way = _glowsMade;
        way.Invert();
        way *= now;
        layer.TransformMatrix = new System.Numerics.Matrix4x4((float)way.M11, (float)way.M12, 0, 0, (float)way.M21, (float)way.M22, 0, 0, 0, 0, 1, 0, (float)(way.OffsetX * _glowsOf.Dpi), (float)(way.OffsetY * _glowsOf.Dpi), 0, 1);
    }

    /// <summary>
    /// The lights and the small things that move: made again when the garland was built anew, each living by itself
    /// (animations DWM runs: nothing here is done per frame).
    /// </summary>
    private void ShowGlows()
    {
        if (GlowLayer() is not { } layer || Composition.Compositor is not { } c || GarlandAt() is not { } m) return;
        double k = Dpi, pace = GarlandPace;
        var made = (Garland.Builds, Garland.Kind, k, pace);
        // (of another size as a whole, as under another scale of the island: drawn sharp again)
        if (made == _glowsOf && Math.Abs(m.Determinant / _glowsMade.Determinant - 1) < 0.02) FollowGlows();
        else
        {
            if (made.Kind != _glowsOf.Kind) _glowsSince = Environment.TickCount64;
            _glowsOf = made;
            _glowsMade = _glowsAt = m;
            layer.TransformMatrix = System.Numerics.Matrix4x4.Identity;
            // made again for a longer pill, everything goes on from where it was
            double since = (Environment.TickCount64 - _glowsSince) / 1000.0 * pace;
            _glowRebuilds++;
            foreach (var old in layer.Children.ToList()) { layer.Children.Remove(old); old.Dispose(); }
            _soundBars.Clear();
            var linear = c.CreateLinearEasingFunction();
            double scale = Math.Sqrt(Math.Abs(m.Determinant)) * k;
            foreach (var g in Garland.Glows)
            {
                var v = LightVisual(c, g.Color, g.Radius * scale);
                var at = m.Transform(g.At);
                v.Offset = new System.Numerics.Vector3((float)(at.X * k) - v.Size.X / 2, (float)(at.Y * k) - v.Size.Y / 2, 0);
                if (pace == 0) v.Opacity = (float)Math.Clamp(g.Base + g.Amp * 0.75, 0, 1);
                else
                {
                    // one turn of its sine, round and round
                    var twinkle = c.CreateScalarKeyFrameAnimation();
                    const int steps = 12;
                    for (int i = 0; i <= steps; i++)
                    {
                        float f = i / (float)steps;
                        twinkle.InsertKeyFrame(f, (float)Math.Clamp(g.Base + g.Amp * Math.Sin(g.Phase + since * g.Speed + f * Math.Tau), 0, 1), linear);
                    }
                    Forever(twinkle, Math.Tau / Math.Max(0.2, g.Speed) / pace);
                    v.StartAnimation("Opacity", twinkle);
                }
                layer.Children.InsertAtTop(v);
            }
            foreach (var mover in Garland.Movers) layer.Children.InsertAtTop(MoverVisual(c, mover, m, k, pace, Views.GarlandView.Frac(mover.Phase + since / mover.Seconds), linear));
            foreach (var bar in Garland.Bars)
            {
                // it stands on the rim and grows outwards
                var v = c.CreateSpriteVisual();
                v.Brush = c.CreateColorBrush(Windows.UI.Color.FromArgb(bar.Color.A, bar.Color.R, bar.Color.G, bar.Color.B));
                var at = m.Transform(bar.At);
                v.Size = new System.Numerics.Vector2((float)(Views.GarlandView.BarLeast * scale), (float)(Views.GarlandView.BarThick * scale));
                v.AnchorPoint = new System.Numerics.Vector2(0, 0.5f);
                v.Offset = new System.Numerics.Vector3((float)(at.X * k), (float)(at.Y * k), 0);
                v.RotationAngleInDegrees = (float)(Math.Atan2(bar.Out.Y, bar.Out.X) * 180 / Math.PI);
                layer.Children.InsertAtTop(v);
                _soundBars.Add(v);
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

    private static void Forever(Windows.UI.Composition.KeyFrameAnimation a, double seconds)
    {
        a.Duration = TimeSpan.FromSeconds(seconds);
        a.IterationBehavior = Windows.UI.Composition.AnimationIterationBehavior.Forever;
    }

    private Windows.UI.Composition.SpriteVisual LightVisual(Windows.UI.Composition.Compositor c, Color color, double radius)
    {
        var v = c.CreateSpriteVisual();
        v.Brush = GlowBrush(c, color);
        v.Size = new System.Numerics.Vector2((float)(radius * 2));
        return v;
    }

    /// <summary>A small picture going its way round and round: its place, strength, turn and size at each step of the way, the card fills in between.</summary>
    private Windows.UI.Composition.Visual MoverVisual(Windows.UI.Composition.Compositor c, Views.GarlandView.Mover m, Matrix place, double k, double pace, double phase, Windows.UI.Composition.CompositionEasingFunction linear)
    {
        double scale = Math.Sqrt(Math.Abs(place.Determinant)) * k;
        Windows.UI.Composition.Visual v;
        if (m.Picture is [{ Form: Views.GarlandView.Form.Light } only]) v = LightVisual(c, only.Color, only.W * scale);
        else
        {
            var shape = c.CreateShapeVisual();
            shape.Size = new System.Numerics.Vector2((float)(m.Half * 2 * scale));
            foreach (var b in m.Picture) shape.Shapes.Add(BitShape(c, b, scale, m.Half));
            v = shape;
        }
        float half = v.Size.X / 2;
        v.CenterPoint = new System.Numerics.Vector3(half, half, 0);
        System.Numerics.Vector3 Corner(Views.GarlandView.Pose p)
        {
            var at = place.Transform(new Point(p.X, p.Y));
            return new((float)(at.X * k) - half, (float)(at.Y * k) - half, 0);
        }

        var first = m.Way(phase);
        v.Offset = Corner(first);
        v.Opacity = (float)Math.Clamp(first.Strength, 0, 1);
        v.RotationAngleInDegrees = (float)first.Turn;
        v.Scale = new System.Numerics.Vector3((float)first.Size, (float)first.Size, 1);
        if (pace == 0) return v;

        // from its own part of the way to the end of it, over to the start (unseen there, or the same place), and on to where it set out
        var steps = new List<(float When, Views.GarlandView.Pose At)> { (0, first) };
        void Step(double when, double u) { if (when > steps[^1].When + 0.0001 && when < 0.9999) steps.Add(((float)when, m.Way(u))); }
        for (int i = 0; i <= m.Steps; i++) Step(i / (double)m.Steps - phase, i / (double)m.Steps);
        for (int i = 0; i <= m.Steps; i++) Step(1 - phase + (i == 0 ? 0.0002 : i / (double)m.Steps), i / (double)m.Steps);
        steps.Add((1, first));

        double seconds = m.Seconds / pace;
        var way = c.CreateVector3KeyFrameAnimation();
        foreach (var (when, p) in steps) way.InsertKeyFrame(when, Corner(p), linear);
        Forever(way, seconds);
        v.StartAnimation("Offset", way);
        void Follow(string what, Func<Views.GarlandView.Pose, double> of)
        {
            if (steps.All(s => Math.Abs(of(s.At) - of(first)) < 0.002)) return;
            var a = c.CreateScalarKeyFrameAnimation();
            foreach (var (when, p) in steps) a.InsertKeyFrame(when, (float)of(p), linear);
            Forever(a, seconds);
            v.StartAnimation(what, a);
        }
        Follow("Opacity", p => Math.Clamp(p.Strength, 0, 1));
        Follow("RotationAngleInDegrees", p => p.Turn);
        Follow("Scale.X", p => p.Size);
        Follow("Scale.Y", p => p.Size);
        return v;
    }

    private Windows.UI.Composition.CompositionShape BitShape(Windows.UI.Composition.Compositor c, Views.GarlandView.Bit b, double scale, double half)
    {
        var at = new System.Numerics.Vector2((float)((b.X + half) * scale), (float)((b.Y + half) * scale));
        var size = new System.Numerics.Vector2((float)(b.W * scale), (float)(b.H * scale));
        Windows.UI.Composition.CompositionGeometry form;
        if (b.Form == Views.GarlandView.Form.Bar)
        {
            var bar = c.CreateRoundedRectangleGeometry();
            bar.Size = size;
            bar.Offset = at - size / 2;
            bar.CornerRadius = new System.Numerics.Vector2((float)(b.Corner * scale));
            form = bar;
        }
        else
        {
            var dot = c.CreateEllipseGeometry();
            dot.Center = at;
            dot.Radius = size;
            form = dot;
        }
        var shape = c.CreateSpriteShape(form);
        Windows.UI.Composition.CompositionBrush brush = b.Form == Views.GarlandView.Form.Light ? GlowBrush(c, b.Color) : c.CreateColorBrush(Windows.UI.Color.FromArgb(b.Color.A, b.Color.R, b.Color.G, b.Color.B));
        if (b.Line > 0) { shape.StrokeBrush = brush; shape.StrokeThickness = (float)(b.Line * scale); }
        else shape.FillBrush = brush;
        if (b.Turn != 0) { shape.CenterPoint = at; shape.RotationAngleInDegrees = (float)b.Turn; }
        return shape;
    }

    /// <summary>The bars on the rim, as long as the sound is now.</summary>
    private void PushSoundBars(float[] levels)
    {
        Garland.Sound = levels;
        if (!Garland.GlowElsewhere) { Garland.InvalidateVisual(); return; }
        if (_soundBars.Count != Garland.Bars.Count) return;   // being made anew
        for (int i = 0; i < _soundBars.Count; i++)
        {
            var v = _soundBars[i];
            float length = (float)(Garland.BarLength(Garland.Bars[i]) * _glowsOf.Dpi);
            if (Math.Abs(v.Size.X - length) > 0.4f) v.Size = new System.Numerics.Vector2(length, v.Size.Y);
        }
    }

    /// <summary>A glow of this colour: strong in the middle, a soft skirt to nothing at the rim (as the garland drew it).</summary>
    private Windows.UI.Composition.CompositionBrush GlowBrush(Windows.UI.Composition.Compositor c, Color color)
    {
        if (_glowBrushes.TryGetValue(color, out var b)) return b;
        var g = c.CreateRadialGradientBrush();
        g.ColorStops.Add(c.CreateColorGradientStop(0, Windows.UI.Color.FromArgb((byte)(0xB0 * color.A / 255), color.R, color.G, color.B)));
        g.ColorStops.Add(c.CreateColorGradientStop(0.45f, Windows.UI.Color.FromArgb((byte)(0x40 * color.A / 255), color.R, color.G, color.B)));
        g.ColorStops.Add(c.CreateColorGradientStop(1, Windows.UI.Color.FromArgb(0, color.R, color.G, color.B)));
        if (_glowBrushes.Count > 300) _glowBrushes.Clear();   // with every song's colours there are more; what is on the card keeps its own
        return _glowBrushes[color] = g;
    }
}
