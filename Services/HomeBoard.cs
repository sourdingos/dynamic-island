namespace DynamicIsland.Services;

/// <summary>
/// Own: what stands where on Home. Home is a grid of eight columns. Some blocks stand across the whole of it, as high as they need
/// to be (the quick actions, the apps): they part Home into bands. Everything else is a tile of so many cells, and stands in its
/// band where the user put it: taking one elsewhere, or giving it another size, moves only those it comes upon.
/// </summary>
public sealed class HomeBoard
{
    public const int Columns = 8, MostRows = 12;

    public enum Kind { Tile, Across, Guest }

    /// <summary>A tile: its upper left cell in the band and how many it takes. Fills: it also takes what is left free to its right.</summary>
    public readonly record struct Tile(string Key, int Col, int Row, int Cols, int Rows, bool Fills = false)
    {
        public int Right => Col + Cols;
        public int Bottom => Row + Rows;
        public bool Meets(in Tile o) => Col < o.Right && o.Col < Right && Row < o.Bottom && o.Row < Bottom;
    }

    /// <summary>A block across Home that comes and goes by itself (the notices missed): it stands before this row of its band.</summary>
    public readonly record struct Guest(string Key, int Before);

    public sealed class Band
    {
        /// <summary>The block across Home this band begins with ("": the first has none).</summary>
        public string Head = "";
        public List<Tile> Tiles = [];
        public List<Guest> Guests = [];
        public int Rows => Tiles.Count == 0 ? 0 : Tiles.Max(t => t.Bottom);

        /// <summary>The tiles as they are seen: those that fill take the free cells to their right.</summary>
        public List<Tile> Shown()
        {
            var shown = Tiles.ToList();
            for (int i = 0; i < shown.Count; i++)
            {
                if (!shown[i].Fills) continue;
                var t = shown[i];
                while (t.Right < Columns && !shown.Where((_, n) => n != i).Any(o => o.Meets(t with { Cols = t.Cols + 1 }))) t = t with { Cols = t.Cols + 1 };
                shown[i] = t;
            }
            return shown;
        }

        /// <summary>The nearest row to this one before which something may stand across: no tile is cut in two there.</summary>
        public int Cut(int row)
        {
            row = Math.Clamp(row, 0, Rows);
            for (int off = 0; off <= Rows; off++)
                foreach (int r in new[] { row - off, row + off })
                    if (r >= 0 && r <= Rows && !Tiles.Any(t => t.Row < r && t.Bottom > r)) return r;
            return Rows;
        }

        internal Band Copy() => new() { Head = Head, Tiles = [.. Tiles], Guests = [.. Guests] };
    }

    /// <summary>The first has no block at its head, every other one has.</summary>
    public List<Band> Bands { get; private set; } = [new()];

    private HomeBoard Copy() => new() { Bands = Bands.ConvertAll(b => b.Copy()) };

    // ---------------------------------------------------------------- made from what is kept

    /// <summary>
    /// kept: the places the user gave, column and row (and the size, if it is the user's too). What has none takes, in the order,
    /// the first free place it fits in: so stands a Home that was never changed.
    /// </summary>
    public static HomeBoard Of(IEnumerable<string> order, Func<string, Kind> kind, Func<string, (int Cols, int Rows)> cells, IReadOnlyDictionary<string, int[]> kept, Func<string, bool> fills)
    {
        var board = new HomeBoard();
        var run = new List<string>();
        foreach (var key in order)
        {
            if (kind(key) != Kind.Across) { run.Add(key); continue; }
            Lay();
            board.Bands.Add(new Band { Head = key });
        }
        Lay();
        return board;

        void Lay()
        {
            var band = board.Bands[^1];
            var wait = new List<Tile>();
            foreach (var key in run.Where(k => kind(k) == Kind.Tile))
            {
                var (cols, rows) = cells(key);
                var at = kept.GetValueOrDefault(key);
                bool sized = at is { Length: >= 4 };
                if (sized) (cols, rows) = (at![2], at[3]);
                var t = new Tile(key, 0, 0, Math.Clamp(cols, 1, Columns), Math.Clamp(rows, 1, MostRows), !sized && fills(key));
                if (at is { Length: >= 2 }) t = t with { Col = Math.Clamp(at[0], 0, Columns - t.Cols), Row = Math.Clamp(at[1], 0, 200) };
                if (at is { Length: >= 2 } && !band.Tiles.Any(o => o.Meets(t))) band.Tiles.Add(t); else wait.Add(t);
            }
            foreach (var t in wait) band.Tiles.Add(FirstFree(band.Tiles, t));
            // a guest stands before the tile that comes after it
            for (int i = 0; i < run.Count; i++)
                if (kind(run[i]) == Kind.Guest)
                {
                    var next = run.Skip(i + 1).FirstOrDefault(k => kind(k) == Kind.Tile);
                    band.Guests.Add(new(run[i], next == null ? band.Rows : band.Cut(band.Tiles.Find(t => t.Key == next).Row)));
                }
            run.Clear();
        }
    }

