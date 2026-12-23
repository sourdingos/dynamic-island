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
/// background, its glass. One blurred picture of all that is under the content, cut to where the plates are at the moment; kept
/// at half the size, so the blur costs little. In the see-through island, which has no picture of what is behind it, the glass
/// takes one for the plates alone.
/// </summary>
public partial class MainWindow
{
    private int PlateBlur => Lite ? 0 : (int)Math.Clamp(LookNum("tiles.blur", 0), 0, 100);
    private bool PlatesBlurred => PlateBlur > 0 && _mode == Mode.Expanded && Tiles.Clear < 100;
    /// <summary>The see-through island with a picture of what is behind it, for its plates only.</summary>
    private bool ClearBlur => ClearGlass && PlatesBlurred && _settings.Glass && FrostCanGrab;
    private double PlateBlurRadius => 3 + PlateBlur * 0.42;

    private Rectangle? _plateBlur;
    private BlurEffect? _plateBlurEffect;
    private VisualBrush? _plateBlurBrush;
    private readonly List<(Border Plate, FrameworkElement? In)> _plates = [];   // …and the scrolled page it is on
    private readonly List<(Rect At, double Radius, Rect Seen)> _platesAt = [];
    private DispatcherTimer? _platesLook;
    private bool _platesWatched;
    private Geometry _platesClip = Geometry.Empty;

    /// <summary>The setting, the mode or the glass has changed.</summary>
    private void ApplyPlateBlur()
    {
        if (!PlatesBlurred)
        {
            if (!_platesWatched) return;
            _platesWatched = false;
            IslandContent.LayoutUpdated -= PlatesMoved;
            _platesLook?.Stop();
            _plates.Clear();
            _platesAt.Clear();
            PlateBlurHost.Visibility = Visibility.Collapsed;
            if (_plateBlurBrush != null) _plateBlurBrush.Visual = null;   // nothing is drawn a second time for it
            FrostHost.Clip = _outlineNow;
            ApplyLiquidBlur();
            CaptureFrost();
            return;
        }
        if (_plateBlur == null)
        {
            _plateBlurEffect = new BlurEffect { KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
            _plateBlurBrush = new VisualBrush { ViewboxUnits = BrushMappingMode.Absolute, ViewportUnits = BrushMappingMode.RelativeToBoundingBox, Stretch = Stretch.Fill };
            _plateBlur = new Rectangle { Fill = _plateBlurBrush, Effect = _plateBlurEffect, IsHitTestVisible = false, CacheMode = new BitmapCache(0.5) };
            PlateBlurHost.Children.Add(_plateBlur);
            _platesLook = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
            _platesLook.Tick += (_, _) => { _platesLook.Stop(); if (AtItsSize) FindPlates(); else _platesLook.Start(); };
        }
        _plateBlurEffect!.Radius = PlateBlurRadius;
        if (!_platesWatched)
        {
            _platesWatched = true;
            IslandContent.LayoutUpdated += PlatesMoved;
            HidePlateBlur();
        }
        if (ClearBlur) { PlateBlurHost.Visibility = Visibility.Collapsed; _plateBlurBrush!.Visual = null; ApplyLiquidBlur(); CaptureFrost(); }
        _platesLook!.Stop();
        _platesLook.Start();
    }

    /// <summary>Another page comes in, or the island is on its way: the plates are looked for once they are there.</summary>
    private void HidePlateBlur()
    {
        if (!_platesWatched) return;
        _plates.Clear();
        _platesAt.Clear();
        PlateBlurHost.BeginAnimation(OpacityProperty, null);
        PlateBlurHost.Opacity = 0;
        if (ClearBlur) FrostHost.Clip = _platesClip = Geometry.Empty;
        _platesLook?.Stop();
        _platesLook?.Start();
    }

    /// <summary>With every layout (a page scrolls, a list grows): the plates known stay covered in the same frame, new ones a moment later.</summary>
    private void PlatesMoved(object? sender, EventArgs e)
    {
        if (_plates.Count > 0) CutToPlates();
        if (_platesLook is { IsEnabled: false }) _platesLook.Start();
    }

    /// <summary>Every plate of the page that is on the screen: whatever is painted with the plates' brush.</summary>
    private void FindPlates()
    {
        if (!PlatesBlurred) return;
        var r = Application.Current.Resources;
        object rest = r["TileBg"], hover = r["TileBgHover"];
        _plates.Clear();
        void Look(DependencyObject at, FrameworkElement? scroll)
        {
            int n = VisualTreeHelper.GetChildrenCount(at);
            for (int i = 0; i < n; i++)
            {
                if (VisualTreeHelper.GetChild(at, i) is not UIElement { IsVisible: true } child) continue;
                if (child is Border b && b.Background is { } back && (ReferenceEquals(back, rest) || ReferenceEquals(back, hover))) _plates.Add((b, scroll));
                Look(child, child is ScrollViewer or Views.ClipScroll ? (FrameworkElement)child : scroll);
            }
        }
        Look(ExpandedView, null);
        if (_plateBlurBrush!.Visual == null && !ClearBlur) { _plateBlurBrush.Visual = BackLayers; PlateBlurHost.Visibility = Visibility.Visible; }
        CutToPlates();
        if (_plates.Count > 0 && PlateBlurHost.Opacity < 1 && !PlateBlurHost.HasAnimatedProperties)
            PlateBlurHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 160)));
    }

    private void CutToPlates()
    {
        double w = Math.Max(1, Island.ActualWidth), h = Math.Max(1, Island.ActualHeight);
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
        if (now.SequenceEqual(_platesAt)) return;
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
        if (ClearBlur) FrostHost.Clip = all; else PlateBlurHost.Clip = all;
    }
}
