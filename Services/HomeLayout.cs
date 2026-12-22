namespace DynamicIsland.Services;

/// <summary>
/// Home as a grid of eight columns, as on a phone's home screen: each tile takes the first free place it fits in, in the
/// order the user put them. A tile as wide as the page and as high as it needs to be (the quick actions, the
/// notifications, the apps) stands across it: what comes after it goes below.
/// </summary>
public static class HomeLayout
{
    public const int Columns = 8;

    /// <summary>The blocks Home always had, by their names, in the order they come in at first.</summary>
    public static readonly string[] Blocks = ["ActionsGrid", "HomeMusic", "HomeWeather", "ClaudePlanTile", "HomeMissed", "HomeApps"];

    /// <summary>A tile's place: its band (a run of tiles between two that stand across) and the cells within it.</summary>
    public readonly record struct Slot(int Band, int Col, int Row, int Cols, int Rows);

    /// <summary>
    /// Places tiles, in order; a tile with no rows stands across the page. fills: a strip that also takes the cells left
    /// free to its right once all have their places.
    /// </summary>
    public static List<Slot> Pack(IReadOnlyList<(int Cols, int Rows)> tiles, Func<int, bool>? fills = null)
    {
        var slots = new List<Slot>(tiles.Count);
        var taken = new HashSet<(int, int)>();
        int band = 0, first = 0;   // the band's first tile
        bool open = false;   // tiles stand in this band already
        foreach (var (w, h) in tiles)
        {
            if (h <= 0)
            {
                Fill();
                if (open) band++;
                slots.Add(new Slot(band++, 0, 0, Columns, 0));
                taken.Clear();
                open = false;
                first = slots.Count;
                continue;
            }
            int cols = Math.Clamp(w, 1, Columns), row = 0, col = 0;
            while (!Free(col, row, cols, h)) if (++col + cols > Columns) { col = 0; row++; }
            for (int x = col; x < col + cols; x++) for (int y = row; y < row + h; y++) taken.Add((x, y));
            slots.Add(new Slot(band, col, row, cols, h));
            open = true;
        }
        Fill();
        return slots;

        void Fill()
        {
            if (fills == null) return;
            for (int i = first; i < slots.Count; i++)
            {
                if (!fills(i)) continue;
                var s = slots[i];
                int more = 0;
                while (s.Col + s.Cols + more < Columns && Free(s.Col + s.Cols + more, s.Row, 1, s.Rows)) more++;
                for (int x = 0; x < more; x++) for (int y = s.Row; y < s.Row + s.Rows; y++) taken.Add((s.Col + s.Cols + x, y));
                slots[i] = s with { Cols = s.Cols + more };
            }
        }

        bool Free(int col, int row, int cols, int rows)
        {
            for (int x = col; x < col + cols; x++) for (int y = row; y < row + rows; y++) if (taken.Contains((x, y))) return false;
            return true;
        }
    }

    /// <summary>
    /// The order of everything on Home. kept: as it was saved, or null; before: the order from before there were widgets
    /// (its "HomeStrips" was the music with the weather, weatherFirst: the other way round). A block or a widget the
    /// order doesn't know goes where a new one goes; what isn't there any more is left out.
    /// </summary>
    public static List<string> Order(List<string>? kept, List<string>? before, bool weatherFirst, IEnumerable<string> widgets)
    {
        var order = new List<string>();
        foreach (var k in kept ?? before ?? [])
        {
            if (k == "HomeStrips") order.AddRange(weatherFirst ? ["HomeWeather", "HomeMusic"] : ["HomeMusic", "HomeWeather"]);
            else order.Add(k);
        }
        var all = widgets.ToList();
        order = order.Where(k => Blocks.Contains(k) || all.Contains(k)).Distinct().ToList();
        if (kept == null && before == null && weatherFirst) order = ["ActionsGrid", "HomeWeather", "HomeMusic", "ClaudePlanTile", "HomeMissed", "HomeApps"];
        for (int i = 0; i < Blocks.Length; i++)
            if (!order.Contains(Blocks[i]))
            {
                // after the block it follows at first
                int after = i == 0 ? -1 : order.IndexOf(Blocks[i - 1]);
                order.Insert(after + 1, Blocks[i]);
            }
        foreach (var w in all) if (!order.Contains(w)) order.Insert(NewPlace(order), w);
        return order;
    }

    /// <summary>Where a new widget goes: after the last tile among the cells (the music, the weather, another widget, a button).</summary>
    public static int NewPlace(List<string> order) => 1 + order.FindLastIndex(k => k is "HomeMusic" or "HomeWeather" || k.StartsWith("w:", StringComparison.Ordinal) || k.StartsWith("a:", StringComparison.Ordinal));
}
