using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: what lies behind the plates of the open island, blurred (Settings → Appearance → Plates): its photo, its moving
/// background, its glass. One blurred picture of all that is under the content, made and kept at a half or a quarter of its size,
/// so the blur costs little, and cut to where the plates are at the moment. In the see-through island, which has no picture of
/// what is behind it, the glass takes one for the plates alone.
/// It is there together with the plates, from the first frame on: they are looked for in the very layout that brings them, and
/// while a page slides or comes out of nothing the blur goes along with every frame (<see cref="FollowPlates"/>).
/// </summary>
public partial class MainWindow
{
    private int PlateBlur => Lite ? 0 : (int)Math.Clamp(LookNum("tiles.blur", 0), 0, 100);
    /// <summary>The open view is to be seen: the island is open, or folds and the view is still on its way out.</summary>
    private bool OpenViewSeen => _mode == Mode.Expanded || ExpandedView.Visibility == Visibility.Visible && !_openWarm;
    private bool PlatesBlurred => PlateBlur > 0 && OpenViewSeen && Tiles.Clear < 100;
    /// <summary>The see-through island with a picture of what is behind it, for its plates only.</summary>
    private bool ClearBlur => ClearGlass && PlatesBlurred && _settings.Glass && FrostCanGrab;
    /// <summary>There is something to blur: a plain island is one colour, and that stays what it is.</summary>
    private bool BehindPlates => Season.Visibility == Visibility.Visible || PhotoHost.Visibility == Visibility.Visible || FrostHost.Visibility == Visibility.Visible;
    private double PlateBlurRadius => 3 + PlateBlur * 0.42;

    private Rectangle? _plateBlur;
    private Canvas? _plateBlurKept;      // the blur is inside what is kept: on the same element it would be worked out for every frame of the island
    private BlurEffect? _plateBlurEffect;
    private VisualBrush? _plateBlurBrush;
    private readonly List<(Border Plate, FrameworkElement? In)> _plates = [];   // …and the scrolled page it is on
    private readonly List<(Rect At, double Radius, Rect Seen)> _platesAt = [];
    private DispatcherTimer? _platesLook;
    private bool _platesWatched, _platesDue, _platesFollowed;
    private int _platesStill;
    private long _platesLookedAt;
    private TimeSpan _platesRest;
    private Geometry _platesClip = Geometry.Empty;

