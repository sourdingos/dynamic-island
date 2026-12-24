#if DEBUG   // a measurement: not in the release build
using System.Diagnostics;
using System.Windows;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; load": what the island takes, folded and on its pages, left alone: the processor (all of the program, and its
/// interface alone), the memory asked for, how often anything on it is laid out; and what one opening and one change of page take. In the
/// settings it comes with since own.9 and in those it came with before; on a plain island and on a living background with the plates blurred.
/// (It compiles with the code of own.8 as well: .github/part.ps1 runs both on one machine, "before:load".)
/// </summary>
public partial class MainWindow
{
    /// <summary>"blurcost": what a living background takes on the open island, with the plates blurred and without; which part of the work is whose.</summary>
    private async Task OwnBlurCostAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        Motion.TestSystemReduced = Motion.TestNoTransparency = false;
        ApplyGlass();
        FillShelves(folder, 14, 12);
        _settings.HomeWidgets.Clear();
        foreach (var (id, shape) in new[] { ("games", "M"), ("manga", "M"), ("todo", "M"), ("calendar", "S") }) _settings.HomeWidgets[id] = shape;
        BuildHome();
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        Expand();
        await Task.Delay(25000);   // the pages made ahead are done by then
        var me = Process.GetCurrentProcess();
        async Task Take(string what)
        {
            await Task.Delay(1500);
            me.Refresh();
            var was = me.TotalProcessorTime; var clock = Stopwatch.StartNew(); long drawn = Season.Pictures;
            await Task.Delay(5000);
            me.Refresh();
            Log.Write($"own: blurcost, {what}: {((me.TotalProcessorTime - was).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture)} % of a core, {((Season.Pictures - drawn) / clock.Elapsed.TotalSeconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} pictures of the background a second");
        }
        void Blur(int v) { SetLook("tiles.blur", v.ToString()); AtelierRefresh(all: true); }
        await Take("plain");
        foreach (var scene in new[] { "aurora", "rain" })
        {
            _settings.Backdrop = scene; ApplyScene();
            Blur(0);
            await Take(scene);
            Season.Hollow = true;
            await Take(scene + ", all round it but not itself");
            ExpandedView.Visibility = System.Windows.Visibility.Hidden;
            await Take(scene + ", neither it nor the page");
            Season.Hollow = false;
            await Take(scene + ", without the page");
            ExpandedView.Visibility = System.Windows.Visibility.Visible;
            var cut = Season.Clip;
            Season.Clip = null;
            await Take(scene + ", not cut to the outline");
            Season.Clip = cut;
            var body = IslandContent.Clip;
            IslandContent.Clip = null;
            await Take(scene + ", the page not cut");
            IslandContent.Clip = body;
            Blur(40);
            await Take(scene + ", blurred 40");
            Season.Hollow = true;
            await Take(scene + ", blurred 40, all but itself");
            Season.Hollow = false;
        }
        check("measured", true);
    }

    private async Task OwnLoadAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;   // the program chooses light graphics itself where there is no card
        Motion.TestSystemReduced = Motion.TestNoTransparency = false;
        ApplyGlass();
        FillShelves(folder, 70, 45);
        _settings.HomeWidgets.Clear();
        foreach (var (id, shape) in new[] { ("games", "M"), ("manga", "M"), ("clock", "S"), ("system", "M"), ("weather", "S"), ("todo", "M"), ("calendar", "S") }) _settings.HomeWidgets[id] = shape;
        BuildHome();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(9000);   // the pages made ahead are done by then

        var me = Process.GetCurrentProcess();
        int ui = (int)Native.GetCurrentThreadId();
        (double All, double Ui) Spent()
        {
            me.Refresh();
            double one = 0;
            foreach (ProcessThread t in me.Threads)
                try { if (t.Id == ui) one = t.TotalProcessorTime.TotalMilliseconds; } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            return (me.TotalProcessorTime.TotalMilliseconds, one);
        }
        int layouts = 0;
        Root.LayoutUpdated += (_, _) => layouts++;
        string Said(double v, string how) => v.ToString(how, System.Globalization.CultureInfo.InvariantCulture);
        async Task Rest(string what, int ms)
        {
            ResetCosts();
            layouts = 0;
            var was = Spent(); long memory = GC.GetTotalAllocatedBytes(); var clock = Stopwatch.StartNew();
            await Task.Delay(ms);
            double wall = clock.Elapsed.TotalMilliseconds;
            var now = Spent();
            var top = string.Join(", ", _costs.OrderByDescending(c => c.Value.Ticks).Take(3).Select(c => $"{c.Key} {Said(c.Value.Ticks * 1000.0 / Stopwatch.Frequency / wall * 1000, "0.0")} ms/s"));
            Log.Write($"own: load, {what}: {Said((now.All - was.All) / wall * 100, "0.0")} % of a core (the interface {Said((now.Ui - was.Ui) / wall * 100, "0.0")}), {(GC.GetTotalAllocatedBytes() - memory) / 1024.0 / wall * 1000:0} KB/s, laid out {Said(layouts / wall * 1000, "0.0")}/s; {top}");
        }
        async Task Once(string what, int times, Func<int, Action> act)
        {
            double all = 0, one = 0;
            for (int i = 0; i < times; i++)
            {
                await Task.Delay(700);
                var was = Spent();
                act(i)();
                await Task.Delay(1100);
                var now = Spent();
                all += now.All - was.All; one += now.Ui - was.Ui;
            }
            Log.Write($"own: load, {what}: {Said(all / times, "0")} ms of the processor's time in 1.1 s (the interface {Said(one / times, "0")})");
        }

        foreach (var (how, level, glow, fps) in new[] { ("as it comes now", "off", false, 30), ("as it came before", "full", true, 0) })
            foreach (var (look, scene, blur) in new[] { ("plain", "", 0), ("aurora, plates blurred", "aurora", 40) })
            {
                (_settings.MotionLevel, _settings.Reactive, _settings.ShowShadow, _settings.CapsuleFps) = (level, glow, glow, fps);
                ApplyMotionLevel(); ApplyLook(); SyncBeat();
                _settings.Backdrop = scene; ApplyScene();
                SetLook("tiles.blur", blur.ToString()); AtelierRefresh(all: true);
                TabHome.IsChecked = true;
                _pinnedOpen = false;
                SetMode(Mode.Compact);
                await Task.Delay(3000);
                string who = how + ", " + look;
                await Rest(who + ", folded", 8000);
                _pinnedOpen = true;
                await Once(who + ", opens and folds", 6, i => i % 2 == 0 ? Expand : () => SetMode(Mode.Compact));
                Expand();
                await Once(who + ", changes its page", 8, i => () => (i % 4 == 0 ? TabCalendar : i % 4 == 1 ? TabFun : i % 4 == 2 ? TabSystem : TabHome).IsChecked = true);
                foreach (var tab in new[] { TabHome, TabFun, TabCalendar, TabSystem, TabSettings })
                {
                    tab.IsChecked = true;
                    await Task.Delay(1800);
                    await Rest($"{who}, {tab.Name[3..]}", 5000);
                }
                TabHome.IsChecked = true;
                await Task.Delay(500);
                _pinnedOpen = false;
                SetMode(Mode.Compact);
                await Task.Delay(1000);
            }
        me.Refresh();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Log.Write($"own: load, at the end: {me.PrivateMemorySize64 / 1048576} MB, of it managed {GC.GetTotalMemory(true) / 1048576} MB");
        check("measured", true);
    }
}
#endif
