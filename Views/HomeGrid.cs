using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Home's tiles on their grid (<see cref="HomeLayout"/>). A tile with no cells given is as wide as the page and as high
/// as it wants. While Home is being changed the tiles slide to their new places.
/// </summary>
public sealed class HomeGrid : Panel
{
    public const double Cell = 63.5, Row = 64, Gap = 8;

    public static double Across(int cols) => cols * Cell + (cols - 1) * Gap;
    public static double Down(int rows) => rows * Row + (rows - 1) * Gap;

    /// <summary>How many cells a tile takes, across and down; (0, 0): the whole width, its own height.</summary>
    public static readonly DependencyProperty CellsProperty = DependencyProperty.RegisterAttached("Cells", typeof(Size), typeof(HomeGrid),
        new FrameworkPropertyMetadata(new Size(0, 0), FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));
    public static void SetCells(UIElement e, int cols, int rows) => e.SetValue(CellsProperty, new Size(cols, rows));
    private static (int Cols, int Rows) CellsOf(UIElement e) => e.GetValue(CellsProperty) is Size s ? ((int)s.Width, (int)s.Height) : (0, 0);

    /// <summary>A strip (the music, the weather): it takes the free cells to its right too.</summary>
    public static readonly DependencyProperty FillsProperty = DependencyProperty.RegisterAttached("Fills", typeof(bool), typeof(HomeGrid),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));
    public static void SetFills(UIElement e, bool on) => e.SetValue(FillsProperty, on);

    /// <summary>The tiles slide to their new places (all but <see cref="Held"/>).</summary>
    public bool Glide { get; set; }
    /// <summary>The tile in the hand: it is moved by whoever holds it.</summary>
    public UIElement? Held { get; set; }
    /// <summary>The tiles have their places (again).</summary>
    public event Action? Arranged;

    private readonly Dictionary<UIElement, Rect> _slots = [];

    /// <summary>Where a tile stands (without its sliding or being carried).</summary>
    public Rect SlotOf(UIElement tile) => _slots.GetValueOrDefault(tile);

    private List<UIElement> Shown => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();

    protected override Size MeasureOverride(Size avail)
    {
        double width = double.IsInfinity(avail.Width) ? Across(HomeLayout.Columns) : avail.Width;
        // those that stand across tell their own height; the cells of the others are known without asking them
        foreach (var c in Shown) if (CellsOf(c).Rows == 0) c.Measure(new Size(width, double.PositiveInfinity));
        var (slots, height) = Places(width);
        foreach (var (c, slot) in slots) if (CellsOf(c).Rows != 0) c.Measure(slot.Size);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (slots, _) = Places(final.Width);
        foreach (var gone in _slots.Keys.Where(k => !slots.ContainsKey(k)).ToList()) _slots.Remove(gone);
        foreach (var (tile, slot) in slots)
        {
            tile.Arrange(slot);
            if (Glide && tile != Held && _slots.TryGetValue(tile, out var was) && (Math.Abs(was.X - slot.X) > 0.5 || Math.Abs(was.Y - slot.Y) > 0.5)) SlideFrom(tile, was, slot);
            _slots[tile] = slot;
        }
        Arranged?.Invoke();
        return final;
    }

    private (Dictionary<UIElement, Rect> Slots, double Height) Places(double width)
    {
        var tiles = Shown;
        var packed = HomeLayout.Pack(tiles.Select(CellsOf).ToList(), i => tiles[i].GetValue(FillsProperty) is true);
        var slots = new Dictionary<UIElement, Rect>();
        double top = 0, below = 0;
        int band = 0;
        for (int i = 0; i < tiles.Count; i++)
        {
            var s = packed[i];
            if (s.Band != band) { band = s.Band; if (below > top) top = below + Gap; }
            var r = s.Rows == 0 ? new Rect(0, top, width, tiles[i].DesiredSize.Height)
                                : new Rect(s.Col * (Cell + Gap), top + s.Row * (Row + Gap), Across(s.Cols), Down(s.Rows));
            slots[tiles[i]] = r;
            below = Math.Max(below, r.Bottom);
        }
        return (slots, below);
    }

    private static void SlideFrom(UIElement tile, Rect was, Rect now)
    {
        var at = tile.RenderTransform as TranslateTransform;
        double dx = was.X - now.X + (at?.X ?? 0), dy = was.Y - now.Y + (at?.Y ?? 0);
        if (Motion.Reduced) { tile.RenderTransform = null; return; }
        var move = new TranslateTransform(dx, dy);
        tile.RenderTransform = move;
        DoubleAnimation Home() => new(0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        move.BeginAnimation(TranslateTransform.XProperty, Home());
        move.BeginAnimation(TranslateTransform.YProperty, Home());
    }
}
