using System.Globalization;

namespace DynamicIsland.Services;

/// <summary>What one place says of a title's newest chapter.</summary>
public sealed class MangaNews
{
    /// <summary>"MangaDex", "MangaUpdates", or the address of the reader's own page.</summary>
    public string Source { get; set; } = "";
    public double Chapter { get; set; }
    /// <summary>"ru", "en" ("": it doesn't say).</summary>
    public string Language { get; set; } = "";
    public DateTime? At { get; set; }
    /// <summary>Who translated it: MangaDex asks to name them.</summary>
    public string By { get; set; } = "";
    public string Link { get; set; } = "";
}

/// <summary>A title the way a catalogue tells of it.</summary>
public sealed record MangaFound
{
    public string Name { get; init; } = "";
    public string Russian { get; init; } = "";
    public List<string> Names { get; init; } = [];
    /// <summary>manga, manhwa, manhua, novel ("": something else).</summary>
    public string Kind { get; init; } = "";
    /// <summary>ongoing, finished, paused, cancelled, announced ("": not said).</summary>
    public string Stage { get; init; } = "";
    public int Year { get; init; }
    /// <summary>In all, once it is finished (0: not known).</summary>
    public int Chapters { get; init; }
    /// <summary>In the original, translated or not (0: not known).</summary>
    public int Original { get; init; }
    /// <summary>Addresses of its cover, the likeliest to be read first.</summary>
    public List<string> Covers { get; init; } = [];
    public string Cover => Covers.Count > 0 ? Covers[0] : "";
    /// <summary>shiki, mal, al, dex, mu, baka → what it is called there.</summary>
    public Dictionary<string, string> Ids { get; init; } = [];
    public string Shown => Russian.Length > 0 ? Russian : Name;
}

public sealed class Manga
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>What else it is called: for the search and for finding it in catalogues.</summary>
    public List<string> Names { get; set; } = [];
    public string Kind { get; set; } = "";
    public string Stage { get; set; } = "";
    public int Year { get; set; }
    /// <summary>reading, planned, finished, dropped ("": not said).</summary>
    public string State { get; set; } = "";
    /// <summary>A star: at hand, checked with those being read.</summary>
    public bool Starred { get; set; }
    /// <summary>A heart: one of the best.</summary>
    public bool Loved { get; set; }
    public int Score { get; set; }
    public string Note { get; set; } = "";
    /// <summary>The last chapter read ("12.5" there is too).</summary>
    public double Read { get; set; }
    public int Chapters { get; set; }
    /// <summary>The page it is read on.</summary>
    public string Link { get; set; } = "";
    public Dictionary<string, string> Ids { get; set; } = [];
    public string Cover { get; set; } = "";
    /// <summary>Where the cover can be had, till it is (then empty).</summary>
    public List<string> CoverFrom { get; set; } = [];
    public DateTime Added { get; set; } = DateTime.Now;
    /// <summary>When a chapter was last marked read.</summary>
    public DateTime? Last { get; set; }
    public DateTime? Finished { get; set; }
    public List<MangaNews> News { get; set; } = [];
    public DateTime? Checked { get; set; }
    /// <summary>When it was last looked for by its name where it hadn't been found.</summary>
    public DateTime? Looked { get; set; }
    /// <summary>How many chapters the original has, as far as MangaUpdates knows (0: it doesn't say).</summary>
    public int Original { get; set; }
    /// <summary>Sources the reader doesn't believe for this title: they mean another one, or count in their own way.</summary>
    public List<string> Doubted { get; set; } = [];

    /// <summary>The newest chapter anybody has told of (0: nobody has): each source knows of some titles later than the others, so the largest number is the right one.</summary>
    public double Newest => News.Where(Counts).Select(n => n.Chapter).DefaultIfEmpty(0).Max();

    public bool Counts(MangaNews n) => !Doubted.Contains(n.Source);

    /// <summary>Far above what all the others say. It is taken all the same (one is often long behind), but the reader is told: it may be another title of the same name.</summary>
    public bool FarAhead(MangaNews n)
    {
        double others = News.Where(o => o.Source != n.Source && Counts(o)).Select(o => o.Chapter).DefaultIfEmpty(0).Max();
        return Counts(n) && others > 0 && n.Chapter > others * 1.5 && n.Chapter - others > 15;
    }

    /// <summary>How many there are to read: the newest one out, or all of them, where a catalogue knows of more.</summary>
    public int Out => Math.Max(Chapters, (int)Math.Floor(Newest));

    /// <summary>Whole chapters out and not read yet. A title given up on, or one without a word of how far it is read, has none to tell of.</summary>
    public int Fresh => State == "dropped" || Read <= 0 ? 0 : Math.Max(0, (int)(Math.Floor(Newest) - Math.Floor(Read)));
}

