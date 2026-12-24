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

    /// <summary>
    /// "leaves": the mouse for real, on a widget at the bottom of Home. The page it opens may end above the cursor: the island
    /// must stay open, let the cursor come back to it, and fold when the cursor goes away.
    /// </summary>
    private async Task OwnLeavesAsync(string folder, Action<string, bool> check)
    {
        var fake = _fakeCursor;
        _fakeCursor = null;
        _pinnedOpen = false;
        NoClickOutside = false;
        Island.IsHitTestVisible = true;
        _games = new GameShelf(System.IO.Path.Combine(folder, "leave-games.json"));
        // (it must fit a screen 768 high: nothing but these)
        _settings.HomeActions = _settings.HomeMusic = _settings.HomeWeather = _settings.HomeApps = false;
        _settings.HomeWidgets = new() { ["month"] = "L", ["todo"] = "L", ["games"] = "M" };
        _settings.HomePlaces.Clear(); _settings.TileOrder[HomeKey] = ["ActionsGrid", "HomeMusic", "HomeWeather", "HomeApps", "w:month", "w:todo", "w:games"];
        BuildHome();
        async Task Home()
        {
            TabHome.IsChecked = true;
            Expand();
            await GlideTo(MiddleOf(Island) with { Y = 40 }, 100);
            await Task.Delay(1200);
            if (_mode != Mode.Expanded) { Expand(); await Task.Delay(900); }
        }
        var tile = () => (FrameworkElement)_homeWidgets["games"].Tile;
        foreach (var (what, to) in new (string, Func<Point, Point>?)[] { ("the hand stays", null), ("it goes on trembling", p => p with { X = p.X + 9, Y = p.Y + 4 }), ("it comes up to the page", p => p with { Y = 150 }), ("it goes away", p => p with { Y = p.Y + 260 }) })
        {
            await Home();
            var at = MiddleOf(tile()) + new Vector(0, tile().ActualHeight * 0.3);
            await GlideTo(at, 200);
            await Task.Delay(150);
            double high = Island.ActualHeight;
            PressMouse(true); await Task.Delay(70); PressMouse(false);
            await Task.Delay(60);
            Keyboard.ClearFocus();   // (Wine gives a clicked window the keyboard, Windows doesn't: an island with the keyboard never folds)
            await Task.Delay(120);
            if (to != null) await GlideTo(to(at), 420);
            await Task.Delay(1700);
            bool open = _mode == Mode.Expanded;
            check($"a click low on Home ({at.Y:0} px down; the island {high:0} → {Island.ActualHeight:0} px), {what}: {_mode}, {(TabFun.IsChecked == true ? "its page" : "another page")}", TabFun.IsChecked == true && open == (what != "it goes away"));
        }
        // a row of the widget opens the game's card, and nothing keeps the island open after that
        _games.Games.Add(new Game { Name = "Лунный дозор", Exe = @"C:\demo\g.exe", Before = 400, Last = DateTime.Now });
        await Home();
        TickHome();
        await Task.Delay(300);
        var name = FindAll<System.Windows.Controls.TextBlock>(tile()).First(t => t.Text == "Лунный дозор");
        await GlideTo(MiddleOf(name), 200);
        await Task.Delay(150);
        PressMouse(true); await Task.Delay(70); PressMouse(false);
        await Task.Delay(900);
        Keyboard.ClearFocus();
        bool card = _mode == Mode.Expanded && TabFun.IsChecked == true && _funView == _games.Games[0].Id;
        await GlideTo(new Point(40, 740), 400);
        await Task.Delay(1500);
        _settings.HomeActions = _settings.HomeMusic = _settings.HomeWeather = _settings.HomeApps = true;
        check($"a click on a game's row: its card is open ({card}); the pointer gone, the island folds ({_mode})", card && _mode == Mode.Compact);
        SetMode(Mode.Compact);
        Native.SetCursorPos(60, 900);
        Island.IsHitTestVisible = false;
        _fakeCursor = fake;
    }

    /// <summary>A shelf of games and one of manga like somebody's who has used the program for a while, half of the games with covers.</summary>
    private void FillShelves(string folder, int games, int titles)
    {
        var home = System.IO.Path.Combine(folder, "busy-data");
        System.IO.Directory.CreateDirectory(home);
        CoverArt.Folder = System.IO.Path.Combine(home, "covers");
        string Cover(int n) { var f = System.IO.Path.Combine(home, $"cover{n}.png"); if (!System.IO.File.Exists(f)) System.IO.File.WriteAllBytes(f, MadeUpCover(n)); return f; }
        _games = new GameShelf(System.IO.Path.Combine(home, "games.json"));
        _mangas = new MangaShelf(System.IO.Path.Combine(home, "manga.json"));
        var rnd = new Random(4);
        string[] first = ["Лунный", "Стальной", "Забытый", "Последний", "Синий", "Тихий", "Грозовой"], second = ["Дозор", "Архипелаг", "Рассвет", "Рубеж", "Сад", "Город", "Караван"];
        for (int i = 0; i < games; i++)
        {
            var g = new Game { Name = $"{first[i % 7]} {second[i / 7 % 7]}{(i >= 49 ? " " + (i / 49 + 1) : "")}", Shop = i % 3 == 0 ? "steam" : i % 3 == 1 ? "epic" : "", Exe = $@"C:\demo\g{i}.exe", State = GameShelf.States[i % 4], Loved = i % 6 == 0, Cover = i % 2 == 0 ? Cover(i % 12) : "", Before = rnd.Next(4000), Last = DateTime.Now.AddHours(-i * 9) };
            for (int d = 0; d < 20; d++) if (rnd.Next(4) == 0) g.Days[GameShelf.KeyOf(DateTime.Today.AddDays(-d))] = rnd.Next(600, 9000);
            _games.Games.Add(g);
        }
        for (int i = 0; i < titles; i++)
            _mangas.Titles.Add(new Manga { Name = $"{second[i % 7]} и {first[i / 7 % 7].ToLowerInvariant()} ветер", State = MangaShelf.States[i % 4], Read = rnd.Next(1, 200), Cover = Cover(20 + i % 9), Starred = i % 5 == 0, Loved = i % 7 == 0, News = [new MangaNews { Source = "MangaDex", Chapter = rnd.Next(1, 230), Language = "en", At = DateTime.Now }] });
    }

    /// <summary>"busy": Home full of widgets, the shelves full, a look on: what the island does at rest, opening and going through its tabs.</summary>
    private async Task OwnBusyAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        ApplyGlass();
        FillShelves(folder, 70, 45);
        _settings.HomeWidgets.Clear();
        foreach (var (id, shape) in new[] { ("games", "M"), ("manga", "M"), ("clock", "S"), ("system", "M"), ("weather", "S"), ("todo", "M"), ("calendar", "S") }) _settings.HomeWidgets[id] = shape;
        BuildHome();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(9000);   // the pages made ahead are done by then
        async Task Step(string what, int ms, Action? act = null)
        {
            var w = new PerfWatch(Dispatcher, frames: act != null);
            act?.Invoke();
            await Task.Delay(ms);
            w.Dispose();
            Log.Write($"own: busy, {what}: {w.Report()}");
        }
        foreach (var (name, set) in new (string, Action)[] { ("nothing on", () => { }), ("the dungeon on", () => PutOnLook(GameLooks.First(l => l.Id == "dungeon"))) })
        {
            set();
            await Task.Delay(3000);
            await Step(name + ", folded at rest", 6000);
            _pinnedOpen = true;
            for (int i = 1; i <= 2; i++)
            {
                TabHome.IsChecked = true;
                await Step($"{name}, opens, time {i}", 1500, Expand);
                await Step($"{name}, folds, time {i}", 1300, () => SetMode(Mode.Compact));
            }
            Expand();
            await Task.Delay(1500);
            foreach (int round in new[] { 1, 2 })
            {
                var w = new PerfWatch(Dispatcher);
                foreach (var t in PageTabs.Where(t => t != TabChat))
                {
                    var one = new PerfWatch(Dispatcher);
                    t.IsChecked = true;
                    await Task.Delay(900);
                    one.Dispose();
                    if (one.Long.Any(l => l.Ms > 14)) Log.Write($"own: busy, {name}, round {round}, {t.Name}: {one.Report()}");
                }
                w.Dispose();
                Log.Write($"own: busy, {name}, all the tabs, round {round}: {w.Report()}");
            }
            TabHome.IsChecked = true;
            await Task.Delay(1500);
            await Step(name + ", Home open at rest", 6000);
            TabFun.IsChecked = true;
            await Task.Delay(1500);
            await Step(name + ", games open at rest", 6000);
            ResetCosts();
            await Task.Delay(6000);
            Log.Write($"own: busy, {name}, by name: " + TopCosts(_costs, Stopwatch.GetTimestamp() - _costsFrom, 0).Replace(Environment.NewLine, " | "));
            SetMode(Mode.Compact);
            _pinnedOpen = false;
        }
        TakeLookOff();
        check("measured", true);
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
            for (int more = 0; more < 1200 && tab.IsChecked != true; more += 40) await Task.Delay(40);   // late is not lost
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
