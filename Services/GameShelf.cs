using System.Globalization;
using System.IO;

namespace DynamicIsland.Services;

public sealed class GameSession
{
    public DateTime Start { get; set; }
    public int Seconds { get; set; }
}

public sealed class Game
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>steam, epic, gog, ubisoft, ea, xbox, riot, battlenet… ("": none).</summary>
    public string Shop { get; set; } = "";
    public string ShopId { get; set; } = "";
    /// <summary>Where it is installed: any program started from there is this game.</summary>
    public string Folder { get; set; } = "";
    /// <summary>The program itself: pointed at by hand, or the one last seen.</summary>
    public string Exe { get; set; } = "";
    /// <summary>How its shop starts it ("": by the program).</summary>
    public string Launch { get; set; } = "";
    /// <summary>playing, finished, dropped, planned ("": not said).</summary>
    public string State { get; set; } = "";
    public bool Loved { get; set; }
    /// <summary>1…10 (0: none given).</summary>
    public int Score { get; set; }
    public string Note { get; set; } = "";
    /// <summary>Minutes from before the island began to count: Steam's, or typed in.</summary>
    public int Before { get; set; }
    public DateTime Added { get; set; } = DateTime.Now;
    public DateTime? Last { get; set; }
    public DateTime? Finished { get; set; }
    /// <summary>A picture's file ("": the program's icon).</summary>
    public string Cover { get; set; } = "";
    /// <summary>The program (or the *.ico) whose icon stands for it where there is no cover ("": not found yet).</summary>
    public string Icon { get; set; } = "";
    /// <summary>When a cover was last looked for without finding one.</summary>
    public DateTime? CoverAsked { get; set; }
    /// <summary>Not a game after all: not counted and not shown.</summary>
    public bool Ignored { get; set; }
    /// <summary>"yyyy-MM-dd" → seconds the island counted.</summary>
    public Dictionary<string, int> Days { get; set; } = [];
    /// <summary>The latest first.</summary>
    public List<GameSession> Sessions { get; set; } = [];

    /// <summary>Seconds the island counted itself.</summary>
    public int Counted() => Days.Values.Sum();
    /// <summary>All of it, in seconds.</summary>
    public long Total() => Before * 60L + Counted();
}

/// <summary>
/// Own: the games of «Развлечения»: how long each was played, day by day, and what the player says of it. Kept in
/// %APPDATA%\DynamicIsland\games.json, only on this computer.
/// </summary>
public sealed class GameShelf
{
    public static readonly string[] States = ["playing", "planned", "finished", "dropped"];
    /// <summary>For the statistics of a year: that many of one game are some four a day.</summary>
    private const int SessionsKept = 1500;

    private readonly ShelfFile<Game> _file;
    private bool _dirty;
    private double _rest;   // the part of a second not booked yet

    public List<Game> Games { get; }

    public GameShelf(string file)
    {
        _file = new ShelfFile<Game>(file, "games");
        Games = _file.Read();
        foreach (var g in Games) { g.Days ??= []; g.Sessions ??= []; g.Name ??= ""; g.Folder ??= ""; g.Exe ??= ""; g.Launch ??= ""; g.State ??= ""; g.Note ??= ""; g.Cover ??= ""; g.Icon ??= ""; g.Shop ??= ""; g.ShopId ??= ""; }
    }

    public static string DefaultFile => ShelfFile<Game>.In("games.json");

    public void Changed() => _dirty = true;

    public void Save(bool wait = false)
    {
        if (!_dirty || Settings.ReadOnly) return;
        _dirty = false;
        _file.Write(Games, wait);
    }

    public static string KeyOf(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- whose program is it

    /// <summary>The game this program belongs to, one marked "not a game" included.</summary>
    public Game? ByProgram(string exe) => exe.Length == 0 ? null
        : Games.FirstOrDefault(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))
        ?? (GameFinder.Helper(exe) ? null : Games.Where(g => GameFinder.Inside(exe, g.Folder)).MaxBy(g => g.Folder.Length));

    /// <summary>The same game from its shop or from its folder, or one put down by this name before it was installed (or that isn't any more where it was).</summary>
    public Game? Same(GameFinder.Found f) =>
        Games.FirstOrDefault(g => f.Shop.Length > 0 && f.Id.Length > 0 && g.Shop == f.Shop && g.ShopId == f.Id)
        ?? Games.FirstOrDefault(g => f.Folder.Length > 0 && g.Folder.Equals(f.Folder, StringComparison.OrdinalIgnoreCase) || f.Exe.Length > 0 && g.Exe.Equals(f.Exe, StringComparison.OrdinalIgnoreCase))
        ?? Games.FirstOrDefault(g => (g.Shop.Length == 0 || f.Shop.Length == 0 || g.Shop == f.Shop) && Plain(g.Name) == Plain(f.Name)
            && (g.Folder.Length == 0 && g.Exe.Length == 0 || Gone(g)));

    /// <summary>It isn't where it was: moved to another disk, or the shelf was taken to another computer.</summary>
    private static bool Gone(Game g) => (g.Folder.Length == 0 || !Directory.Exists(g.Folder)) && (g.Exe.Length == 0 || !File.Exists(g.Exe));

