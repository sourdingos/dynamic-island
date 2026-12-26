using System.IO;
using System.Text.Json;

namespace DynamicIsland.Services;

/// <summary>A thing that was done: what, when it was written down and when it was ticked.</summary>
public sealed class DoneTodo
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public string Format { get; set; } = "";
    public List<string> Pictures { get; set; } = [];
    public DateTime? Created { get; set; }
    public DateTime Done { get; set; }
}

/// <summary>
/// Own: the to-do list's history. What is ticked stays on the list, struck out, till the day is over (a wrong tick is
/// taken back with a click), and is in the history at once; the next day it leaves the list by itself. Its words and pictures can be
/// changed in both places: what stands in the two is kept the same. Kept in %APPDATA%\DynamicIsland\todo-history.json, the last thousand.
/// </summary>
public static class TodoStore
{
    public const int Keep = 1000;

    /// <summary>The file; tests point it elsewhere.</summary>
    internal static string FilePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "todo-history.json");

    private static List<DoneTodo>? _history;
    /// <summary>What was done, the latest first.</summary>
    public static List<DoneTodo> History => _history ??= Load();

    internal static void Forget() => _history = null;

    private static List<DoneTodo> Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<List<DoneTodo>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch (Exception ex)
        {
            Log.Write("to-do history: read: " + ex.GetType().Name + ": " + ex.Message);
            try { File.Copy(FilePath, FilePath + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), overwrite: false); } catch { /* nothing to keep */ }
        }
        return [];
    }

    private static void Save()
    {
        if (Settings.ReadOnly) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(History));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) { Log.Write("to-do history: save: " + ex.GetType().Name + ": " + ex.Message); }
    }

    /// <summary>A new thing on the list, with today's date.</summary>
    public static WidgetTodo New(string text, DateTime now) => New(RichText.Of(text), [], now);

    public static WidgetTodo New(RichText text, List<string> pictures, DateTime now)
    {
        text = Words(text);
        return new() { Id = Guid.NewGuid().ToString("N"), Text = text.Text, Format = text.Format, Pictures = pictures, Created = now };
    }

    /// <summary>A thing's words as they are kept: no spaces around them.</summary>
    public static RichText Words(RichText text)
    {
        text = NoteText.Trimmed(text.Modern());
        int blank = text.Length - text.Text.TrimStart().Length;
        return text.Slice(blank, text.Length - blank);
    }

    /// <summary>What was done and still stands on the list, and its entry in the history: are they one?</summary>
    private static bool Same(DoneTodo h, WidgetTodo t) => h.Id.Length > 0 || t.Id.Length > 0 ? h.Id == t.Id : t.Done && h.Text == t.Text && h.Done == t.DoneAt;

    private static DoneTodo Entry(WidgetTodo t, DateTime done)
    {
        if (t.Id.Length == 0) t.Id = Guid.NewGuid().ToString("N");
        return new() { Id = t.Id, Text = t.Text, Format = t.Format, Pictures = [.. t.Pictures], Created = t.Created, Done = done };
    }

    /// <summary>Its words or pictures were changed on the list: done already, its entry in the history changes with it.</summary>
    public static void Change(WidgetTodo item, RichText? text = null, List<string>? pictures = null)
    {
        var entry = item.Done ? History.Find(h => Same(h, item)) : null;
        if (text != null) (item.Text, item.Format) = (text.Text, text.Format);
        if (pictures != null) item.Pictures = pictures;
        if (entry == null) return;
        if (item.Id.Length == 0) item.Id = Guid.NewGuid().ToString("N");
        (entry.Id, entry.Text, entry.Format, entry.Pictures) = (item.Id, item.Text, item.Format, [.. item.Pictures]);
        Save();
    }

    /// <summary>The same from the history's side. Returns whether the list changed too.</summary>
    public static bool Change(DoneTodo entry, List<WidgetTodo> list, RichText? text = null, List<string>? pictures = null)
    {
        var item = list.Find(t => Same(entry, t));
        if (text != null) (entry.Text, entry.Format) = (text.Text, text.Format);
        if (pictures != null) entry.Pictures = pictures;
        if (item != null)
        {
            if (entry.Id.Length == 0) entry.Id = item.Id = Guid.NewGuid().ToString("N");
            (item.Text, item.Format, item.Pictures) = (entry.Text, entry.Format, [.. entry.Pictures]);
        }
        Save();
        return item != null;
    }

    /// <summary>Ticked, or the tick taken back: the history follows.</summary>
    public static void Tick(WidgetTodo item, bool done, DateTime now)
    {
        if (item.Done == done) return;
        if (done)
        {
            item.Done = true;
            item.DoneAt = now;
            History.Insert(0, Entry(item, now));
            if (History.Count > Keep) History.RemoveRange(Keep, History.Count - Keep);
        }
        else
        {
            int at = History.FindIndex(h => Same(h, item));
            item.Done = false;
            item.DoneAt = null;
            if (at >= 0) History.RemoveAt(at);
        }
        Save();
    }

    /// <summary>
    /// What was done on an earlier day leaves the list. A tick from before there was a history (no time on it) goes into
    /// it under today. Returns whether the list changed.
    /// </summary>
    public static bool Tidy(List<WidgetTodo> list, DateTime now)
    {
        bool old = false;
        foreach (var t in list.Where(t => t.Done && t.DoneAt == null))
        {
            t.DoneAt = now;
            History.Insert(0, Entry(t, now));
            old = true;
        }
        if (old) Save();
        return list.RemoveAll(t => t.Done && t.DoneAt is { } d && d.Date < now.Date) > 0 || old;
    }

    /// <summary>Back on the list from the history, as not done.</summary>
    public static void Return(DoneTodo item, List<WidgetTodo> list)
    {
        if (!History.Remove(item)) return;
        // still on the list, struck out: that very one
        if (list.Find(t => t.Done && Same(item, t)) is { } same) { same.Done = false; same.DoneAt = null; }
        else list.Insert(0, new WidgetTodo { Id = item.Id, Text = item.Text, Format = item.Format, Pictures = [.. item.Pictures], Created = item.Created });
        Save();
    }

    public static void Remove(DoneTodo item) { if (History.Remove(item)) Save(); }

    public static void Clear() { History.Clear(); Save(); }

    // ---------------------------------------------------------------- week after week

    /// <summary>The first day of the week a day is in, as the user's language has it (Monday, Sunday).</summary>
    public static DateTime WeekOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek - (int)Loc.Culture.DateTimeFormat.FirstDayOfWeek + 7) % 7));

    /// <summary>"Эта неделя", "Прошлая неделя", "7–13 декабря", "29 декабря – 4 января", with the year if it isn't this one.</summary>
    public static string WeekName(DateTime first, DateTime now)
    {
        if (first == WeekOf(now)) return L.T("Эта неделя");
        if (first == WeekOf(now).AddDays(-7)) return L.T("Прошлая неделя");
        return WeekDays(first, now);
    }

    public static string WeekDays(DateTime first, DateTime now)
    {
        var last = first.AddDays(6);
        string Month(DateTime d, bool year) => d.ToString(Loc.Culture.DateTimeFormat.MonthDayPattern + (year ? " yyyy" : ""), Loc.Culture);
        bool year = last.Year != now.Year;
        if (first.Month != last.Month) return Month(first, first.Year != last.Year) + " – " + Month(last, year);
        // the two days with the month once: before or after them, as the language has it
        bool dayFirst = Loc.Culture.DateTimeFormat.MonthDayPattern.IndexOf('d') < Loc.Culture.DateTimeFormat.MonthDayPattern.IndexOf('M');
        return dayFirst ? $"{first.Day}–{Month(last, year)}" : $"{Month(first, false)}–{last.Day}{(year ? ", " + last.Year : "")}";
    }

    /// <summary>"сегодня", "вчера", "20 дек.", "20 дек. 2025" — the day something was written down.</summary>
    public static string Day(DateTime d, DateTime now) =>
        d.Date == now.Date ? L.T("сегодня") : d.Date == now.Date.AddDays(-1) ? L.T("вчера")
        : d.ToString(d.Year == now.Year ? "d MMM" : "d MMM yyyy", Loc.Culture);
}