    private static Tile FirstFree(List<Tile> taken, Tile t)
    {
        for (int row = 0; ; row++)
            for (int col = 0; col + t.Cols <= Columns; col++)
                if (t with { Col = col, Row = row } is var at && !taken.Any(o => o.Meets(at))) return at;
    }

    // ---------------------------------------------------------------- what is kept

    /// <summary>The keys as Home is read: from above, from the left.</summary>
    public List<string> Order()
    {
        var order = new List<string>();
        foreach (var b in Bands)
        {
            if (b.Head.Length > 0) order.Add(b.Head);
            var guests = b.Guests.OrderBy(g => g.Before).ToList();
            foreach (var t in b.Tiles.OrderBy(t => t.Row).ThenBy(t => t.Col))
            {
                while (guests.Count > 0 && guests[0].Before <= t.Row) { order.Add(guests[0].Key); guests.RemoveAt(0); }
                order.Add(t.Key);
            }
            order.AddRange(guests.Select(g => g.Key));
        }
        return order;
    }

    /// <summary>Every tile's place, and its size where the user chose it.</summary>
    public Dictionary<string, int[]> Places() => Bands.SelectMany(b => b.Tiles).ToDictionary(t => t.Key, t => t.Fills ? new[] { t.Col, t.Row } : [t.Col, t.Row, t.Cols, t.Rows]);

    public (int Band, Tile Tile)? Find(string key)
    {
        for (int i = 0; i < Bands.Count; i++)
            foreach (var t in Bands[i].Tiles) if (t.Key == key) return (i, t);
        return null;
    }

    // ---------------------------------------------------------------- changed

    /// <summary>The tile taken to this cell; no lower than right under the last one.</summary>
    public HomeBoard Move(string key, int band, int col, int row)
    {
        var b = Copy();
        if (b.Find(key) is not { } was) return b;
        var from = b.Bands[was.Band];
        from.Tiles.Remove(was.Tile);
        var to = b.Bands[Math.Clamp(band, 0, b.Bands.Count - 1)];
        Put(to, was.Tile with { Col = Math.Clamp(col, 0, Columns - was.Tile.Cols), Row = Math.Clamp(row, 0, to.Rows) }, to == from ? was.Tile : null);
        return b;
    }

    /// <summary>Another size: its upper left corner stays, unless there is no room to the right.</summary>
    public HomeBoard Resize(string key, int cols, int rows)
    {
        var b = Copy();
        if (b.Find(key) is not { } was) return b;
        cols = Math.Clamp(cols, 1, Columns); rows = Math.Clamp(rows, 1, MostRows);
        var band = b.Bands[was.Band];
        band.Tiles.Remove(was.Tile);
        Put(band, was.Tile with { Col = Math.Min(was.Tile.Col, Columns - cols), Cols = cols, Rows = rows, Fills = false }, null);
        return b;
    }

    /// <summary>The tile takes its place, and those under it give way: into the room it left if they fit there, else to the nearest free one.</summary>
    private static void Put(Band band, Tile t, Tile? left)
    {
        var met = band.Tiles.Where(o => o.Meets(t)).OrderBy(o => o.Row).ThenBy(o => o.Col).ToList();
        band.Tiles.RemoveAll(met.Contains);
        band.Tiles.Add(t);
        foreach (var o in met) band.Tiles.Add(Nearest(band.Tiles, o, left));
    }

    private static Tile Nearest(List<Tile> taken, Tile t, Tile? left)
    {
        var best = FirstFree(taken, t);
        double least = double.MaxValue;
        int last = taken.Max(o => o.Bottom);
        for (int row = 0; row <= last; row++)
            for (int col = 0; col + t.Cols <= Columns; col++)
            {
                var at = t with { Col = col, Row = row };
                if (taken.Any(o => o.Meets(at))) continue;
                bool there = left is { } l && col >= l.Col && at.Right <= l.Right && row >= l.Row && at.Bottom <= l.Bottom;
                double far = Math.Abs(row - t.Row) * 3 + Math.Abs(col - t.Col) + (row < t.Row ? 0.5 : 0) - (there ? 1000 : 0);
                if (far < least) (least, best) = (far, at);
            }
        return best;
    }

    /// <summary>A block across Home taken to stand before this row of this band.</summary>
    public HomeBoard MoveAcross(string key, int band, int row)
    {
        var b = Copy();
        foreach (var guests in b.Bands.Select(x => x.Guests))
            if (guests.FindIndex(g => g.Key == key) is >= 0 and var at)
            {
                guests.RemoveAt(at);
                var host = b.Bands[Math.Clamp(band, 0, b.Bands.Count - 1)];
                host.Guests.Add(new(key, host.Cut(row)));
                return b;
            }
        int i = b.Bands.FindIndex(x => x.Head == key);
        if (i <= 0) return b;
        // the band it was at the head of goes on where the one above it ends
        var (gone, above) = (b.Bands[i], b.Bands[i - 1]);
        int shift = above.Rows;
        above.Tiles.AddRange(gone.Tiles.Select(t => t with { Row = t.Row + shift }));
        above.Guests.AddRange(gone.Guests.Select(g => g with { Before = g.Before + shift }));
        b.Bands.RemoveAt(i);
        if (band >= i) { if (band == i) row += shift; band--; }
        b.Part(key, band, row);
        return b;
    }

