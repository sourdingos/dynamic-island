using System.Diagnostics;

namespace DynamicIsland.Services;

/// <summary>
/// Own: how long the program takes till its capsule is on the screen, and what of: one line in the log at each start. What takes long there
/// is seen on any computer, not only on the one it was measured on.
/// </summary>
internal static class StartClock
{
    private static readonly List<(string What, double At)> Marks = [];
    private static readonly List<(string What, double Ms)> Parts = [];
    private static DateTime _began;
    private static bool _over;

    private static double Now => (DateTime.Now - _began).TotalMilliseconds;

    /// <summary>The first word of the program itself: what was before is Windows' and .NET's.</summary>
    public static void Begin()
    {
        try { using var me = Process.GetCurrentProcess(); _began = me.StartTime; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { _over = true; return; }
        Mark(".NET");
    }

    /// <summary>This has been done by now.</summary>
    public static void Mark(string what) { if (!_over) Marks.Add((what, Now)); }

    /// <summary>One of the many parts of a step: told of only if it takes its time.</summary>
    public static void Part(string what, TimeSpan took) { if (!_over && took.TotalMilliseconds >= 8) Parts.Add((what, took.TotalMilliseconds)); }

    /// <summary>The capsule is there.</summary>
    public static void Over()
    {
        if (_over || Marks.Count == 0) return;
        Mark("drawn");
        _over = true;
        double was = 0;
        var steps = Marks.ConvertAll(m => { var s = $"{m.What} {m.At - was:0}"; was = m.At; return s; });
        Log.Write($"start: on the screen after {was:0} ms: {string.Join(", ", steps)}{(Parts.Count > 0 ? "; of it " + string.Join(", ", Parts.OrderByDescending(p => p.Ms).Take(8).Select(p => $"{p.What} {p.Ms:0}")) : "")}");
    }
}
