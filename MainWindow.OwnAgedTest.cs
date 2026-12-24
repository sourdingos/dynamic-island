#if DEBUG   // a check of long use: not in the release build
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; aged": is the program slower, or larger, after it has been used for long? Everything of ours is done over and over,
/// and what each leaves behind is measured; opening and folding are timed at the beginning and at the end.
/// </summary>
public partial class MainWindow
{
    /// <param name="only">"aged"; or "aged-looks", "aged-tabs"…: that kind alone, four times over: does it go on growing?</param>
    private async Task OwnAgedAsync(string folder, Action<string, bool> check, string only = "aged")
    {
        _settings.LiteGraphics = false;
        ApplyGlass();
        FillShelves(folder, 40, 25);
        _settings.HomeWidgets = new() { ["games"] = "M", ["manga"] = "M", ["gameshelf"] = "M", ["gameone"] = "M", ["system"] = "M", ["todo"] = "M" };
        _settings.HomePlaces.Clear(); _settings.TileOrder.Remove(HomeKey);
        BuildHome();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(6000);
        using var me = Process.GetCurrentProcess();

        async Task<(double Mb, int Handles, int Gdi, int User)> Held()
        {
            await Task.Delay(1200);
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            me.Refresh();
            return (GC.GetTotalMemory(true) / 1048576.0, me.HandleCount, (int)Native.GetGuiResources(me.Handle, 0), (int)Native.GetGuiResources(me.Handle, 1));
        }
        // how long the island is on its way, and what it takes at rest
        async Task<(double Opens, double Folds, double Cpu)> Pace()
        {
            async Task<double> Way(Action go)
            {
                long from = Stopwatch.GetTimestamp();
                go();
                await Task.Delay(30);
                while (!(_w.IsSettled && _h.IsSettled) && Stopwatch.GetElapsedTime(from).TotalSeconds < 6) await Task.Delay(8);
                return Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            }
            var opens = new List<double>(); var folds = new List<double>();
            for (int i = 0; i < 5; i++)
            {
                _pinnedOpen = true;
                opens.Add(await Way(Expand)); await Task.Delay(300);
                _pinnedOpen = false;
                folds.Add(await Way(() => SetMode(Mode.Compact))); await Task.Delay(300);
            }
            await Task.Delay(2500);
            me.Refresh();
            var cpu = me.TotalProcessorTime; long at = Stopwatch.GetTimestamp();
            await Task.Delay(5000);
            me.Refresh();
            return (opens.Order().ElementAt(2), folds.Order().ElementAt(2), (me.TotalProcessorTime - cpu).TotalSeconds / Stopwatch.GetElapsedTime(at).TotalSeconds * 100);
        }
        void Open() { _pinnedOpen = true; if (_mode != Mode.Expanded) Expand(); }

        var fresh = await Pace();
        Log.Write($"own: aged: fresh: opens in {fresh.Opens:0} ms, folds in {fresh.Folds:0} ms, at rest {fresh.Cpu:0.0} % of a core");
        var kinds = new (string Name, int Times, Func<int, Task> Once)[]
        {
            ("openings", 40, async i => { Open(); await Task.Delay(140); _pinnedOpen = false; SetMode(Mode.Compact); await Task.Delay(140); }),
            // (the scene's small pictures and the glass's: what is made as the size changes goes again)
            ("openings on the northern lights", 40, async i => { if (_settings.Backdrop != "aurora") { _settings.Backdrop = "aurora"; ApplyScene(); SetLook("tiles.blur", "40"); AtelierRefresh(all: true); } Open(); await Task.Delay(140); _pinnedOpen = false; SetMode(Mode.Compact); await Task.Delay(140); }),
            ("openings of a glass island", 40, async i => { if (!_settings.Glass) { _settings.Backdrop = ""; ApplyScene(); _frostTestBackdrop = (w, h) => { var px = new byte[w * h * 4]; Random.Shared.NextBytes(px); return px; }; _settings.Glass = true; ApplyGlass(); } Open(); await Task.Delay(140); _pinnedOpen = false; SetMode(Mode.Compact); await Task.Delay(140); }),
            ("tabs", 60, async i => { Open(); var t = PageTabs.Where(t => t != TabChat && t != TabMusic).ToArray(); t[i % t.Length].IsChecked = true; await Task.Delay(120); }),
            ("Home made anew", 40, async i => { Open(); TabHome.IsChecked = true; BuildHome(); foreach (var w in _homeWidgets.Keys.ToList()) RemakeHomeWidget(w); await Task.Delay(60); }),
            ("tiles sized", 30, async i => { Open(); TabHome.IsChecked = true; EditHome(true); ReshapeHome("w:gameshelf", (4 + i % 4, 2 + i % 2)); await Task.Delay(40); UndoHome(); EditHome(false); await Task.Delay(30); }),
            ("cards of games", 40, async i => { Open(); OpenFun("games", Games.Games[i % Games.Games.Count].Id); await Task.Delay(50); GoFun(""); await Task.Delay(50); }),
            ("cards of manga", 40, async i => { Open(); OpenFun("manga", Mangas.Titles[i % Mangas.Titles.Count].Id); await Task.Delay(50); GoFun(""); await Task.Delay(50); }),
            ("pictures to share", 12, async i => { Open(); OpenFun(i % 2 == 0 ? "games" : "manga"); _shared = null; GoFun("share"); for (int k = 0; k < 60 && _shared == null; k++) await Task.Delay(30); GoFun(""); }),
            ("looks", 15, async i => { TabHome.IsChecked = true; PutOnLook(GameLooks[i % GameLooks.Length]); await Task.Delay(250); TakeLookOff(); await Task.Delay(100); }),
            ("circles", 30, async i => { _pinnedOpen = false; SetMode(Mode.Compact); _settings.Parts.Left = [new MiniPart { Id = "cpu" }, new MiniPart { Id = "volume" }]; _settings.Parts.Right = [new MiniPart { Id = "timer" }, new MiniPart { Id = "shutdown" }]; BuildMinis(); await Task.Delay(90); _settings.Parts.Left = []; _settings.Parts.Right = []; BuildMinis(); await Task.Delay(60); }),
        };
        if (only.Length > 5)
        {
            var (name, times, once) = kinds.First(k => k.Name == only[5..]);
            for (int i = 0; i < 6; i++) await once(i);
            var was = await Held();
            var row = new List<string> { $"{was.Gdi}/{was.User}/{was.Handles}/{was.Mb:0.0}" };
            for (int round = 0; round < 4; round++)
            {
                for (int i = 0; i < times; i++) await once(i);
                var now = await Held();
                row.Add($"{now.Gdi}/{now.User}/{now.Handles}/{now.Mb:0.0}");
            }
            Log.Write($"own: aged: {name}, {times} at a time, GDI/USER/handles/MB: {string.Join(" → ", row)}");
            return;
        }
        foreach (var (name, times, once) in kinds)
        {
            if (name == "tabs") { _settings.Glass = false; _frostTestBackdrop = null; SetLook("tiles.blur", "0"); ApplyGlass(); }
            for (int i = 0; i < Math.Max(6, times / 4); i++) await once(i);
            var a = await Held();
            var took = Stopwatch.StartNew();
            for (int i = 0; i < times; i++) await once(i);
            took.Stop();
            var b = await Held();
            check($"aged: {times} × {name}: memory {a.Mb:0.0} → {b.Mb:0.0} MB, handles {a.Handles} → {b.Handles}, GDI {a.Gdi} → {b.Gdi}, USER {a.User} → {b.User} ({took.ElapsedMilliseconds / times} ms each)", b.Mb - a.Mb <= 6 && b.Handles - a.Handles <= 25 && b.Gdi - a.Gdi <= 8 && b.User - a.User <= 8);
        }
        TabHome.IsChecked = true;
        _pinnedOpen = false; SetMode(Mode.Compact);
        await Task.Delay(3000);
        var old = await Pace();
        check($"aged: opens in {fresh.Opens:0} → {old.Opens:0} ms, folds in {fresh.Folds:0} → {old.Folds:0} ms, at rest {fresh.Cpu:0.0} → {old.Cpu:0.0} % of a core", old.Opens < fresh.Opens * 1.35 + 60 && old.Folds < fresh.Folds * 1.35 + 60 && old.Cpu < fresh.Cpu + 3);
    }
}
#endif