    /// <summary>This block stands across the band before this row: what was below it is a band of its own now.</summary>
    private void Part(string key, int band, int row)
    {
        var to = Bands[Math.Clamp(band, 0, Bands.Count - 1)];
        int cut = to.Cut(row);
        Bands.Insert(Bands.IndexOf(to) + 1, new Band
        {
            Head = key,
            Tiles = to.Tiles.Where(t => t.Row >= cut).Select(t => t with { Row = t.Row - cut }).ToList(),
            Guests = to.Guests.Where(g => g.Before > cut).Select(g => g with { Before = g.Before - cut }).ToList(),
        });
        to.Tiles.RemoveAll(t => t.Row >= cut);
        to.Guests.RemoveAll(g => g.Before > cut);
    }

    /// <summary>In place of a block across Home its parts, each a tile of its own, in rows of their own.</summary>
    public HomeBoard Split(string across, IEnumerable<(string Key, int Cols, int Rows)> parts)
    {
        var b = Copy();
        int i = b.Bands.FindIndex(x => x.Head == across);
        if (i <= 0) return b;
        var laid = new List<Tile>();
        foreach (var (key, cols, rows) in parts) laid.Add(FirstFree(laid, new Tile(key, 0, 0, cols, rows)));
        int from = b.Bands[i - 1].Rows, more = laid.Count == 0 ? 0 : laid.Max(t => t.Bottom);
        var (gone, above) = (b.Bands[i], b.Bands[i - 1]);
        above.Tiles.AddRange(laid.Select(t => t with { Row = t.Row + from }));
        above.Tiles.AddRange(gone.Tiles.Select(t => t with { Row = t.Row + from + more }));
        above.Guests.AddRange(gone.Guests.Select(g => g with { Before = g.Before + from + more }));
        b.Bands.RemoveAt(i);
        return b;
    }

    /// <summary>In a tile's place its parts: in the room it had as far as they fit there, else beside it.</summary>
    public HomeBoard Replace(string key, IEnumerable<(string Key, int Cols, int Rows)> parts)
    {
        var b = Copy();
        if (b.Find(key) is not { } was) return b;
        var tiles = b.Bands[was.Band].Tiles;
        tiles.Remove(was.Tile);
        foreach (var (k, cols, rows) in parts) tiles.Add(tiles.Count == 0 ? was.Tile with { Key = k, Cols = cols, Rows = rows } : Nearest(tiles, new Tile(k, was.Tile.Col, was.Tile.Row, cols, rows), was.Tile));
        return b;
    }

    /// <summary>The other way round: these tiles go, and a block across Home stands where the first of them was.</summary>
    public HomeBoard Gather(Func<string, bool> parts, string across)
    {
        var b = Copy();
        int band = b.Bands.FindIndex(x => x.Tiles.Any(t => parts(t.Key)));
        if (band < 0 || b.Bands.Any(x => x.Head == across)) return b;
        int row = b.Bands[band].Tiles.Where(t => parts(t.Key)).Min(t => t.Row);
        foreach (var x in b.Bands) x.Tiles.RemoveAll(t => parts(t.Key));
        b.Part(across, band, row);
        return b;
    }

    /// <summary>Rows with nothing in them close up. (A hole beside a tile stays: it may be meant.)</summary>
    public HomeBoard Tidy()
    {
        var b = Copy();
        foreach (var band in b.Bands)
            for (int row = band.Rows - 1; row >= 0; row--)
            {
                if (band.Tiles.Any(t => t.Row <= row && t.Bottom > row)) continue;
                band.Tiles = band.Tiles.ConvertAll(t => t.Row > row ? t with { Row = t.Row - 1 } : t);
                band.Guests = band.Guests.ConvertAll(g => g.Before > row ? g with { Before = g.Before - 1 } : g);
            }
        foreach (var band in b.Bands) band.Guests = band.Guests.ConvertAll(g => g with { Before = band.Cut(g.Before) });
        return b;
    }

    /// <summary>Every tile as high up and as far left as it goes, in the order Home is read: no holes but those nothing fits in.</summary>
    public HomeBoard Close()
    {
        var b = Copy();
        foreach (var band in b.Bands)
        {
            var laid = new List<Tile>();
            foreach (var t in band.Tiles.OrderBy(t => t.Row).ThenBy(t => t.Col)) laid.Add(FirstFree(laid, t));
            band.Tiles = laid;
            band.Guests = band.Guests.ConvertAll(g => g with { Before = band.Cut(band.Rows) });
        }
        return b;
    }
}
