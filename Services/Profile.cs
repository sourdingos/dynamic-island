using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>
/// Own: everything the user has here as one file, for another computer: all settings, notes, to-dos with their history and pictures, reminders,
/// games, manga, covers, looks, his own sounds and pictures. A zip; with a password it is sealed (<see cref="SealedFile"/>) and then holds the
/// Gemini key too. Not in it: sign-ins on sites (Windows encrypts them for this computer alone).
/// Loading: it is unpacked beside, looked through, paths of the old computer's folders are turned into this one's; the program starts anew and,
/// before it reads anything, puts it in place of what was there. That is kept, for the way back.
/// </summary>
public static partial class Profile
{
    public const string Extension = ".atollprofile";
    private const int FormatNow = 1;
    private const long MostBytes = 4L << 30, MostOfOne = 50 << 20;

    /// <summary>What the user is told.</summary>
    public sealed class Trouble(string say) : Exception(say);

    /// <summary>What a profile says of itself.</summary>
    public sealed class About
    {
        public int Format { get; set; } = FormatNow;
        public string Version { get; set; } = "";
        public int Own { get; set; }
        public DateTime Made { get; set; }
        public string Computer { get; set; } = "";
        public bool Autostart { get; set; }
        /// <summary>Its main screen, in the units places are kept in: the island's own place is carried over in proportion.</summary>
        public double[] Screen { get; set; } = [];
        /// <summary>Where the old computer had its folders: "user" → C:\Users\Аня.</summary>
        public Dictionary<string, string> Folders { get; set; } = [];
        /// <summary>The user's own sounds and pictures, which lay anywhere: their path there → their name in the profile.</summary>
        public Dictionary<string, string> Brought { get; set; } = [];
        public bool Key { get; set; }
        /// <summary>The user's folders and big files the island only shows: they stay where they are.</summary>
        public List<string> Outside { get; set; } = [];
        public Dictionary<string, int> Counts { get; set; } = [];
    }

    /// <summary>Where things lie on a computer.</summary>
    public sealed record Places(string Roaming, string Local, IReadOnlyDictionary<string, string> Folders, double[] Screen)
    {
        public string Incoming => Path.Combine(Local, "incoming");
        public string Before => Path.Combine(Local, "before");
        public string Note => Path.Combine(Local, "swapped.json");
        public string Failed => Path.Combine(Local, "swap-failed");

        public static Places Here()
        {
            var folders = new Dictionary<string, string>();
            void Add(string name, string path) { if (path.Length > 3) folders[name] = path.TrimEnd('\\'); }
            foreach (var (name, f) in new[]
            {
                ("user", Environment.SpecialFolder.UserProfile), ("roaming", Environment.SpecialFolder.ApplicationData), ("local", Environment.SpecialFolder.LocalApplicationData), ("desktop", Environment.SpecialFolder.DesktopDirectory),
                ("documents", Environment.SpecialFolder.MyDocuments), ("pictures", Environment.SpecialFolder.MyPictures), ("music", Environment.SpecialFolder.MyMusic), ("videos", Environment.SpecialFolder.MyVideos),
                ("programs", Environment.SpecialFolder.ProgramFiles), ("programs86", Environment.SpecialFolder.ProgramFilesX86), ("programdata", Environment.SpecialFolder.CommonApplicationData), ("windows", Environment.SpecialFolder.Windows),
            }) Add(name, Environment.GetFolderPath(f));
            Add("downloads", DownloadWatcher.DownloadsFolder());
            return new(Uninstaller.AppDataFolder, Uninstaller.LocalDataFolder, folders, [System.Windows.SystemParameters.PrimaryScreenWidth, System.Windows.SystemParameters.PrimaryScreenHeight]);
        }
    }

    // ================================================================ out

