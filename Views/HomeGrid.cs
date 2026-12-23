using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Home's tiles where their board has them (<see cref="HomeBoard"/>). A block that stands across the page is as high as it wants;
/// a tile is as large as its cells. While Home is being changed the tiles slide to their new places.
/// </summary>
public sealed class HomeGrid : Panel
{
    public const double Cell = 63.5, Row = 64, Gap = 8;

    public static double Across(int cols) => cols * Cell + (cols - 1) * Gap;
    public static double Down(int rows) => rows * Row + (rows - 1) * Gap;

    private HomeBoard _board = new();
    public HomeBoard Board { get => _board; set { _board = value; InvalidateMeasure(); InvalidateArrange(); } }

    /// <summary>The tiles slide to their new places (all but <see cref="Held"/>).</summary>
    public bool Glide { get; set; }
    /// <summary>The tile in the hand: it is moved by whoever holds it.</summary>
    public UIElement? Held { get; set; }
    /// <summary>The tiles have their places (again).</summary>
    public event Action? Arranged;

    private readonly Dictionary<UIElement, Rect> _slots = [];
    private readonly List<(double Top, double[] Rows, double Bottom)> _bands = [];

    /// <summary>Where a tile stands (without its sliding or being carried).</summary>
    public Rect SlotOf(UIElement tile) => _slots.GetValueOrDefault(tile);

    /// <summary>Which band and which of its rows are nearest to this height: for a tile whose upper edge is there.</summary>
    public (int Band, int Row) RowAt(double y) => RowsNow()(y);

    /// <summary>The same, of the rows as they are now, whatever becomes of them.</summary>
    public Func<double, (int Band, int Row)> RowsNow()
    {
        var bands = _bands.ToList();
        return y => Nearest(bands, y);
    }

    private static (int Band, int Row) Nearest(List<(double Top, double[] Rows, double Bottom)> bands, double y)
    {
        (int, int) best = (0, 0);
        double least = double.MaxValue;
        for (int b = 0; b < bands.Count; b++)
        {
            var (_, rows, bottom) = bands[b];
            for (int r = 0; r <= rows.Length; r++)
            {
                double far = Math.Abs((r < rows.Length ? rows[r] : bottom) - y);
                if (far < least) (least, best) = (far, (b, r));
            }
        }
        return best;
    }

    /// <summary>The place of these cells on the page: where a tile that is carried would land.</summary>
    public Rect PlaceOf(int band, HomeBoard.Tile t)
    {
        if (band >= _bands.Count) return Rect.Empty;
        var (_, rows, bottom) = _bands[band];
        double At(int row) => row < rows.Length ? rows[row] : bottom + (row - rows.Length) * (Row + Gap);
        double top = At(t.Row);
        return new Rect(t.Col * (Cell + Gap), top, Across(t.Cols), At(t.Bottom - 1) + Row - top);
    }

    protected override Size MeasureOverride(Size avail)
    {
        double width = double.IsInfinity(avail.Width) ? Across(HomeBoard.Columns) : avail.Width;
        // those that stand across tell their own height; the cells of the others are known without asking them
        var tiles = _board.Bands.SelectMany(b => b.Tiles).Select(t => t.Key).ToHashSet();
        foreach (UIElement c in InternalChildren) if (!tiles.Contains(TileReorder.KeyOf(c))) c.Measure(new Size(width, double.PositiveInfinity));
        var (slots, height) = Places(width);
        foreach (var (c, slot) in slots) if (tiles.Contains(TileReorder.KeyOf(c))) c.Measure(slot.Size);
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
        var there = new Dictionary<string, UIElement>();
        foreach (UIElement c in InternalChildren) if (c.Visibility != Visibility.Collapsed) there[TileReorder.KeyOf(c)] = c;
        var slots = new Dictionary<UIElement, Rect>();
        _bands.Clear();
        double y = 0;
        // a block across the page: nothing of it is seen, no room for it
        void Stand(string key)
        {
            if (!there.TryGetValue(key, out var c) || c.DesiredSize.Height < 0.5) return;
            slots[c] = new Rect(0, y, width, c.DesiredSize.Height);
            y += c.DesiredSize.Height + Gap;
        }
        foreach (var band in _board.Bands)
        {
            if (band.Head.Length > 0) Stand(band.Head);
            double top = y;
            var shown = band.Shown();
            int rows = shown.Count == 0 ? 0 : shown.Max(t => t.Bottom);
            var at = new double[rows];
            for (int r = 0; r <= rows; r++)
            {
                foreach (var g in band.Guests) if (g.Before == r) Stand(g.Key);
                if (r == rows) break;
                at[r] = y;
                y += Row + Gap;
            }
            foreach (var t in shown)
                if (there.TryGetValue(t.Key, out var c)) slots[c] = new Rect(t.Col * (Cell + Gap), at[t.Row], Across(t.Cols), at[t.Bottom - 1] + Row - at[t.Row]);
            _bands.Add((top, at, y));
        }
        return (slots, Math.Max(0, y - Gap));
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