/// <summary>
/// Own: the manga, manhwa and books of «Развлечения»: how far each is read and what the reader says of it. Kept in
/// %APPDATA%\DynamicIsland\manga.json, only on this computer.
/// </summary>
public sealed class MangaShelf
{
    public static readonly string[] States = ["reading", "planned", "finished", "dropped"];

    private readonly ShelfFile<Manga> _file;
    private bool _dirty;

    public List<Manga> Titles { get; }

    public MangaShelf(string file)
    {
        _file = new ShelfFile<Manga>(file, "manga");
        Titles = _file.Read();
        foreach (var m in Titles) { m.CoverFrom ??= []; m.Names ??= []; m.Ids ??= []; m.News ??= []; m.Name ??= ""; m.Note ??= ""; m.Link ??= ""; m.Cover ??= ""; m.State ??= ""; m.Kind ??= ""; m.Stage ??= ""; m.Doubted ??= []; }
    }

    public static string DefaultFile => ShelfFile<Manga>.In("manga.json");

    public void Changed() => _dirty = true;

    public void Save(bool wait = false)
    {
        if (!_dirty || Settings.ReadOnly) return;
        _dirty = false;
        _file.Write(Titles, wait);
    }

    /// <summary>The one on the shelf that this is: by its number in any catalogue, else by its name.</summary>
    public Manga? Same(MangaFound f) =>
        Titles.FirstOrDefault(m => MangaMatch.SameIds(m.Ids, f.Ids) == true)
        ?? Titles.FirstOrDefault(m => MangaMatch.SameIds(m.Ids, f.Ids) != false && MangaMatch.OneKind(m.Kind, f.Kind) && MangaMatch.Years(m.Year, f.Year) <= 3 && m.Names.Prepend(m.Name).Any(n => MangaMatch.HasName(f, n)));

    /// <summary>Put on the shelf, or, if it stands there, what was not known of it is added.</summary>
    public Manga Take(MangaFound f, string state)
    {
        var m = Same(f);
        if (m == null) Titles.Add(m = new Manga { Name = f.Shown, State = state });
        Learn(m, f);
        return m;
    }

    public void Learn(Manga m, MangaFound f)
    {
        foreach (var (k, v) in f.Ids) if (!m.Ids.TryGetValue(k, out var had) || had is "" or "-") m.Ids[k] = v;
        foreach (var n in f.Names.Prepend(f.Name).Prepend(f.Russian)) if (n.Length > 0 && n != m.Name && !m.Names.Contains(n) && m.Names.Count < 24) m.Names.Add(n);
        if (m.Kind.Length == 0) m.Kind = f.Kind;
        if (f.Stage.Length > 0) m.Stage = f.Stage;
        if (m.Year == 0) m.Year = f.Year;
        if (f.Chapters > 0) m.Chapters = f.Chapters;
        if (f.Original > 0) m.Original = f.Original;
        if (m.Cover.Length == 0 && m.CoverFrom.Count == 0) m.CoverFrom = [.. f.Covers.Take(4)];
        _dirty = true;
    }

    /// <summary>Read up to this chapter. The last one of a finished title finishes it for the reader too.</summary>
    public void SetRead(Manga m, double chapter, DateTime now)
    {
        chapter = Math.Clamp(Math.Round(chapter, 1), 0, 99999);
        if (chapter > m.Read && m.State is "" or "planned" && chapter > 0) m.State = "reading";
        if (chapter > m.Read) m.Last = now;
        m.Read = chapter;
        if (m.Chapters > 0 && m.Stage == "finished" && chapter >= m.Out && m.State == "reading") SetState(m, "finished", now);
        _dirty = true;
    }

    public void SetState(Manga m, string state, DateTime now)
    {
        m.State = state;
        m.Finished = state == "finished" ? m.Finished ?? now : null;
        if (state == "finished" && m.Chapters > 0 && m.Read < m.Out) m.Read = m.Out;
        _dirty = true;
    }