    /// <summary>What isn't taken along: half-written files, broken ones put aside, a profile saved right there.</summary>
    private static readonly Regex Left = new(@"\.tmp$|\.broken-|\.part$|\.atollprofile$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Everything into this file. (What is in memory must have been saved before.)</summary>
    /// <param name="password">"": anybody can read it</param>
    /// <param name="key">the Gemini key: only behind a password</param>
    public static About Save(string file, string password, string key, bool autostart, string version, Places from, Action<long>? done = null)
    {
        var settingsFile = Path.Combine(from.Roaming, "settings.json");
        var settings = JsonNode.Parse(File.ReadAllText(settingsFile)) as JsonObject ?? throw new Trouble(L.T("Файл настроек не прочитать"));
        settings.Remove("GeminiVoiceApiKeySealed");   // sealed for this Windows user: nobody else can open it
        var about = new About
        {
            Version = version, Own = settings["OwnVersion"]?.GetValue<int>() ?? 0, Made = DateTime.Now, Computer = Environment.MachineName, Autostart = autostart, Screen = from.Screen, Folders = new(from.Folders), Key = password.Length > 0 && key.Length > 0,
        };
        long bytes = 0;
        var part = file + ".part";
        try
        {
            using (var disk = File.Create(part))
            using (var closed = password.Length > 0 ? SealedFile.Write(disk, password) : null)
            using (var zip = new ZipArchive(closed ?? disk, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Text(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
                void Copy(string path, string name)
                {
                    try
                    {
                        using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        // pictures are packed already
                        var entry = zip.CreateEntry(name, Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".mp3" ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                        entry.LastWriteTime = File.GetLastWriteTime(path) is { Year: >= 1980 and < 2107 } t ? t : DateTime.Now;
                        using var write = entry.Open();
                        read.CopyTo(write);
                        done?.Invoke(bytes += read.Length);
                    }
                    catch (FileNotFoundException) { /* gone this very moment */ }
                }
                foreach (var path in Files(from.Roaming))
                {
                    var name = Path.GetRelativePath(from.Roaming, path);
                    if (Left.IsMatch(name) || name.Equals("settings.json", StringComparison.OrdinalIgnoreCase)) continue;
                    Copy(path, "roaming/" + name.Replace('\\', '/'));
                }
                var covers = Path.Combine(from.Local, "covers");
                foreach (var path in Files(covers)) if (!Left.IsMatch(path)) Copy(path, "covers/" + Path.GetRelativePath(covers, path).Replace('\\', '/'));
                // sounds and pictures of his own that lie elsewhere
                foreach (var path in OwnFiles(settings).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (path.StartsWith(from.Roaming + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                    if (Directory.Exists(path) || File.Exists(path) && new FileInfo(path).Length > MostOfOne) about.Outside.Add(path);
                    if (!File.Exists(path) || new FileInfo(path).Length > MostOfOne) continue;
                    var name = $"{about.Brought.Count + 1:00}-{Path.GetFileName(path)}";
                    Copy(path, "brought/" + name);
                    about.Brought[path] = name;
                }
                Text("settings.json", settings.ToJsonString());
                if (about.Key) Text("key.txt", key);
                about.Counts = Count(settings, from);
                Text("profile.json", JsonSerializer.Serialize(about));
            }
            File.Move(part, file, overwrite: true);
            return about;
        }
        catch { try { File.Delete(part); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* it stays, half written: its name says so */ } throw; }
    }

    private static IEnumerable<string> Files(string folder) => Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories) : [];

    /// <summary>Files and folders the settings speak of that are the user's own: sounds, widgets' pictures, the photo widget's photo or folder, music, the shelf.</summary>
    private static IEnumerable<string> OwnFiles(JsonObject settings)
    {
        foreach (var name in new[] { "SoundOf", "WidgetPictureOf" })
            if (settings[name] is JsonObject all) foreach (var (_, v) in all) if (Said(v) is { } s && IsPath(s)) yield return s;
        foreach (var name in new[] { "PhotoFile", "PhotoFolder", "MusicFolder" }) if (Said(settings[name]) is { } s && IsPath(s)) yield return s;
        if (settings["Shelf"] is JsonArray shelf) foreach (var one in shelf) if (Said(one) is { } s && IsPath(s)) yield return s;
    }

    private static string? Said(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;
    private static bool IsPath(string s) => s.Length > 3 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] is '\\' or '/';

    private static Dictionary<string, int> Count(JsonObject settings, Places from)
    {
        int In(string file) { try { return JsonNode.Parse(File.ReadAllText(Path.Combine(from.Roaming, file))) is JsonArray a ? a.Count : 0; } catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return 0; } }
        int Of(string name) => settings[name] is JsonArray a ? a.Count : 0;
        return new()
        {
            ["notes"] = In("notes.json"), ["todos"] = Of("WidgetTodos"), ["done"] = In("todo-history.json"), ["reminders"] = Of("Reminders") + Of("StartReminders"), ["games"] = In("games.json"), ["manga"] = In("manga.json"), ["words"] = Words(from),
            ["pictures"] = Files(Path.Combine(from.Roaming, "pictures")).Count(), ["covers"] = Files(Path.Combine(from.Local, "covers")).Count(),
        };
    }

    /// <summary>The words of «Учёба».</summary>
    private static int Words(Places from)
    {
        var file = Path.Combine(from.Roaming, "study.json");
        return File.Exists(file) ? new StudyBook(file).Words.Count() : 0;
    }

    /// <summary>"12 заметок, 40 дел в истории…": what there is of it.</summary>
    public static string Words(About a)
    {
        string[] all =
        [
            .. new (string Key, string Say)[] { ("words", L.T("слов для учёбы: {0}")), ("notes", L.T("заметок: {0}")), ("todos", L.T("дел: {0}")), ("done", L.T("дел в истории: {0}")), ("reminders", L.T("напоминаний: {0}")), ("games", L.T("игр: {0}")), ("manga", L.T("тайтлов: {0}")), ("pictures", L.T("снимков: {0}")), ("covers", L.T("обложек: {0}")) }
                .Where(c => a.Counts.GetValueOrDefault(c.Key) > 0).Select(c => string.Format(c.Say, a.Counts[c.Key])),
        ];
        return L.T("все настройки") + (all.Length > 0 ? ", " + string.Join(", ", all) : "");
    }

    // ================================================================ in: looked at

    /// <summary>A profile opened to be looked at, and taken in from.</summary>
    public sealed class Opened(About about, ZipArchive zip, string? temp) : IDisposable
    {
        public About About { get; } = about;
        internal ZipArchive Zip { get; } = zip;
        public void Dispose()
        {
            Zip.Dispose();
            if (temp != null) try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("profile: " + ex.Message); }
        }
    }

    public static Opened Open(string file, string password, Places here)
    {
        string? temp = null;
        try
        {
            if (SealedFile.IsSealed(file))
            {
                if (password.Length == 0) throw new Trouble(L.T("Файл закрыт паролем: введите его"));
                Directory.CreateDirectory(here.Local);
                temp = Path.Combine(here.Local, "profile-" + Guid.NewGuid().ToString("N") + ".tmp");
                using var from = File.OpenRead(file);
                using var into = File.Create(temp);
                SealedFile.Open(from, password, into);
            }
            var zip = ZipFile.OpenRead(temp ?? file);
            try
            {
                var about = zip.GetEntry("profile.json") is { Length: < 10 << 20 } e && zip.GetEntry("settings.json") != null ? JsonSerializer.Deserialize<About>(Text(e)) : null;
                if (about == null) throw new Trouble(L.T("Это не профиль острова"));
                if (about.Format > FormatNow || about.Own > Settings.CurrentOwn) throw new Trouble(L.F("Профиль сделан более новой версией острова ({0}): сначала обновите программу здесь", about.Version));
                if (zip.Entries.Sum(x => x.Length) > MostBytes) throw new Trouble(L.T("Файл слишком большой"));
                return new(about, zip, temp);
            }
            catch { zip.Dispose(); throw; }
        }
        catch (Exception ex)
        {
            if (temp != null) try { File.Delete(temp); } catch (IOException) { }
            throw ex switch
            {
                Trouble => ex,
                SealedFile.WrongPassword => new Trouble(L.T("Пароль не подходит")),
                SealedFile.Damaged or InvalidDataException or JsonException => new Trouble(L.T("Файл повреждён или это не профиль острова")),
                IOException or UnauthorizedAccessException => new Trouble(L.T("Файл не прочитать") + ": " + ex.Message),
                _ => ex,
            };
        }
    }

    private static string Text(ZipArchiveEntry e) { using var r = new StreamReader(e.Open()); return r.ReadToEnd(); }

    // ================================================================ in: unpacked

    /// <summary>What was put in place of what, and what of it isn't on this computer.</summary>
    public sealed class Swapped
    {
        /// <summary>"loaded", or "back".</summary>
        public string Kind { get; set; } = "loaded";
        public DateTime When { get; set; }
        public About About { get; set; } = new();
        public List<string> Missing { get; set; } = [];
        /// <summary>Was it started with Windows before? (for the way back)</summary>
        public bool AutostartWas { get; set; }
        /// <summary>It lay in <see cref="Places.Before"/>, not in a file.</summary>
        public bool WasHere { get; set; }
        /// <summary>The user has been told.</summary>
        public bool Told { get; set; }
    }

    /// <summary>Unpacked beside what is there, for this computer. It takes its place at the next start (<see cref="SwapIfWaiting"/>).</summary>
    /// <param name="seal">makes of the Gemini key what this computer keeps of it</param>
    /// <param name="find">a shortcut of this name on this computer, or null</param>
    public static Swapped Prepare(Opened profile, Places here, Func<string, string> seal, bool autostartHere, Func<string, string?>? find = null)
    {
        var (about, zip) = (profile.About, profile.Zip);
        Drop(here.Incoming);
        Directory.CreateDirectory(Path.Combine(here.Incoming, "roaming"));
        Directory.CreateDirectory(Path.Combine(here.Incoming, "covers"));
        var turn = Turn(about.Folders, here.Folders);
        foreach (var e in zip.Entries)
        {
            var name = e.FullName.Replace('\\', '/');
            string? to = name.StartsWith("roaming/", StringComparison.Ordinal) ? Inside(Path.Combine(here.Incoming, "roaming"), name["roaming/".Length..])
                : name.StartsWith("covers/", StringComparison.Ordinal) ? Inside(Path.Combine(here.Incoming, "covers"), name["covers/".Length..])
                : name.StartsWith("brought/", StringComparison.Ordinal) ? Inside(Path.Combine(here.Incoming, "roaming", "brought"), name["brought/".Length..]) : null;
            if (to == null || name.EndsWith('/')) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            e.ExtractToFile(to, overwrite: true);
        }

        var missing = new List<string>();
        // the user's own files lie among ours now
        var own = about.Brought.ToDictionary(b => b.Key, b => Path.Combine(here.Roaming, "brought", b.Value), StringComparer.OrdinalIgnoreCase);
        var settings = JsonNode.Parse(Text(zip.GetEntry("settings.json")!)) as JsonObject ?? throw new Trouble(L.T("Файл повреждён или это не профиль острова"));
        settings = (JsonObject)Turned(settings, s => own.TryGetValue(s, out var here_) ? here_ : Installed(turn(s), find))!;
        settings["SignedInSeen"] = null;    // this computer has been switched on some time ago: that is no new start
        Fit(settings, about.Screen, here.Screen);
        if (about.Key && zip.GetEntry("key.txt") is { } key) settings["GeminiVoiceApiKeySealed"] = seal(Text(key));
        var text = settings.ToJsonString();
        var read = JsonSerializer.Deserialize<Settings>(text) ?? throw new Trouble(L.T("Файл повреждён или это не профиль острова"));   // it can be read, or nothing is changed
        File.WriteAllText(Path.Combine(here.Incoming, "roaming", "settings.json"), text);
        foreach (var path in read.DockApps.Concat(read.FolderApps).Concat(read.Parts.All.Where(p => p.Id.StartsWith("open:", StringComparison.Ordinal)).Select(p => p.Id[5..])).Concat(read.Shelf).Append(read.MusicFolder).Append(read.PhotoFolder)) Miss(path);

        foreach (var file in new[] { "games.json", "manga.json", "usage.json" })
        {
            var at = Path.Combine(here.Incoming, "roaming", file);
            if (!File.Exists(at) || JsonNode.Parse(File.ReadAllText(at)) is not { } all) continue;
            all = Turned(all, turn)!;
            File.WriteAllText(at, all.ToJsonString());
            if (file == "games.json" && all is JsonArray games)
                foreach (var g in games.OfType<JsonObject>())
                    if (Said(g["Folder"]) is { Length: > 0 } folder ? !Directory.Exists(folder) : Said(g["Exe"]) is { Length: > 0 } exe && !File.Exists(exe)) missing.Add(Said(g["Name"]) ?? "");
        }

        var made = new Swapped { Kind = "loaded", When = DateTime.Now, About = about, Missing = [.. missing.Where(m => m.Length > 0).Distinct()], AutostartWas = autostartHere };
        File.WriteAllText(Path.Combine(here.Incoming, "ready.json"), JsonSerializer.Serialize(made));   // the last thing: without it nothing is swapped
        return made;

        void Miss(string path) { if (IsPath(path) && !own.ContainsValue(path) && !File.Exists(path) && !Directory.Exists(path)) missing.Add(Path.GetFileNameWithoutExtension(path.TrimEnd('\\'))); }
    }

    /// <summary>A name out of the file as a place inside this folder; null: it would lead out of it.</summary>
    private static string? Inside(string folder, string name)
    {
        if (name.Length == 0 || name.Contains(':') || name.StartsWith('/') || name.Split('/').Any(p => p is ".." or "." || p.Trim().Length == 0 && p.Length > 0)) return null;
        var full = Path.GetFullPath(Path.Combine(folder, name.Replace('/', '\\')));
        return full.StartsWith(Path.GetFullPath(folder) + "\\", StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    /// <summary>Paths in the old computer's folders → in this one's, the deepest folder first (Documents may lie outside the user's own).</summary>
    private static Func<string, string> Turn(Dictionary<string, string> then, IReadOnlyDictionary<string, string> now)
    {
        var pairs = then.Where(t => t.Value.Length > 3 && now.ContainsKey(t.Key)).Select(t => (From: t.Value.TrimEnd('\\'), To: now[t.Key])).OrderByDescending(p => p.From.Length).ToList();
        return s =>
        {
            int at = s.StartsWith("open:", StringComparison.Ordinal) ? 5 : 0;
            if (!IsPath(s[at..])) return s;
            foreach (var (from, to) in pairs)
                if (s.AsSpan(at).StartsWith(from, StringComparison.OrdinalIgnoreCase) && (s.Length == at + from.Length || s[at + from.Length] is '\\' or '/')) return s[..at] + to + s[(at + from.Length)..];
            return s;
        };
    }

    /// <summary>A program that isn't where it was there, but whose shortcut is in the Start menu here: that one.</summary>
    private static string Installed(string s, Func<string, string?>? find)
    {
        int at = s.StartsWith("open:", StringComparison.Ordinal) ? 5 : 0;
        var path = s[at..];
        return find != null && IsPath(path) && Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" && !File.Exists(path) && find(Path.GetFileNameWithoutExtension(path)) is { } there ? s[..at] + there : s;
    }

    /// <summary>The island's places on another screen: in proportion (moved to the right edge there, it is at the right edge here). Widgets on the desktop see to theirs themselves.</summary>
    private static void Fit(JsonObject settings, double[] then, double[] now)
    {
        if (then is not [> 100, > 100] || now is not [> 100, > 100] || then.AsSpan().SequenceEqual(now)) return;
        double? Of(JsonNode? n, int side) => n is JsonValue v && v.TryGetValue(out double at) ? at >= 0 && at <= then[side] ? Math.Round(at * now[side] / then[side], 1) : at : null;
        void Pair(JsonNode? n) { if (n is JsonArray { Count: 2 } a) for (int i = 0; i < 2; i++) if (Of(a[i], i) is { } at) a[i] = at; }
        if (Of(settings["CenterX"], 0) is { } x) settings["CenterX"] = x;
        if (Of(settings["Top"], 1) is { } y) settings["Top"] = y;
        Pair(settings["AttachAt"]);
        if (settings["AppPlaces"] is JsonObject apps) foreach (var (_, place) in apps) Pair(place);
    }

    /// <summary>What the user has written himself is left alone.</summary>
    private static readonly HashSet<string> Words_ = ["Text", "Title", "Note", "Name"];

    private static JsonNode? Turned(JsonNode? n, Func<string, string> turn)
    {
        switch (n)
        {
            case JsonObject o:
            {
                var made = new JsonObject();
                foreach (var (key, v) in o) made[turn(key)] = Words_.Contains(key) ? v?.DeepClone() : Turned(v, turn);
                return made;
            }
            case JsonArray a: return new JsonArray([.. a.Select(x => Turned(x, turn))]);
            case JsonValue v when v.TryGetValue(out string? s): return JsonValue.Create(turn(s));
            default: return n?.DeepClone();
        }
    }

    // ================================================================ put in place, and back

    /// <summary>Has anything been unpacked for the next start (or half unpacked)? Asked at every start.</summary>
    public static bool Waits => Directory.Exists(Path.Combine(Uninstaller.LocalDataFolder, "incoming"));

    /// <summary>
    /// At the start, before anything is read: what waits takes its place; what was there goes to <see cref="Places.Before"/>. All of it or nothing:
    /// if one step fails, those done are undone; if the computer goes out in the middle, the next start ends what was begun. Returns what was
    /// done (null: nothing waited).
    /// </summary>
    public static Swapped? SwapIfWaiting(Places here)
    {
        var ready = Path.Combine(here.Incoming, "ready.json");
        if (!File.Exists(ready)) { if (Directory.Exists(here.Incoming)) Drop(here.Incoming); return null; }   // half unpacked: the program was closed meanwhile
        var done = new Stack<(string From, string To)>();
        bool wayBack = false;
        void Move(string from, string to) { if (!Directory.Exists(from)) return; MoveFolder(from, to); done.Push((from, to)); }
        string was = Path.Combine(here.Before, "roaming"), came = Path.Combine(here.Incoming, "roaming"), covers = Path.Combine(here.Local, "covers"), coversWere = Path.Combine(here.Before, "covers");
        try
        {
            var what = JsonSerializer.Deserialize<Swapped>(File.ReadAllText(ready)) ?? throw new JsonException();
            wayBack = what.WasHere;
            // what came is in its place already: it was broken off after that, and only the rest is to be done
            if (Directory.Exists(came) || !Directory.Exists(was))
            {
                if (!Directory.Exists(here.Roaming) && Directory.Exists(was))
                {
                    // broken off before that: what lies in "before" is no old copy, it is all there was. Back with it, and once more from the beginning
                    MoveFolder(was, here.Roaming);
                    if (!Directory.Exists(covers) && Directory.Exists(coversWere)) MoveFolder(coversWere, covers);
                }
                Drop(here.Before);
                Directory.CreateDirectory(here.Before);
                Move(here.Roaming, was);
                Move(covers, coversWere);
                Move(came, here.Roaming);
            }
            Move(Path.Combine(here.Incoming, "covers"), covers);
            File.WriteAllText(here.Note, JsonSerializer.Serialize(what));
            Drop(here.Incoming);
            Log.Write("profile: " + what.Kind);
            return what;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write("profile: not put in place, all as it was: " + ex.GetType().Name + ": " + ex.Message);
            while (done.TryPop(out var m))
                try { MoveFolder(m.To, m.From); } catch (Exception back) when (back is IOException or UnauthorizedAccessException) { Log.Write("profile: back: " + back.Message); }
            try
            {
                File.WriteAllText(here.Failed, "");
                File.Delete(ready);
                // what came from there goes back there: it may be the only copy
                if (wayBack) { Drop(here.Before); MoveFolder(here.Incoming, here.Before); }
            }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException) { Log.Write("profile: " + again.Message); }
            return null;
        }
    }

    /// <summary>Did it not work the last time? (told once)</summary>
    public static bool Failed(Places here)
    {
        if (!File.Exists(here.Failed)) return false;
        try { File.Delete(here.Failed); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("profile: " + ex.Message); }
        return true;
    }

    /// <summary>What was swapped last, if the way back is there.</summary>
    public static Swapped? Last(Places here)
    {
        try { return File.Exists(here.Note) && Directory.Exists(Path.Combine(here.Before, "roaming")) ? JsonSerializer.Deserialize<Swapped>(File.ReadAllText(here.Note)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public static void Told(Places here, Swapped what)
    {
        what.Told = true;
        try { File.WriteAllText(here.Note, JsonSerializer.Serialize(what)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("profile: " + ex.Message); }
    }

    /// <summary>What was there before is made ready to come back at the next start (and what is there now to be had back then).</summary>
    public static void PrepareBack(Places here, Swapped last, bool autostartHere)
    {
        Drop(here.Incoming);
        var back = new Swapped { WasHere = true, Kind = last.Kind == "back" ? "loaded" : "back", When = DateTime.Now, About = new() { Autostart = last.AutostartWas, Computer = last.About.Computer, Made = last.About.Made, Version = last.About.Version, Counts = last.About.Counts }, AutostartWas = autostartHere };
        File.WriteAllText(Path.Combine(here.Before, "ready.json"), JsonSerializer.Serialize(back));   // before the move: whatever happens in between, it isn't taken for something half unpacked
        MoveFolder(here.Before, here.Incoming);
    }

    private static void Drop(string folder)
    {
        if (!Directory.Exists(folder)) return;
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>How long a folder is waited for that somebody holds a file in.</summary>
    internal static TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>On one disk it is one stroke; onto another, a copy and then the end of the first.</summary>
    private static void MoveFolder(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if (string.Equals(Path.GetPathRoot(from), Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase))
        {
            // a guard or the search looks through files just written: Windows doesn't move the folder till it is done
            for (var clock = System.Diagnostics.Stopwatch.StartNew(); ; Thread.Sleep(100))
                try { Directory.Move(from, to); return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && clock.Elapsed < Patience && Directory.Exists(from) && !Directory.Exists(to)) { /* once more */ }
        }
        foreach (var file in Files(from))
        {
            var there = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(there)!);
            File.Copy(file, there, overwrite: true);
        }
        Directory.CreateDirectory(to);
        Directory.Delete(from, recursive: true);
    }
}
