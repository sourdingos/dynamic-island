using System.IO;
using System.Text.Json;

namespace DynamicIsland.Services;

/// <summary>A thing that was done: what, when it was written down and when it was ticked.</summary>
public sealed class DoneTodo
{
    public string Text { get; set; } = "";
    public DateTime? Created { get; set; }
    public DateTime Done { get; set; }
}

/// <summary>
/// Own: the to-do list's history. What is ticked stays on the list, struck out, till the day is over (a wrong tick is
/// taken back with a click), and is in the history at once; the next day it leaves the list by itself. Kept in
/// %APPDATA%\DynamicIsland\todo-history.json, the last thousand.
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
    public static WidgetTodo New(string text, DateTime now) => new() { Text = text.Trim(), Created = now };

    /// <summary>Ticked, or the tick taken back: the history follows.</summary>
    public static void Tick(WidgetTodo item, bool done, DateTime now)
    {
        if (item.Done == done) return;
        if (done)
        {
            item.Done = true;
            item.DoneAt = now;
            History.Insert(0, new DoneTodo { Text = item.Text, Created = item.Created, Done = now });
            if (History.Count > Keep) History.RemoveRange(Keep, History.Count - Keep);
        }
        else
        {
            var was = item.DoneAt;
            item.Done = false;
            item.DoneAt = null;
            int at = History.FindIndex(h => h.Text == item.Text && h.Done == was);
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
            History.Insert(0, new DoneTodo { Text = t.Text, Created = t.Created, Done = now });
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
        if (list.FirstOrDefault(t => t.Done && t.Text == item.Text && t.DoneAt == item.Done) is { } same) { same.Done = false; same.DoneAt = null; }
        else list.Insert(0, new WidgetTodo { Text = item.Text, Created = item.Created });
        Save();
    }

    public static void Remove(DoneTodo item) { if (History.Remove(item)) Save(); }

    public static void Clear() { History.Clear(); Save(); }

    /// <summary>"сегодня", "вчера", "20 дек.", "20 дек. 2025" — the day something was written down.</summary>
    public static string Day(DateTime d, DateTime now) =>
        d.Date == now.Date ? L.T("сегодня") : d.Date == now.Date.AddDays(-1) ? L.T("вчера")
        : d.ToString(d.Year == now.Year ? "d MMM" : "d MMM yyyy", Loc.Culture);
}
