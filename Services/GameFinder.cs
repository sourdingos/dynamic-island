using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the games on this computer, whatever shop they are from. Each shop leaves a trace of what it has installed (files of its own,
/// the registry); what came from no shop at all is known if Windows itself has taken it for a game (its Game Bar keeps a list), or is
/// pointed at by hand. Everything is read on this computer: no account and no internet.
/// </summary>
public static class GameFinder
{
    /// <param name="Id">What the shop calls it.</param>
    /// <param name="Folder">Any program started from in here is this game.</param>
    /// <param name="Launch">How to start it: a shop's link, or a program and its words. "": not known.</param>
    public sealed record Found(string Name, string Shop, string Id, string Folder, string Launch = "", string Exe = "");

    /// <summary>All that is installed. Takes a moment (files and the registry): not on the island's own thread.</summary>
    public static List<Found> Installed()
    {
        var all = new List<Found>();
        void Ask(string shop, Func<IEnumerable<Found>> games)
        {
            try { all.AddRange(games()); }
            catch (Exception ex) { Log.Write($"games: {shop}: {ex.GetType().Name}: {ex.Message}"); }
        }
        Ask("steam", () => SteamFiles.Root() is { } root ? SteamFiles.Games(root).Select(g => new Found(g.Name, "steam", g.AppId, g.Folder, "steam://rungameid/" + g.AppId)) : []);
        Ask("epic", Epic);
        Ask("gog", Gog);
        Ask("ubisoft", Ubisoft);
        Ask("ea", Ea);
        Ask("xbox", Xbox);
        Ask("others", FromUninstall);
        // one game may be known to its shop and to the list of installed programs: the first to tell of a folder has it
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return [.. all.Where(g => g.Folder.Length > 3 && folders.Add(Clean(g.Folder))).Select(g => g with { Folder = Clean(g.Folder) }).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    internal static string Clean(string folder)
    {
        folder = folder.Trim().Trim('"').Replace('/', '\\');
        while (folder.Contains(@"\\") && !folder.StartsWith(@"\\", StringComparison.Ordinal)) folder = folder.Replace(@"\\", @"\");
        return folder.TrimEnd('\\');
    }

    /// <summary>Whose program is it? By the folder it lies in, else by Windows' own list of games. Null: not a game.</summary>
    public static Found? Of(string exe, IReadOnlyList<Found> installed)
    {
        if (exe.Length == 0 || Helper(exe)) return null;
        var home = installed.Where(g => Inside(exe, g.Folder)).MaxBy(g => g.Folder.Length);
        if (home != null) return home with { Exe = exe };
        if (Minecraft(exe)) return new Found("Minecraft", "", "minecraft", "", "", exe);
        if (NotAGame(exe) || !WindowsSaysGame(exe)) return null;
        return new Found(NameOf(exe), "", "", "", exe, exe);
    }

    public static bool Inside(string file, string folder) =>
        folder.Length > 3 && file.Length > folder.Length + 1 && file[folder.Length] == '\\' && file.StartsWith(folder, StringComparison.OrdinalIgnoreCase);

    // ================================================================ shop by shop

    private static IEnumerable<Found> Epic()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(folder)) yield break;
        foreach (var file in Directory.EnumerateFiles(folder, "*.item"))
            if (EpicGame(File.ReadAllText(file)) is { } g) yield return g;
    }

    /// <summary>One game of the Epic launcher (*.item); null for its add-ons, engines and what is not whole yet.</summary>
    internal static Found? EpicGame(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            string app = S("AppName"), main = S("MainGameAppName"), name = S("DisplayName"), home = S("InstallLocation");
            if (app.Length == 0 || name.Length == 0 || home.Length == 0 || main.Length > 0 && main != app) return null;
            if (r.TryGetProperty("bIsIncompleteInstall", out var half) && half.ValueKind == JsonValueKind.True) return null;
            if (r.TryGetProperty("AppCategories", out var kinds) && kinds.ValueKind == JsonValueKind.Array && kinds.GetArrayLength() > 0
                && !kinds.EnumerateArray().Any(k => k.ValueKind == JsonValueKind.String && k.GetString() == "games")) return null;
            string own = S("LaunchExecutable"), exe = own.Length > 0 ? Clean(home + '\\' + own) : "";
            string space = S("CatalogNamespace"), item = S("CatalogItemId"), id = space.Length > 0 && item.Length > 0 ? $"{space}%3A{item}%3A{app}" : app;
            return new Found(name, "epic", app, home, $"com.epicgames.launcher://apps/{id}?action=launch&silent=true", exe);
        }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<Found> Gog()
    {
        foreach (var (id, k) in Keys(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\GOG.com\Games"))
            if (S(k, "gameName") is { Length: > 0 } name && S(k, "path") is { Length: > 0 } home && S(k, "dependsOn").Length == 0)
                yield return new Found(name, "gog", id, home, S(k, "exe"), S(k, "exe"));
    }

    private static IEnumerable<Found> Ubisoft()
    {
        foreach (var (id, k) in Keys(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"))
        {
            var home = Clean(S(k, "InstallDir"));
            if (home.Length == 0) continue;
            var name = Registry.GetValue($@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install {id}", "DisplayName", null) as string;
            yield return new Found(string.IsNullOrWhiteSpace(name) ? Path.GetFileName(home) : name, "ubisoft", id, home, $"uplay://launch/{id}/0");
        }
    }

    private static IEnumerable<Found> Ea()
    {
        foreach (var path in new[] { @"SOFTWARE\WOW6432Node\EA Games", @"SOFTWARE\EA Games", @"SOFTWARE\WOW6432Node\Origin Games" })
            foreach (var (id, k) in Keys(Registry.LocalMachine, path))
                if (S(k, "Install Dir") is { Length: > 0 } home) yield return new Found(S(k, "DisplayName") is { Length: > 0 } n ? n : id, "ea", id, home);
    }

    private static IEnumerable<Found> Xbox()
    {
        foreach (var disk in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var games = Path.Combine(disk.RootDirectory.FullName, "XboxGames");
            if (!Directory.Exists(games)) continue;
            foreach (var home in Directory.EnumerateDirectories(games))
            {
                var config = Path.Combine(home, "Content", "MicrosoftGame.Config");
                if (File.Exists(config) && XboxGame(File.ReadAllText(config), home) is { } g) yield return g;
            }
        }
    }

    /// <summary>A game of the Xbox app (MicrosoftGame.Config): its name, and the address Windows starts it by.</summary>
    internal static Found? XboxGame(string xml, string home)
    {
        try
        {
            var game = XDocument.Parse(xml).Root;
            var identity = game?.Elements().FirstOrDefault(e => e.Name.LocalName == "Identity");
            if (game == null || identity == null) return null;
            string id = (string?)identity.Attribute("Name") ?? "", publisher = (string?)identity.Attribute("Publisher") ?? "";
            var name = (string?)game.Elements().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals")?.Attribute("DefaultDisplayName") ?? "";
            if (name.Length == 0 || name.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileName(home);
            var program = game.Descendants().FirstOrDefault(e => e.Name.LocalName == "Executable" && e.Attribute("Id") != null);
            var launch = id.Length > 0 && publisher.Length > 0 && program != null ? $@"shell:AppsFolder\{id}_{PublisherId(publisher)}!{(string?)program.Attribute("Id")}" : "";
            return new Found(name, "xbox", id, home, launch);
        }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>The thirteen letters Windows makes of a publisher's name ("8wekyb3d8bbwe" is Microsoft).</summary>
    internal static string PublisherId(string publisher)
    {
        const string letters = "0123456789abcdefghjkmnpqrstvwxyz";
        var hash = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
        // the first 64 bits and one zero after them, five at a time
        var id = new StringBuilder(13);
        for (int i = 0; i < 13; i++)
        {
            int five = 0;
            for (int bit = i * 5; bit < i * 5 + 5; bit++) five = five << 1 | (bit < 64 ? hash[bit / 8] >> (7 - bit % 8) & 1 : 0);
            id.Append(letters[five]);
        }
        return id.ToString();
    }

    /// <summary>Riot, Blizzard and others that only stand among the installed programs: known by who made them.</summary>
    private static IEnumerable<Found> FromUninstall()
    {
        const string path = @"Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, at) in new[] { (Registry.CurrentUser, @"SOFTWARE\"), (Registry.LocalMachine, @"SOFTWARE\"), (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\") })
            foreach (var (key, k) in Keys(hive, at + path))
                if (InstalledProgram(key, S(k, "DisplayName"), S(k, "Publisher"), S(k, "InstallLocation"), S(k, "UninstallString")) is { } g) yield return g;
    }

    private static readonly (string Maker, string Shop)[] Makers =
    [
        ("Riot Games", "riot"), ("Blizzard Entertainment", "battlenet"), ("Activision", "battlenet"), ("Rockstar Games", "rockstar"), ("Wargaming", "wargaming"), ("Lesta", "wargaming"),
        ("COGNOSPHERE", "hoyoplay"), ("miHoYo", "hoyoplay"), ("Gaijin", ""), ("KRAFTON", ""), ("Kuro Games", ""), ("Digital Extremes", ""), ("Grinding Gear Games", ""), ("Battlestate Games", ""),
        ("Cloud Imperium", ""), ("Square Enix", ""), ("Nexon", ""), ("NCSOFT", ""), ("Smilegate", ""), ("Mojang", ""),
    ];

    private static readonly Regex RiotProduct = new(@"--uninstall-product=([\w-]+)\s+--uninstall-patchline=([\w-]+)", RegexOptions.Compiled);
    private static readonly Regex NotTheGame = new(@"launcher|client$|battle\.net$|social club|vanguard|redistribut|runtime|library|overlay|updater|anti-?cheat|benchmark|play$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal static Found? InstalledProgram(string key, string name, string maker, string home, string uninstall)
    {
        if (name.Length == 0 || home.Length == 0 || NotTheGame.IsMatch(name.Trim())) return null;
        var by = Makers.FirstOrDefault(m => maker.Contains(m.Maker, StringComparison.OrdinalIgnoreCase));
        if (by.Maker == null) return null;
        string launch = "", id = key;
        if (by.Shop == "riot" && RiotProduct.Match(uninstall) is { Success: true } m && uninstall.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) is > 0 and var end)
        {
            // Riot's client takes the game off by these words, and starts it by nearly the same
            id = m.Groups[1].Value;
            launch = $"\"{uninstall[..(end + 4)].Trim('"', ' ')}\" --launch-product={m.Groups[1].Value} --launch-patchline={m.Groups[2].Value}";
        }
        return new Found(name.Trim(), by.Shop, id, home, launch);
    }

    // ================================================================ its icon

    /// <summary>Whose icon stands for a game that has no cover: its program's, or what its shop keeps. "": there is none. Looks through folders: not on the island's own thread.</summary>
    public static string IconFile(Game g)
    {
        try
        {
            if (g.Shop == "riot" && g.ShopId.Length > 0)
            {
                var kept = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games", "Metadata");
                if (Directory.Exists(kept) && Directory.EnumerateDirectories(kept, g.ShopId + ".*").SelectMany(d => Directory.EnumerateFiles(d, "*.ico")).FirstOrDefault() is { } ico) return ico;
            }
            if (g.Exe.Length > 0 && File.Exists(g.Exe)) return g.Exe;
            return MainProgram(g.Folder, g.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return ""; }
    }

    /// <summary>The game's own program in its folder: one that bears its name, else the largest.</summary>
    internal static string MainProgram(string folder, string name)
    {
        if (folder.Length < 4 || !Directory.Exists(folder)) return "";
        string plain = GameShelf.Plain(name).Replace(" ", ""), best = "";
        double most = double.MinValue;
        int seen = 0;
        foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }))
        {
            if (++seen > 300) break;
            if (Helper(f.FullName)) continue;
            var own = GameShelf.Plain(Path.GetFileNameWithoutExtension(f.Name)).Replace(" ", "");
            bool akin = own.Length > 2 && plain.Length > 2 && (own.Contains(plain) || plain.Contains(own));
            double worth = Math.Log2(f.Length / 100_000.0 + 1) + (akin ? 9 : 0) - 0.7 * f.FullName[folder.Length..].Count(c => c == '\\');
            if (worth > most) (most, best) = (worth, f.FullName);
        }
        return best;
    }

    // ================================================================ no shop

    /// <summary>Windows keeps the programs it took for games (Game Mode, Game Bar) under the user's key.</summary>
    private static bool WindowsSaysGame(string exe)
    {
        try { return Keys(Registry.CurrentUser, @"System\GameConfigStore\Children").Any(k => S(k.Key, "MatchedExeFullPath").Equals(exe, StringComparison.OrdinalIgnoreCase)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    private static readonly Regex Helpers = new(@"crash|unins\d*|uninstall|setup|install|redist|vc_?red|dxweb|easyanticheat|battleye|beservice|bootstrapper|webhelper|cefprocess|subprocess|updater|reporter", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>In a game's folder, but not the game: crash reporters, installers, guards against cheating.</summary>
    internal static bool Helper(string exe) => Helpers.IsMatch(Path.GetFileNameWithoutExtension(exe));

    /// <summary>What Windows may take for a game though it is none.</summary>
    private static readonly HashSet<string> Programs = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "opera", "browser", "brave", "vivaldi", "discord", "obs64", "obs32", "vlc", "mpc-hc64", "mpc-be64", "potplayermini64", "spotify", "telegram", "steam", "steamwebhelper",
        "epicgameslauncher", "galaxyclient", "upc", "ubisoftconnect", "eadesktop", "battle.net", "riotclientservices", "riot client", "explorer", "code", "devenv", "photoshop", "blender", "unity", "unrealeditor", "wallpaper64", "wallpaper32",
        "parsecd", "anydesk", "teamviewer", "mstsc", "zoom", "teams", "idea64", "rider64", "davinciresolve", "resolve", "afterfx", "adobe premiere pro",
    };

    private static bool NotAGame(string exe) => Programs.Contains(Path.GetFileNameWithoutExtension(exe));

    /// <summary>Not a part of Windows and none of the well-known programs: the shops may be asked about it.</summary>
    public static bool WorthAsking(string exe) => !Helper(exe) && !NotAGame(exe) && !Inside(exe, Environment.GetFolderPath(Environment.SpecialFolder.Windows));

    /// <summary>Minecraft is a program of Java's: known by whose Java it is.</summary>
    internal static bool Minecraft(string exe) => Path.GetFileName(exe).ToLowerInvariant() is "javaw.exe" or "java.exe"
        && new[] { "minecraft", @"\java-runtime-", @"\jre-legacy", "prismlauncher", "curseforge", "tlauncher", "modrinth", "multimc" }.Any(w => exe.Contains(w, StringComparison.OrdinalIgnoreCase));

    private static readonly Regex NoName = new(@"^(BootstrapPackagedGame|Unity ?Player|Unity|UE\d.*|Unreal.*|Godot.*|Launcher|Game|Client|App(lication)?|OpenJDK.*|Java.*|Electron|nwjs|NW\.js|RPG ?Maker.*|GameMaker.*|Ren'?Py.*|shipping|win64|x64|bin)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly HashSet<string> NoFolder = new(StringComparer.OrdinalIgnoreCase) { "bin", "binaries", "win64", "win32", "x64", "x86", "retail", "release", "game", "content", "build", "app", "client", "windows", "windowsnoeditor", "engine", "system", "wingdk" };

    /// <summary>What to call a program that no shop has named: by its own word for itself, else by the folder it lies in.</summary>
    public static string NameOf(string exe)
    {
        string product = "", what = "";
        try { var v = FileVersionInfo.GetVersionInfo(exe); (product, what) = (v.ProductName ?? "", v.FileDescription ?? ""); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return NameOf(exe, product, what);
    }

    internal static string NameOf(string exe, string product, string description)
    {
        foreach (var own in new[] { product.Trim(), description.Trim() })
            if (own.Length is > 1 and <= 60 && !NoName.IsMatch(own) && !own.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return own;
        var file = Path.GetFileNameWithoutExtension(exe);
        for (var at = Path.GetDirectoryName(exe); !string.IsNullOrEmpty(at) && Path.GetFileName(at) is { Length: > 0 } folder; at = Path.GetDirectoryName(at))
            if (!NoFolder.Contains(folder)) return folder.Length > 60 ? file : folder;
        return file;
    }

    // ================================================================ the registry

    private static IEnumerable<(string Name, RegistryKey Key)> Keys(RegistryKey hive, string path)
    {
        using var at = hive.OpenSubKey(path);
        if (at == null) yield break;
        foreach (var name in at.GetSubKeyNames())
        {
            using var k = at.OpenSubKey(name);
            if (k != null) yield return (name, k);
        }
    }

    private static string S(RegistryKey k, string value) => k.GetValue(value) as string ?? "";
}
