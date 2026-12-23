#if DEBUG   // a check with a real mouse: not in the release build
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; tabs": does every click on a tab choose it, and what holds the island up meanwhile? The mouse is
/// moved and pressed for real, at a person's pace; as the program comes, with a look on, and with Home full of widgets.
/// </summary>
public partial class MainWindow
{
    private void PressMouse(bool down) => mouse_event(down ? 0x0002u : 0x0004u, 0, 0, 0, IntPtr.Zero);

    /// <summary>The cursor goes there in a few steps, as a hand would.</summary>
    private static async Task GlideTo(Point to, int ms)
    {
        Native.GetCursorPos(out var from);
        int steps = Math.Max(1, ms / 15);
        for (int i = 1; i <= steps; i++)
        {
            double k = 1 - Math.Pow(1 - i / (double)steps, 2);
            Native.SetCursorPos((int)Math.Round(from.X + (to.X - from.X) * k), (int)Math.Round(from.Y + (to.Y - from.Y) * k));
            await Task.Delay(15);
        }
    }

    private static Point MiddleOf(FrameworkElement el) => el.PointToScreen(new Point(el.ActualWidth / 2, el.ActualHeight / 2));

    private async Task OwnTabsAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;   // Atoll chooses light graphics itself where there is no card
        ApplyGlass();
        var fake = _fakeCursor;
        _fakeCursor = null;
        _pinnedOpen = false;
        NoClickOutside = false;
        Island.IsHitTestVisible = true;
        SetMode(Mode.Compact);
        await Task.Delay(2500);

        var setups = new (string Name, Action Set)[]
        {
            ("plain", () => { }),
            ("a look: the dungeon", () => PutOnLook(GameLooks.First(l => l.Id == "dungeon"))),
            ("a look: the wood", () => PutOnLook(GameLooks.First(l => l.Id == "wood"))),
        };
        foreach (var (name, set) in setups)
        {
            set();
            await Task.Delay(2500);
            await ClickThroughTabs(name, check);
            _pinnedOpen = false;
            SetMode(Mode.Compact);
            await Task.Delay(900);
        }
        TakeLookOff();
        Native.SetCursorPos(60, 900);
        Island.IsHitTestVisible = false;
        _fakeCursor = fake;
    }

    private async Task ClickThroughTabs(string name, Action<string, bool> check)
    {
        // how long a press would wait: an empty piece of work of the mouse's own urgency, asked for all the time from outside
        double worst = 0; long asked = 0, late = 0; bool go = true;
        var asking = Task.Run(async () =>
        {
            while (go)
            {
                long at = Stopwatch.GetTimestamp();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Input);
                double ms = (Stopwatch.GetTimestamp() - at) * 1000.0 / Stopwatch.Frequency;
                asked++;
                if (ms > 60) late++;
                worst = Math.Max(worst, ms);
                await Task.Delay(12);
            }
        });
        TabHome.IsChecked = true;
        await GlideTo(MiddleOf(Island), 200);
        await Task.Delay(300);
        var watch = new PerfWatch(Dispatcher);
        PressMouse(true); await Task.Delay(60); PressMouse(false);
        await Task.Delay(900);
        check($"{name}: a click opens it", _mode == Mode.Expanded);
        int done = 0, all = 0;
        var missed = new List<string>();
        var tabs = PageTabs.Where(t => t != TabChat).ToArray();
        var waits = new List<double>();
        for (int i = 0; i < tabs.Length * 2; i++)
        {
            var tab = tabs[(i * 5 + 3) % tabs.Length];
            if (tab.IsChecked == true || _mode != Mode.Expanded) { if (_mode != Mode.Expanded) { missed.Add("it folded"); break; } continue; }
            all++;
            await GlideTo(MiddleOf(tab), 170);   // where it is as the hand sets out…
            await Task.Delay(40);
            Native.SetCursorPos((int)MiddleOf(tab).X, (int)MiddleOf(tab).Y);   // …and where it has come to
            var clock = Stopwatch.StartNew();
            double chosen = -1;
            void Took(object s, RoutedEventArgs e) => chosen = clock.Elapsed.TotalMilliseconds;
            tab.Checked += Took;
            PressMouse(true);
            await Task.Delay(55);
            // a hand is seldom quite still
            if (i % 4 == 1) { Native.GetCursorPos(out var p); Native.SetCursorPos(p.X + (i % 8 == 1 ? 6 : -12), p.Y + 2); await Task.Delay(20); }
            PressMouse(false);
            await Task.Delay(i % 3 == 0 ? 140 : 420);
            tab.Checked -= Took;
            if (tab.IsChecked == true) { done++; waits.Add(chosen); }
            else missed.Add($"{tab.Name} (icons {_iconsShown}, strip takes presses {TabStrip.IsHitTestVisible}, held by {Mouse.Captured?.GetType().Name ?? "nobody"}, under it {(Mouse.DirectlyOver as FrameworkElement)?.Name ?? Mouse.DirectlyOver?.GetType().Name ?? "nothing"}, mode {_mode})");
        }
        await Task.Delay(700);
        watch.Dispose();
        go = false;
        await asking;
        check($"{name}: {done} of {all} clicks chose their tab{(missed.Count > 0 ? ": " + string.Join("; ", missed.Take(4)) : "")}", done == all && all > 0);
        waits.Sort();
        Log.Write($"own: tabs, {name}: from the press to the tab {(waits.Count > 0 ? waits[waits.Count / 2] : -1):0} ms usually, {(waits.Count > 0 ? waits[^1] : -1):0} at worst; a press would have waited {worst:0} ms at worst, over 60 ms {late} times of {asked}");
        Log.Write($"own: tabs, {name}: {watch.Report()}");
    }
}
#endif