    /// <summary>A name without signs, marks and case: "Hades™ II" and "hades ii" are one.</summary>
    public static string Plain(string name) =>
        string.Join(' ', new string([.. name.ToLowerInvariant().Where(c => c is not ('™' or '®' or '©' or '\'' or '’')).Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A game that was found is put on the shelf; one that is there already learns where it is now.</summary>
    public Game Take(GameFinder.Found f, string state = "")
    {
        var g = Same(f);
        if (g == null) Games.Add(g = new Game { Name = f.Name, State = state });
        if (f.Shop.Length > 0) (g.Shop, g.ShopId) = (f.Shop, f.Id);
        if (f.Folder.Length > 0) g.Folder = f.Folder;
        if (f.Exe.Length > 0) g.Exe = f.Exe;
        if (f.Launch.Length > 0) g.Launch = f.Launch;
        _dirty = true;
        return g;
    }

    /// <summary>
    /// Steam's hours. Steam counts on every computer and only gives one number; the island counts day by day, but only here. What Steam
    /// has over the island's own count is what was played before or elsewhere, so nothing is counted twice.
    /// </summary>
    /// <returns>how many games are new on the shelf</returns>
    public int TakeSteam(IEnumerable<(SteamFiles.Played Played, string Name)> played, IReadOnlyList<GameFinder.Found> installed)
    {
        int fresh = 0;
        foreach (var (p, name) in played)
        {
            var f = installed.FirstOrDefault(i => i.Shop == "steam" && i.Id == p.AppId) ?? new GameFinder.Found(name, "steam", p.AppId, "", "steam://rungameid/" + p.AppId);
            if (Same(f) == null) fresh++;
            var g = Take(f);
            g.Before = Math.Max(g.Before, p.Minutes - g.Counted() / 60);
            if (p.Last is { } last && (g.Last == null || last > g.Last)) g.Last = last;
        }
        return fresh;
    }

    // ---------------------------------------------------------------- time

    /// <summary>So much more of it now. The calls come about once a second but never exactly: what is left of a second waits for the next.</summary>
    public void Play(Game g, DateTime now, double seconds)
    {
        _rest += Math.Max(0, seconds);
        int whole = (int)_rest;
        _rest -= whole;
        g.Last = now;
        _dirty = true;
        if (whole == 0) return;
        var key = KeyOf(now);
        g.Days[key] = g.Days.GetValueOrDefault(key) + whole;
    }

    public void AddSession(Game g, DateTime start, int seconds)
    {
        g.Sessions.Insert(0, new GameSession { Start = start, Seconds = seconds });
        if (g.Sessions.Count > SessionsKept) g.Sessions.RemoveRange(SessionsKept, g.Sessions.Count - SessionsKept);
        _dirty = true;
    }

    /// <summary>A session that wasn't one (left running overnight): it goes, and its time with it.</summary>
    public void Drop(Game g, GameSession s)
    {
        if (!g.Sessions.Remove(s)) return;
        // it may have gone over midnight: from the day it began, then from the next
        int left = s.Seconds;
        for (var day = s.Start.Date; left > 0 && day <= s.Start.Date.AddDays(3); day = day.AddDays(1))
        {
            var key = KeyOf(day);
            if (!g.Days.TryGetValue(key, out int had)) continue;
            int off = Math.Min(had, left);
            left -= off;
            if (had == off) g.Days.Remove(key); else g.Days[key] = had - off;
        }
        _dirty = true;
    }

    /// <summary>Seconds in all games on that day.</summary>
    public int On(DateTime day) { var key = KeyOf(day); return Games.Where(g => !g.Ignored).Sum(g => g.Days.GetValueOrDefault(key)); }

    /// <summary>Seconds in all games, or in one, in so many days up to this one.</summary>
    public int In(DateTime last, int days, Game? only = null)
    {
        int sum = 0;
        for (int i = 0; i < days; i++) sum += only == null ? On(last.AddDays(-i)) : only.Days.GetValueOrDefault(KeyOf(last.AddDays(-i)));
        return sum;
    }

    // ---------------------------------------------------------------- what is shown

    /// <summary>"" all, a state, "loved", or "installed"; and words of the name.</summary>
    public List<Game> Show(string filter, string words)
    {
        var parts = Plain(words).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return [.. Games.Where(g => !g.Ignored && Fits(g, filter) && parts.All(p => Plain(g.Name).Contains(p)))
            .OrderByDescending(g => g.Last ?? (g.State.Length > 0 ? g.Added : DateTime.MinValue)).ThenByDescending(g => g.Total()).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>In another order than the usual one ("": the last played first): "name", "time", "score", "added".</summary>
    public static List<Game> Sorted(List<Game> games, string by) => by switch
    {
        "name" => [.. games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)],
        "time" => [.. games.OrderByDescending(g => g.Total())],
        "score" => [.. games.OrderByDescending(g => g.Score)],
        "added" => [.. games.OrderByDescending(g => g.Added)],
        _ => games,
    };

    public static bool Fits(Game g, string filter) => filter switch { "" => true, "loved" => g.Loved, _ => g.State == filter };

    public void SetState(Game g, string state, DateTime now)
    {
        g.State = state;
        g.Finished = state == "finished" ? g.Finished ?? now : null;
        _dirty = true;
    }
}
