using System.IO;
using Microsoft.Win32;

namespace DynamicIsland.Services;

/// <summary>
/// Own: what Steam keeps on this computer: which games are installed and where, the hours played in each (as Steam counted them on
/// all of the player's computers), their names, their covers. Only read, never written; nothing is asked from the internet.
/// </summary>
public static class SteamFiles
{
    public sealed record Installed(string AppId, string Name, string Folder);
    public sealed record Played(string AppId, int Minutes, DateTime? Last);

    /// <summary>In the library, but nobody plays them: shared parts, SteamVR, Wallpaper Engine, the Linux layers.</summary>
    private static readonly HashSet<string> NotGames = ["228980", "250820", "431960", "1070560", "1391110", "1628350", "1493710", "2180100", "2805730", "1826330", "1161040", "365670"];

    public static string? Root()
    {
        var path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
            ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        if (string.IsNullOrWhiteSpace(path)) return null;
        path = path.Replace('/', '\\');
        return Directory.Exists(path) ? path : null;
    }

    /// <summary>The folders games are installed in, on whatever disks (libraryfolders.vdf).</summary>
    internal static List<string> Libraries(string text)
    {
        var all = Vdf.Parse(text).Under("libraryfolders")?.Children ?? [];
        return [.. all.Where(l => int.TryParse(l.Key, out _)).Select(l => l.Value.Value.Length > 0 ? l.Value.Value : l.Value.Text("path")).Where(p => p.Length > 0)];
    }

    /// <summary>One game of a library (appmanifest_*.acf).</summary>
    internal static Installed? Manifest(string text, string library)
    {
        var app = Vdf.Parse(text).Under("AppState");
        if (app == null || app.Text("appid") is not { Length: > 0 } id || app.Text("installdir") is not { Length: > 0 } dir || NotGames.Contains(id)) return null;
        var name = app.Text("name");
        if (name.StartsWith("Proton", StringComparison.Ordinal) || name.StartsWith("Steam Linux Runtime", StringComparison.Ordinal)) return null;
        return new Installed(id, name.Length > 0 ? name : dir, Path.Combine(library, "steamapps", "common", dir));
    }

    /// <summary>Minutes in each game and when it was last played (localconfig.vdf of the player).</summary>
    internal static List<Played> Hours(string text)
    {
        var all = new List<Played>();
        foreach (var (id, app) in Vdf.Parse(text).Under("UserLocalConfigStore", "Software", "Valve", "Steam", "apps")?.Children ?? [])
        {
            if (NotGames.Contains(id) || !int.TryParse(app.Text("Playtime"), out int minutes) || minutes <= 0) continue;
            DateTime? last = long.TryParse(app.Text("LastPlayed"), out long at) && at > 86400 ? DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime : null;
            all.Add(new Played(id, minutes, last));
        }
        return all;
    }

    public static List<Installed> Games(string root)
    {
        var folders = new List<string> { root };
        var list = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(list)) folders.AddRange(Libraries(File.ReadAllText(list)));
        var games = new Dictionary<string, Installed>();
        foreach (var library in folders.Select(f => Path.GetFullPath(f)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var file in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                try { if (Manifest(File.ReadAllText(file), library) is { } g) games[g.AppId] = g; }
                catch (IOException) { /* Steam is writing it: next time */ }
        }
        // Steam sells programs too: only its own list tells them from games
        var known = NamesOf(root, games.Keys);
        return [.. games.Values.Where(g => IsGame(known.GetValueOrDefault(g.AppId).Kind))];
    }

    /// <summary>A game, a demo of one, or something Steam says nothing of.</summary>
    internal static bool IsGame(string? kind) => kind is null or "" || kind.Equals("game", StringComparison.OrdinalIgnoreCase) || kind.Equals("demo", StringComparison.OrdinalIgnoreCase) || kind.Equals("beta", StringComparison.OrdinalIgnoreCase);

    private static readonly Dictionary<string, (string Name, string Kind)> Known = [];

    /// <summary>Names and kinds from appinfo.vdf. The file is large: each program is looked up in it once.</summary>
    private static Dictionary<string, (string Name, string Kind)> NamesOf(string root, IEnumerable<string> ids)
    {
        lock (Known)
        {
            var unknown = ids.Where(id => !Known.ContainsKey(id)).ToHashSet();
            var info = Path.Combine(root, "appcache", "appinfo.vdf");
            if (unknown.Count > 0 && File.Exists(info))
            {
                using var s = new FileStream(info, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
                var found = Vdf.AppNames(s, unknown);
                foreach (var id in unknown) Known[id] = found.GetValueOrDefault(id, ("", ""));
            }
            return new(Known);
        }
    }

    /// <summary>The file with the hours: of the player signed in now, or of the one who was here last.</summary>
    internal static string? HoursFile(string root)
    {
        var users = Path.Combine(root, "userdata");
        if (!Directory.Exists(users)) return null;
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null) is int and not 0 and var user)
        {
            var own = Path.Combine(users, ((uint)user).ToString(), "config", "localconfig.vdf");
            if (File.Exists(own)) return own;
        }
        return Directory.EnumerateDirectories(users).Select(d => Path.Combine(d, "config", "localconfig.vdf")).Where(File.Exists)
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    }

    /// <summary>Every game with hours in it: named, tools left out. Null: Steam is not here or nobody has played yet.</summary>
    public static List<(Played Played, string Name)>? PlayedGames(string root)
    {
        if (HoursFile(root) is not { } file) return null;
        var hours = Hours(ReadShared(file));
        var names = NamesOf(root, hours.Select(h => h.AppId));
        var here = Games(root).ToDictionary(g => g.AppId, g => g.Name);
        var all = new List<(Played, string)>();
        foreach (var h in hours)
        {
            var (name, kind) = names.GetValueOrDefault(h.AppId);
            if (!IsGame(kind)) continue;
            if (string.IsNullOrEmpty(name)) name = here.GetValueOrDefault(h.AppId, "");
            if (name.Length > 0) all.Add((h, name));   // one without a name says nothing to anybody
        }
        return all;
    }

    private static string ReadShared(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>The tall cover Steam shows in its library: the player's own picture first, then Steam's.</summary>
    public static string? Cover(string root, string appId)
    {
        try
        {
            var users = Path.Combine(root, "userdata");
            if (Directory.Exists(users))
                foreach (var user in Directory.EnumerateDirectories(users))
                    foreach (var end in new[] { "p.png", "p.jpg", "p.jpeg" })
                        if (Path.Combine(user, "config", "grid", appId + end) is var own && File.Exists(own)) return own;
            var cache = Path.Combine(root, "appcache", "librarycache");
            string[] names = ["library_600x900.jpg", "library_600x900_2x.jpg", "library_capsule.jpg", "library_capsule_2x.jpg"];
            foreach (var n in names) if (Path.Combine(cache, appId + "_" + n) is var old && File.Exists(old)) return old;
            var folder = Path.Combine(cache, appId);
            if (!Directory.Exists(folder)) return null;
            var there = Directory.EnumerateFiles(folder, "*.jpg", SearchOption.AllDirectories).ToList();
            return names.Select(n => there.FirstOrDefault(f => Path.GetFileName(f).Equals(n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(f => f != null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
