using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Windows' own composition over the island's window: what moves there (the lights of what hangs round the pill, the
/// falling flakes) is moved by DWM on the graphics card, and WPF doesn't draw the island again for it.
/// </summary>
public partial class MainWindow
{
    private Windows.UI.Composition.Desktop.DesktopWindowTarget? _overIsland;
    private Windows.UI.Composition.ContainerVisual? _overRoot, _overRest, _flakeLayer;   // …fades with the whole island, …with the island at rest
    private bool _overFailed;

    /// <summary>Windows' composition over the island's window (the garland's glows, the falling flakes), made once; null where it can't be had.</summary>
    private Windows.UI.Composition.ContainerVisual? OverIsland()
    {
        if (_overRoot != null || _overFailed) return _overRoot;
        if (_hwnd == IntPtr.Zero || Composition.Compositor is not { } c || Composition.TargetFor(_hwnd, topmost: true) is not { } target)
        {
            _overFailed = _hwnd != IntPtr.Zero;
            return null;
        }
        _overIsland = target;
        _overRoot = c.CreateContainerVisual();
        _overRest = c.CreateContainerVisual();
        _overRest.Opacity = (float)(_idleDim ?? 1);
        _overRoot.Children.InsertAtTop(_overRest);
        target.Root = _overRoot;
        return _overRoot;
    }

    private Windows.UI.Composition.ContainerVisual? Layer(ref Windows.UI.Composition.ContainerVisual? layer)
    {
        if (layer != null) return layer;
        if (OverIsland() == null || _overRest is not { } rest || Composition.Compositor is not { } c) return null;
        layer = c.CreateContainerVisual();
        layer.IsVisible = false;
        rest.Children.InsertAtTop(layer);
        return layer;
    }

    /// <summary>The island at rest is dimmed: what hangs round it and stands beside it too.</summary>
    private void RestDim(double to, int ms, int wait)
    {
        Fade(Island, to, ms, wait);
        Fade(SidesHost, to, ms, wait);
        if (_overRest is not { } rest || Composition.Compositor is not { } c) return;
        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, (float)to);
        fade.Duration = TimeSpan.FromMilliseconds(Math.Max(1, ms));
        if (wait > 0) fade.DelayTime = TimeSpan.FromMilliseconds(wait);
        rest.StartAnimation("Opacity", fade);
    }

    /// <summary>
    /// The whole island fades to this, together with what is composed over it: that knows nothing of WPF's opacity (the
    /// garland's lights stayed on over an island made see-through, and in the pictures taken of the screen).
    /// </summary>
    private void FadeIsland(double to, int ms, Action? completed = null)
    {
        Fade(Root, to, ms, 0, completed);
        if (_overRoot is not { } over || Composition.Compositor is not { } c) return;
        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, (float)to);
        fade.Duration = TimeSpan.FromMilliseconds(Math.Max(1, ms));
        over.StartAnimation("Opacity", fade);
    }

    /// <summary>The same at once (a picture of the screen is being taken without the island).</summary>
    private void SetIslandOpacity(double to)
    {
        Root.BeginAnimation(OpacityProperty, null);   // a fade that has ended would hold what it came to
        Root.Opacity = to;
        if (_overRoot is not { } over) return;
        over.StopAnimation("Opacity");
        over.Opacity = (float)to;
    }

    // ---------------------------------------------------------------- the island's own falling flakes in Windows' composition

    private readonly List<Windows.UI.Composition.SpriteVisual> _flakeDots = [];
    private Windows.UI.Composition.CompositionBrush? _flakeBrush;

    /// <summary>
    /// The flakes falling onto the island (and off it) drawn where SnowLayer says they are, each tick of the snow:
    /// moving a handful of dots on the card instead of drawing the island's window again. False where composition
    /// can't be had: SnowLayer draws them itself then.
    /// </summary>
    private bool ShowIslandFlakes(bool seen)
    {
        if (Layer(ref _flakeLayer) is not { } layer || Composition.Compositor is not { } c) return false;
        if (!seen || SnowLayer.Visibility != Visibility.Visible) { if (layer.IsVisible) layer.IsVisible = false; return true; }
        // nothing falling, nothing shown: the card is left alone (every tick it was told again to hide what was hidden)
        if (_flakeDotsShown == 0 && !SnowLayer.FallingDots.Any()) return true;
        Matrix m;
        try { m = SnowLayer.TransformToAncestor(this) is Transform t ? t.Value : Matrix.Identity; }
        catch (InvalidOperationException) { layer.IsVisible = false; return true; }
        if (_flakeBrush == null)
        {
            var g = c.CreateRadialGradientBrush();   // as the flakes SnowLayer draws: white in the middle, nothing at the rim
            g.ColorStops.Add(c.CreateColorGradientStop(0, Windows.UI.Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF)));
            g.ColorStops.Add(c.CreateColorGradientStop(1, Windows.UI.Color.FromArgb(0, 0xF0, 0xF6, 0xFF)));
            _flakeBrush = g;
        }
        double k = Dpi, scale = Math.Sqrt(Math.Abs(m.Determinant));
        int n = 0;
        foreach (var (at, radius, alpha) in SnowLayer.FallingDots)
        {
            if (n == _flakeDots.Count)
            {
                var v = c.CreateSpriteVisual();
                v.Brush = _flakeBrush;
                layer.Children.InsertAtTop(v);
                _flakeDots.Add(v);
            }
            var dot = _flakeDots[n++];
            var p = m.Transform(at);
            double r = radius * scale;
            dot.Size = new System.Numerics.Vector2((float)(r * 2 * k));
            dot.Offset = new System.Numerics.Vector3((float)((p.X - r) * k), (float)((p.Y - r) * k), 0);
            dot.Opacity = (float)alpha;
            dot.IsVisible = true;
        }
        for (int i = n; i < _flakeDotsShown; i++) _flakeDots[i].IsVisible = false;
        _flakeDotsShown = n;
        if (!layer.IsVisible) layer.IsVisible = true;
        return true;
    }

    private int _flakeDotsShown;

    /// <summary>The flakes on the card away at once (only if they were ever made: no composition is set up for this).</summary>
    private void HideIslandFlakes()
    {
        if (_flakeLayer != null) _flakeLayer.IsVisible = false;
        for (int i = 0; i < _flakeDotsShown; i++) _flakeDots[i].IsVisible = false;
        _flakeDotsShown = 0;
    }
}