    /// <summary>"" all, a state, "starred", "loved" or "fresh" (new chapters out); and words of any of its names.</summary>
    public List<Manga> Show(string filter, string words)
    {
        var parts = MangaMatch.Plain(words).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return [.. Titles.Where(m => Fits(m, filter) && (parts.Length == 0 || m.Names.Prepend(m.Name).Select(MangaMatch.Plain).Any(n => parts.All(n.Contains))))
            .OrderByDescending(m => m.Fresh > 0).ThenByDescending(m => m.Last ?? m.Added).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>In another order than the usual one ("": the last read first, those with new chapters before them): "name", "score", "fresh", "added".</summary>
    public static List<Manga> Sorted(List<Manga> titles, string by) => by switch
    {
        "name" => [.. titles.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)],
        "score" => [.. titles.OrderByDescending(m => m.Score)],
        "fresh" => [.. titles.OrderByDescending(m => m.Fresh)],
        "added" => [.. titles.OrderByDescending(m => m.Added)],
        _ => titles,
    };

    public static bool Fits(Manga m, string filter) => filter switch { "" => true, "starred" => m.Starred, "loved" => m.Loved, "fresh" => m.Fresh > 0, _ => m.State == filter };

    /// <summary>Worth asking about: read now, or starred; not one that is over and read to its end.</summary>
    public List<Manga> ToCheck() => [.. Titles.Where(m => (m.State == "reading" || m.Starred && m.State != "dropped") && !(m.Stage == "finished" && m.Chapters > 0 && m.Read >= m.Out)).OrderBy(m => m.Checked ?? DateTime.MinValue)];

    /// <summary>"45", "12.5".</summary>
    public static string Number(double chapter) => chapter.ToString("0.#", CultureInfo.InvariantCulture);
}

/// <summary>Own: is it one title? By its numbers in the catalogues, else by its names. Pure.</summary>
public static class MangaMatch
{
    /// <summary>A name without signs and case ("Solo Leveling: Ragnarok" → "solo leveling ragnarok"), Russian ё as е.</summary>
    public static string Plain(string name) =>
        string.Join(' ', new string([.. name.ToLowerInvariant().Replace('ё', 'е').Where(c => c is not ('\'' or '’' or '`')).Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>True: a number they share; false: the same catalogue calls them different things; null: nothing to go by.</summary>
    public static bool? SameIds(Dictionary<string, string> a, Dictionary<string, string> b)
    {
        bool differ = false;
        foreach (var (k, v) in a)
            if (v is not ("" or "-") && b.TryGetValue(k, out var other) && other is not ("" or "-"))
                if (v == other) return true; else differ = true;
        return differ ? false : null;
    }

    /// <summary>How many years lie between them (0: it isn't known of one of them). Catalogues differ by a year or two; more than that is a namesake.</summary>
    public static int Years(int a, int b) => a == 0 || b == 0 ? 0 : Math.Abs(a - b);

    /// <summary>A book and the manga after it have one name and are two titles.</summary>
    public static bool OneKind(string a, string b) => a.Length == 0 || b.Length == 0 || (a == "novel") == (b == "novel");

    public static bool HasName(MangaFound f, string name)
    {
        var plain = Plain(name);
        return plain.Length > 0 && f.Names.Prepend(f.Name).Prepend(f.Russian).Any(n => n.Length > 0 && Plain(n) == plain);
    }

    /// <summary>
    /// What several catalogues have found, put together: one title once, with all its names and numbers. Those that more
    /// catalogues put higher stand higher; a name just as it was typed stands first.
    /// </summary>
    public static List<MangaFound> Together(IEnumerable<List<MangaFound>> lists, string words)
    {
        var all = new List<(MangaFound F, double Weight)>();
        foreach (var list in lists)
            for (int i = 0; i < list.Count; i++)
            {
                var f = list[i];
                double weight = 1.0 / (i + 4);
                int at = all.FindIndex(a => SameIds(a.F.Ids, f.Ids) == true);
                if (at < 0) at = all.FindIndex(a => SameIds(a.F.Ids, f.Ids) != false && OneKind(a.F.Kind, f.Kind) && Years(a.F.Year, f.Year) <= 3 && f.Names.Prepend(f.Name).Any(n => HasName(a.F, n)));
                if (at < 0) all.Add((f, weight));
                else all[at] = (Join(all[at].F, f), all[at].Weight + weight);
            }
        var typed = Plain(words);
        return [.. all.OrderByDescending(a => a.Weight + (HasName(a.F, words) ? 1 : typed.Length > 0 && a.F.Names.Prepend(a.F.Name).Prepend(a.F.Russian).Any(n => Plain(n).StartsWith(typed, StringComparison.Ordinal)) ? 0.25 : 0)).Select(a => a.F)];
    }

    private static MangaFound Join(MangaFound a, MangaFound b)
    {
        var ids = new Dictionary<string, string>(a.Ids);
        foreach (var (k, v) in b.Ids) ids.TryAdd(k, v);
        return a with
        {
            Russian = a.Russian.Length > 0 ? a.Russian : b.Russian,
            Names = [.. a.Names.Concat(b.Names).Append(b.Name).Where(n => n.Length > 0 && n != a.Name).Distinct()],
            Kind = a.Kind.Length > 0 ? a.Kind : b.Kind,
            Stage = a.Stage.Length > 0 ? a.Stage : b.Stage,
            Year = a.Year > 0 ? a.Year : b.Year,
            Chapters = Math.Max(a.Chapters, b.Chapters),
            // not every Windows reads .webp: another catalogue's picture first
            Covers = [.. a.Covers.Concat(b.Covers).Distinct().OrderBy(u => u.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))],
            Ids = ids,
        };
    }
}