    /// <summary>The setting, the mode or the glass has changed.</summary>
    private void ApplyPlateBlur()
    {
        if (!PlatesBlurred || !BehindPlates)
        {
            if (!_platesWatched) return;
            _platesWatched = false;
            IslandContent.LayoutUpdated -= PlatesMoved;
            _platesLook?.Stop();
            _plates.Clear();
            _platesAt.Clear();
            _platesClip = Geometry.Empty;
            PlateBlurHost.Visibility = Visibility.Collapsed;
            if (_plateBlurBrush != null) _plateBlurBrush.Visual = null;   // nothing is drawn a second time for it
            FrostShape.Clip = _outlineNow;
            ApplyLiquidBlur();
            CaptureFrost();
            return;
        }
        if (_plateBlur == null)
        {
            _plateBlurEffect = new BlurEffect { KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            _plateBlurBrush = new VisualBrush { ViewboxUnits = BrushMappingMode.Absolute, ViewportUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
            _plateBlur = new Rectangle { Fill = _plateBlurBrush, Effect = _plateBlurEffect, IsHitTestVisible = false };
            _plateBlurKept = new Canvas { Children = { _plateBlur } };
            PlateBlurHost.Children.Add(_plateBlurKept);
            _platesLook = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
            _platesLook.Tick += (_, _) => { _platesLook.Stop(); FindPlates(); CutToPlates(); };
        }
        _plateBlurEffect!.Radius = PlateBlurRadius;
        // well blurred, nothing finer than some pixels is left of it: a smaller picture looks the same for a part of the work
        double kept = PlateBlurRadius >= 16 ? 0.25 : 0.5;
        if (_plateBlurKept!.CacheMode is not BitmapCache c || c.RenderAtScale != kept) _plateBlurKept.CacheMode = new BitmapCache(kept);
        if (!_platesWatched)
        {
            _platesWatched = true;
            IslandContent.LayoutUpdated += PlatesMoved;
            ClipToPlates();
        }
        if (ClearBlur) { PlateBlurHost.Visibility = Visibility.Collapsed; _plateBlurBrush!.Visual = null; ApplyLiquidBlur(); CaptureFrost(); }
        _platesDue = true;
        _platesLook!.Stop();
        _platesLook.Start();   // other colours alone bring no layout
    }

    /// <summary>
    /// With every layout (another page, a scrolled one, a list that has grown), before it is drawn: the plates are looked for, though
    /// never for more than a small part of the time, and the blur is cut to them.
    /// </summary>
    private void PlatesMoved(object? sender, EventArgs e)
    {
        if (_platesDue || Stopwatch.GetElapsedTime(_platesLookedAt) > _platesRest) FindPlates();
        else if (_platesLook is { IsEnabled: false }) _platesLook.Start();
        CutToPlates();
        FadePlateBlur();
        FollowPlates();
    }

    /// <summary>Every plate of the page that is on the screen: whatever is painted with the plates' brush.</summary>
    private void FindPlates()
    {
        if (!_platesWatched) return;
        long from = Stopwatch.GetTimestamp();
        _platesDue = false;
        var r = Application.Current.Resources;
        object rest = r["TileBg"], hover = r["TileBgHover"];
        _plates.Clear();
        void Look(DependencyObject at, FrameworkElement? scroll)
        {
            int n = VisualTreeHelper.GetChildrenCount(at);
            for (int i = 0; i < n; i++)
            {
                // (a page that is only being drawn ahead is not there yet)
                if (VisualTreeHelper.GetChild(at, i) is not UIElement { IsVisible: true } child || child == _pageDue) continue;
                if (child is Border b && b.Background is { } back && (ReferenceEquals(back, rest) || ReferenceEquals(back, hover))) _plates.Add((b, scroll));
                Look(child, child is ScrollViewer or Views.ClipScroll ? (FrameworkElement)child : scroll);
            }
        }
        Look(ExpandedView, null);
        if (_plateBlurBrush!.Visual == null && !ClearBlur) { _plateBlurBrush.Visual = BackLayers; PlateBlurHost.Visibility = Visibility.Visible; }
        _platesLookedAt = Stopwatch.GetTimestamp();
        _platesRest = Stopwatch.GetElapsedTime(from, _platesLookedAt) * 50;
    }

    /// <summary>The blur is cut to where the plates known are now. True: they have moved.</summary>
    private bool CutToPlates()
    {
        // as large as the island is going to be, in steps: a picture of another size for every frame of its way would be made anew each time
        static double Room(double now, double goal) => Math.Ceiling(Math.Max(1, Math.Max(now, goal)) / 32) * 32;
        double w = Room(Island.ActualWidth, _w.Target), h = Room(Island.ActualHeight, _h.Target);
        if (_plateBlur!.Width != w || _plateBlur.Height != h)
        {
            (_plateBlur.Width, _plateBlur.Height) = (w, h);
            _plateBlurBrush!.Viewbox = new Rect(0, 0, w, h);
        }
        var now = new List<(Rect At, double Radius, Rect Seen)>(_plates.Count);
        foreach (var (plate, scroll) in _plates)
        {
            if (!plate.IsVisible || plate.ActualWidth < 4) continue;
            try
            {
                var at = plate.TransformToAncestor(IslandBody).TransformBounds(new Rect(plate.RenderSize));
                var seen = scroll == null ? Rect.Empty : scroll.TransformToAncestor(IslandBody).TransformBounds(scroll is ScrollViewer s ? new Rect(0, 0, s.ViewportWidth, s.ViewportHeight) : new Rect(scroll.RenderSize));
                if (scroll != null && !seen.IntersectsWith(at)) continue;
                now.Add((at, plate.CornerRadius.TopLeft, scroll == null || seen.Contains(at) ? Rect.Empty : seen));
            }
            catch (InvalidOperationException) { }   // gone from the page meanwhile
        }
        if (now.SequenceEqual(_platesAt)) return false;
        _platesAt.Clear();
        _platesAt.AddRange(now);
        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var (at, radius, seen) in now)
        {
            double r = Math.Min(radius, Math.Min(at.Width, at.Height) / 2);
            Geometry shape = new RectangleGeometry(at, r, r);
            if (!seen.IsEmpty) shape = new CombinedGeometry(GeometryCombineMode.Intersect, shape, new RectangleGeometry(seen));   // half scrolled away
            all.Children.Add(shape);
        }
        all.Freeze();
        _platesClip = all;
        ClipToPlates();
        return true;
    }

    /// <summary>The plates, and of them what is on the island: on its way from one size to another it is narrower than the page.</summary>
    private void ClipToPlates()
    {
        var clip = _platesClip;
        if (_outlineNow is { } outline && !clip.IsEmpty() && outline.Bounds is { Width: > 12, Height: > 12 } b && !Rect.Inflate(b, -4, -4).Contains(clip.Bounds))
        {
            clip = new CombinedGeometry(GeometryCombineMode.Intersect, clip, outline);
            clip.Freeze();
        }
        if (ClearBlur) FrostShape.Clip = clip; else PlateBlurHost.Clip = clip;
    }

    /// <summary>As much is seen of it as of the open view, which comes out of nothing and goes back there. True: it has changed.</summary>
    private bool FadePlateBlur()
    {
        double seen = _content.ContainsKey(ExpandedView) ? ExpandedView.Opacity : 1;
        UIElement host = PlateBlurHost;
        if (ClearBlur) { host = FrostHost; if (!_frostCovers) return false; }
        if (Math.Abs(host.Opacity - seen) < 0.001) return false;
        host.BeginAnimation(OpacityProperty, null);
        host.Opacity = seen;
        return true;
    }

    /// <summary>Pages slide, grow and fade without any layout: the blur goes along, frame by frame, till nothing of them has moved for a few.</summary>
    private void FollowPlates()
    {
        _platesStill = 0;
        if (_platesFollowed) return;
        _platesFollowed = true;
        CompositionTarget.Rendering += PlatesFrame;
    }

    private void PlatesFrame(object? sender, EventArgs e)
    {
        if (_platesWatched && (CutToPlates() | FadePlateBlur())) { _platesStill = 0; return; }
        if (_platesWatched && ++_platesStill < 5) return;
        _platesFollowed = false;
        CompositionTarget.Rendering -= PlatesFrame;
    }
}
