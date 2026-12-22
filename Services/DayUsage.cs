using System.Globalization;
using System.IO;
using System.Text.Json;

namespace DynamicIsland.Services;

/// <summary>
/// The day in numbers: how long each program was in front, hour by hour, and a few counters (songs, screenshots,
/// finished timers, "Do not disturb"). Kept in %APPDATA%\DynamicIsland\usage.json, only on this PC, for a month.
/// Program names only: no window titles, no pages, no keys.
/// </summary>
public sealed class DayUsage
{
    public const int KeepDays = 31;

    public sealed class Day
    {
        /// <summary>Program key (exe name, lower case) → seconds in front.</summary>
        public Dictionary<string, int> Apps { get; set; } = [];
        /// <summary>Seconds at the computer in each hour of the day.</summary>
        public int[] Hours { get; set; } = new int[24];
        public int Tracks { get; set; }
        public int Shots { get; set; }
        public int Timers { get; set; }
        public int QuietSeconds { get; set; }

        public int Total() => Apps.Values.Sum();
    }

    /// <summary>What a program is called and where it lives (for its icon).</summary>
    public sealed class Program
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
    }

    private sealed class Data
    {
        public Dictionary<string, Program> Programs { get; set; } = [];
        public Dictionary<string, Day> Days { get; set; } = [];
    }

    private readonly string _file;
    private readonly object _writing = new();
    private Data _data = new();
    private bool _dirty;
    private double _rest;   // the part of a second not booked yet

    public DayUsage(string file)
    {
        _file = file;
        Load();
    }

    public static string DefaultFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "usage.json");

    private static string KeyOf(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>That day's record, or an empty one.</summary>
    public Day Of(DateTime day) => _data.Days.GetValueOrDefault(KeyOf(day)) ?? new Day();

    public bool Has(DateTime day) => _data.Days.ContainsKey(KeyOf(day));

    /// <summary>The first day there is anything about, or null.</summary>
    public DateTime? Oldest => _data.Days.Count == 0 ? null
        : DateTime.ParseExact(_data.Days.Keys.Min(StringComparer.Ordinal)!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public Program? ProgramOf(string key) => _data.Programs.GetValueOrDefault(key);

    private Day ForWriting(DateTime now)
    {
        var key = KeyOf(now);
        if (!_data.Days.TryGetValue(key, out var d))
        {
            _data.Days[key] = d = new Day();
            Prune(now);
        }
        _dirty = true;
        return d;
    }

    /// <summary>
    /// <paramref name="seconds"/> more with this program in front. The calls come about once a second but never exactly:
    /// what is left of a second is kept for the next call, so an hour is an hour.
    /// </summary>
    public void Add(DateTime now, string key, double seconds, string name, string path)
    {
        if (key.Length == 0 || seconds <= 0) return;
        _rest += seconds;
        int whole = (int)_rest;
        if (whole == 0) return;
        _rest -= whole;
        var d = ForWriting(now);
        d.Apps[key] = d.Apps.GetValueOrDefault(key) + whole;
        d.Hours[now.Hour] = Math.Min(3600, d.Hours[now.Hour] + whole);
        if (!_data.Programs.TryGetValue(key, out var p)) _data.Programs[key] = p = new Program();
        if (name.Length > 0) p.Name = name;
        if (path.Length > 0) p.Path = path;
    }

    public void AddTrack(DateTime now) => ForWriting(now).Tracks++;
    public void AddShot(DateTime now) => ForWriting(now).Shots++;
    public void AddTimer(DateTime now) => ForWriting(now).Timers++;
    public void AddQuiet(DateTime now, int seconds) => ForWriting(now).QuietSeconds += seconds;

    /// <summary>The programs of a day, the longest first; everything after <paramref name="top"/> as one sum.</summary>
    public (List<(string Key, string Name, int Seconds)> Top, int Others) Ranking(DateTime day, int top)
    {
        var all = Of(day).Apps.Where(a => a.Value > 0)
            .Select(a => (a.Key, Name: ProgramOf(a.Key)?.Name is { Length: > 0 } n ? n : a.Key, Seconds: a.Value))
            .OrderByDescending(a => a.Seconds).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return (all.Take(top).ToList(), all.Skip(top).Sum(a => a.Seconds));
    }

    /// <summary>A month is kept; programs nobody opened in it are forgotten too.</summary>
    private void Prune(DateTime now)
    {
        var first = KeyOf(now.Date.AddDays(1 - KeepDays));
        foreach (var old in _data.Days.Keys.Where(k => string.CompareOrdinal(k, first) < 0).ToList()) _data.Days.Remove(old);
        var used = _data.Days.Values.SelectMany(d => d.Apps.Keys).ToHashSet();
        foreach (var gone in _data.Programs.Keys.Where(k => !used.Contains(k)).ToList()) _data.Programs.Remove(gone);
    }

    public void Clear()
    {
        _data = new Data();
        _rest = 0;
        _dirty = true;
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_file)) return;
            _data = JsonSerializer.Deserialize<Data>(File.ReadAllText(_file)) ?? new Data();
            _data.Days ??= [];
            _data.Programs ??= [];
            foreach (var d in _data.Days.Values)
            {
                d.Apps ??= [];
                if (d.Hours is not { Length: 24 }) d.Hours = new int[24];
            }
        }
        catch (Exception ex)
        {
            Log.Write("usage: read: " + ex.GetType().Name + ": " + ex.Message);
            _data = new Data();
            // kept aside: the next save must not write an empty month over one that couldn't be read
            try { File.Copy(_file, _file + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), overwrite: false); } catch { /* nothing to keep */ }
        }
    }

    /// <summary>Writes the file when something changed: whole to a file beside it, then put in its place.</summary>
    public void Save(bool wait = false)
    {
        if (!_dirty) return;
        _dirty = false;
        string json = JsonSerializer.Serialize(_data);
        void Write()
        {
            lock (_writing)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                    var tmp = _file + ".tmp";
                    File.WriteAllText(tmp, json);
                    File.Move(tmp, _file, overwrite: true);
                }
                catch (Exception ex)
                {
                    _dirty = true;   // tried again at the next save
                    Log.Write("usage: save: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }
        if (wait) Write(); else Task.Run(Write);
    }

    /// <summary>"2 ч 05 мин", "45 мин", "меньше минуты".</summary>
    public static string Spell(int seconds)
    {
        int minutes = seconds / 60;
        if (minutes >= 60) return L.F("{0} ч {1:00} мин", minutes / 60, minutes % 60);
        return minutes >= 1 ? L.F("{0} мин", minutes) : L.T("меньше минуты");
    }
}
