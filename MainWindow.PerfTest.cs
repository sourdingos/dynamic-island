#if DEBUG   // measuring: not in the release build
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run perf [full|lite]": where the island makes one wait. The same steps each time (the start, opening, folding, every
/// tab twice, at rest folded and open, a notice): for each the frames, how long the UI thread worked for the busiest of
/// them, and by name every piece of work that held it longer than a frame has. "full" forces the full graphics.
/// </summary>
public partial class MainWindow
{
    private sealed class PerfWatch : IDisposable
    {
        private static readonly PropertyInfo? NameOf = typeof(DispatcherOperation).GetProperty("Name", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo? ArgsOf = typeof(DispatcherOperation).GetField("_args", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly Dispatcher _d;
        private readonly Stack<(DispatcherOperation Op, long From)> _running = new();
        private long _frameFrom, _frameBusy;
        private readonly long _t0 = Stopwatch.GetTimestamp();
        private readonly TimeSpan _cpu0 = Process.GetCurrentProcess().TotalProcessorTime, _gc0 = GC.GetTotalPauseDuration();
        private readonly TimeSpan _jit0 = System.Runtime.JitInfo.GetCompilationTime(currentThread: true);
        private readonly int _gen2 = GC.CollectionCount(2);
        private readonly Dictionary<int, double> _threads0 = Threads();

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr OpenThread(int access, bool inherit, int id);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern int GetThreadDescription(IntPtr thread, out IntPtr name);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        /// <summary>Each thread's time so far, ms.</summary>
        private static Dictionary<int, double> Threads()
        {
            var all = new Dictionary<int, double>();
            using var me = Process.GetCurrentProcess();
            foreach (ProcessThread t in me.Threads) try { all[t.Id] = t.TotalProcessorTime.TotalMilliseconds; } catch (Exception) { /* it has just ended */ }
            return all;
        }

        /// <summary>The threads that worked most since the start, by name.</summary>
        private string Busiest(double wall)
        {
            static string Name(int id)
            {
                var h = OpenThread(0x0800, false, id);   // THREAD_QUERY_LIMITED_INFORMATION
                if (h == IntPtr.Zero) return "#" + id;
                try { return GetThreadDescription(h, out var p) >= 0 && System.Runtime.InteropServices.Marshal.PtrToStringUni(p) is { Length: > 0 } n ? n : "#" + id; }
                catch (EntryPointNotFoundException) { return "#" + id; }
                finally { CloseHandle(h); }
            }
            return string.Join(", ", Threads().Select(t => (t.Key, Ms: t.Value - _threads0.GetValueOrDefault(t.Key))).OrderByDescending(t => t.Ms).Take(4).Where(t => t.Ms > wall * 0.004)
                .Select(t => $"{(t.Key == GetCurrentThreadId() ? "UI" : Name(t.Key))} {t.Ms / wall * 100:0.0}%"));
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();
        public readonly List<(double Ms, string Name)> Long = [];
        public readonly List<double> Frames = [], Work = [];
        private double _busy;
        /// <summary>How many times WPF drew: at rest it should hardly ever.</summary>
        public int Renders;

        /// <summary>frames: count them too (a hook on every frame makes WPF draw all the time: not at rest).</summary>
        public PerfWatch(Dispatcher d, bool frames = true)
        {
            _d = d;
            d.Hooks.OperationStarted += Begin;
            d.Hooks.OperationCompleted += End;
            if (frames) CompositionTarget.Rendering += Frame;
        }

        private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        private void Begin(object s, DispatcherHookEventArgs e) => _running.Push((e.Operation, Stopwatch.GetTimestamp()));

        private void End(object s, DispatcherHookEventArgs e)
        {
            if (_running.Count == 0) return;
            var (op, from) = _running.Pop();
            long took = Stopwatch.GetTimestamp() - from;
            if (_running.Count > 0) return;   // a piece of work inside another one is a part of it
            _busy += Ms(took);
            _frameBusy += took;
            string name = NameOf?.GetValue(op) as string ?? "?";
            if (name.Contains("RenderMessageHandler")) Renders++;
            if (Ms(took) < 4) return;
            // a timer: whose
            if (ArgsOf?.GetValue(op) is DispatcherTimer t) name += " " + TickOf(t);
            else if (ArgsOf?.GetValue(op) is { } a) name += " (" + a.GetType().Name + ")";
            Long.Add((Ms(took), name));
        }

        private static string TickOf(DispatcherTimer t) =>
            (typeof(DispatcherTimer).GetField("Tick", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(t) as Delegate)?.Method is { } m ? m.DeclaringType?.Name + "." + m.Name : "";

        private TimeSpan _last;
        private void Frame(object? s, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == _last) return;
            long at = Stopwatch.GetTimestamp();
            if (_frameFrom != 0) { Frames.Add(Ms(at - _frameFrom)); Work.Add(Ms(_frameBusy)); }
            _frameFrom = at; _frameBusy = 0; _last = now;
        }

        public string Report()
        {
            double wall = Ms(Stopwatch.GetTimestamp() - _t0);
            var work = Work.OrderByDescending(w => w).ToList();
            var gaps = Frames.OrderByDescending(w => w).ToList();
            double cpu = (Process.GetCurrentProcess().TotalProcessorTime - _cpu0).TotalMilliseconds;
            string top = string.Join("; ", Long.GroupBy(l => l.Name).Select(g => (Name: g.Key, Max: g.Max(x => x.Ms), Sum: g.Sum(x => x.Ms), N: g.Count())).OrderByDescending(g => g.Max).Take(5)
                .Select(g => $"{g.Name} {g.Max:0} ms{(g.N > 1 ? $" (x{g.N}, {g.Sum:0} in all)" : "")}"));
            string frames = work.Count == 0 ? "" : $"longest frame's work {work[0]:0} ms, over 8 ms {work.Count(w => w > 8)} of {work.Count}, longest gap {gaps[0]:0} ms, ";
            return $"UI busy {_busy / wall * 100:0.0}%, drawn {Renders / wall * 1000:0.0} times a second, " + frames +
                   $"JIT {(System.Runtime.JitInfo.GetCompilationTime(currentThread: true) - _jit0).TotalMilliseconds:0} ms, GC {(GC.GetTotalPauseDuration() - _gc0).TotalMilliseconds:0} ms (gen2 {GC.CollectionCount(2) - _gen2}), " +
                   $"CPU {cpu / wall * 100:0.0}% of a core ({Busiest(wall)}){(top.Length > 0 ? "; held it: " + top : "")}";
        }

        public void Dispose()
        {
            _d.Hooks.OperationStarted -= Begin;
            _d.Hooks.OperationCompleted -= End;
            CompositionTarget.Rendering -= Frame;
        }
    }

    /// <summary>What makes WPF draw now: the hooks on every frame and the animations that run.</summary>
    private string WhoDraws()
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        try
        {
            var mc = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext")!;
            var me = mc.GetMethod("From", any)!.Invoke(null, [Dispatcher])!;
            var hooks = new List<string>();
            foreach (var f in mc.GetFields(any).Where(f => typeof(Delegate).IsAssignableFrom(f.FieldType)))
                if ((f.IsStatic ? f.GetValue(null) : f.GetValue(me)) is Delegate d) hooks.AddRange(d.GetInvocationList().Select(h => $"{f.Name}: {h.Method.DeclaringType?.Name}.{h.Method.Name}"));
            var time = mc.GetProperty("TimeManager", any)!.GetValue(me)!;
            var root = time.GetType().GetProperty("TimeManagerClock", any)?.GetValue(time) ?? time.GetType().GetField("_timeManagerClock", any)!.GetValue(time)!;
            var list = root.GetType().GetProperty("InternalRootChildren", any)?.GetValue(root) as System.Collections.IEnumerable;
            var clocks = new List<string>();
            foreach (var w in list ?? Array.Empty<object>())
                if ((w as WeakReference)?.Target is System.Windows.Media.Animation.Clock c && c.CurrentState == System.Windows.Media.Animation.ClockState.Active)
                    clocks.Add($"{c.Timeline.GetType().Name} {c.Timeline.Duration} repeat {c.Timeline.RepeatBehavior}" + (c.Timeline is System.Windows.Media.Animation.DoubleAnimation a ? $" {a.From} to {a.To}" : ""));
            object? Of(string field) => mc.GetField(field, any)?.GetValue(me);
            string pace = $"the screen's rate as WPF has it: {Of("_animationRenderRate")}, it waits: {Of("_interlockState")}, a frame not handed over: {Of("_needToCommitChannel")}";
            return $"{pace}; hooks: {string.Join(", ", hooks)}; animations: {string.Join(", ", clocks.GroupBy(c => c).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key))}";
        }
        catch (Exception e) { return "who draws: " + e.GetType().Name + " " + e.Message; }
    }

    /// <summary>From the constructor on: the start is measured too.</summary>
    private readonly PerfWatch? _perfStart;

    private async Task RunPerfAsync(string variant)
    {
        Island.IsHitTestVisible = false;
        _settings.ExpandOnHover = false;
        NoClickOutside = true;
        void Say(string what, PerfWatch w) { w.Dispose(); Log.Write($"perf {variant}: {what}: {w.Report()}"); }
        async Task Step(string what, int ms, Action? act = null)
        {
            var w = new PerfWatch(Dispatcher, frames: act != null);
            act?.Invoke();
            await Task.Delay(ms);
            Say(what, w);
            if (act == null) Log.Write($"perf {variant}: drawing then: {WhoDraws()}; character {Character.Mood}, frames of the island {_islandFrames}, shimmer {(_auraBrush == null ? "none" : _auraPaused ? "stopped" : "on")}");
        }

        await Task.Delay(9000);
        if (_perfStart != null) { Log.Write($"perf {variant}: the process has run for {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds:0.0} s"); Say("the start", _perfStart); }
        Log.Write($"perf {variant}: graphics {(Lite ? "light" : "full")}, tier {RenderCapability.Tier >> 16}, glass {_settings.Glass}, New Year {_newYearOn}, widgets on Home {_homeWidgets.Count}, code compiled so far: {System.Runtime.JitInfo.GetCompiledMethodCount()} methods in {System.Runtime.JitInfo.GetCompilationTime().TotalMilliseconds:0} ms");
        await Step("folded at rest", 12000);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        await Step("folded at rest, garbage collected", 12000);

        _pinnedOpen = true;
        TabHome.IsChecked = true;
        for (int i = 1; i <= 3; i++)
        {
            _pinnedOpen = true;
            await Step($"opens, time {i}", 1500, Expand);
            _pinnedOpen = false;
            await Step($"folds, time {i}", 1500, () => SetMode(Mode.Compact));
        }
        _pinnedOpen = true;
        Expand();
        await Task.Delay(1500);
        for (int round = 1; round <= 2; round++)
            foreach (var t in Tabs.Where(t => t != TabHome && t != TabChat).Append(TabHome))
                await Step($"round {round}, {t.Name}", 1300, () => t.IsChecked = true);
        await Step("Home open at rest", 8000);
        TabSystem.IsChecked = true;
        await Task.Delay(2500);
        await Step("System open at rest", 8000);
        TabHome.IsChecked = true;
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(2500);
        await Step("folded at rest after opening", 8000);
        await Step("a notice", 4000, () => ShowToast("", "Atoll", L.T("Готово"), ms: 1500));
        await Step("folded at rest after a notice", 8000);
        Log.Write($"perf {variant}: {TopCosts(_costs, Stopwatch.GetTimestamp() - _costsFrom, 0).Replace(Environment.NewLine, " | ")}");
        using (var p = Process.GetCurrentProcess()) Log.Write($"perf {variant}: done, memory {p.WorkingSet64 / 1048576} MB, private {p.PrivateMemorySize64 / 1048576} MB, managed {GC.GetTotalMemory(false) / 1048576} MB");
        Application.Current.Shutdown();
    }
}
#endif
