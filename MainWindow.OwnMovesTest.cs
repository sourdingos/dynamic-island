#if DEBUG   // a measurement: not in the release build
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; moves": how the island gets from one size to another, frame by frame: how long it takes to set out, how even
/// the frames come, whether it changes its mind on the way (a page that turns out taller than it was measured), what the island's thread
/// does meanwhile and how long the way is.
/// </summary>
public partial class MainWindow
{
    private sealed record Way(string What, double Starts, double Ends, int Frames, double Worst, int Late, int Turns, double Turned, double Work, string Told);

    private readonly List<Way> _ways = [];

    /// <summary>MOVES=glass: only the looks with this in their name.</summary>
    private static string? MovesOnly => Environment.GetEnvironmentVariable("MOVES");

    /// <summary>Does it, and watches the island till it has been still for a moment.</summary>
    private async Task<Way> WatchWay(string what, Action go, int atMost = 2200)
    {
        var clock = Stopwatch.StartNew();
        var seen = new List<(double T, double W, double H, double Tw, double Th)>();
        TimeSpan last = TimeSpan.Zero;
        double w0 = Island.Width, h0 = Island.Height, tw = _w.Target, th = _h.Target;
        void Frame(object? s, EventArgs e)
        {
            var at = ((RenderingEventArgs)e).RenderingTime;
            if (at == last) return;
            last = at;
            seen.Add((clock.Elapsed.TotalMilliseconds, Island.Width, Island.Height, _w.Target, _h.Target));
        }
        CompositionTarget.Rendering += Frame;
        var watch = new PerfWatch(Dispatcher, frames: false);
        go();
        double asked = clock.Elapsed.TotalMilliseconds;   // what had to be done before anything could move
        bool kept = ExpandedView.CacheMode != null;       // laid out for its goal, once
        double still = 0;
        while (clock.ElapsedMilliseconds < atMost)
        {
            await Task.Delay(30);
            if (_w.IsSettled && _h.IsSettled) { if (still == 0) still = clock.Elapsed.TotalMilliseconds; if (clock.Elapsed.TotalMilliseconds - still > 420) break; } else still = 0;
        }
        CompositionTarget.Rendering -= Frame;
        var all = watch.Report();
        watch.Dispose();

        var moving = seen.Where((f, i) => i > 0 && (Math.Abs(f.W - seen[i - 1].W) > 0.05 || Math.Abs(f.H - seen[i - 1].H) > 0.05)).ToList();
        double starts = moving.Count > 0 ? moving[0].T : 0, ends = moving.Count > 0 ? moving[^1].T : 0;
        var gaps = seen.Zip(seen.Skip(1), (a, b) => (At: b.T, Ms: b.T - a.T)).Where(g => g.At >= starts && g.At <= ends).ToList();
        double usual = gaps.Count > 0 ? gaps.Select(g => g.Ms).Order().ElementAt(gaps.Count / 2) : 0;
        // when nine tenths of the way are done, and when nothing but two pixels is left of it
        double Left((double T, double W, double H, double Tw, double Th) f) => Math.Max(Math.Abs(f.W - f.Tw), Math.Abs(f.H - f.Th));
        double most = Math.Max(Math.Abs(w0 - Island.Width), Math.Abs(h0 - Island.Height));
        double Till(double left) => seen.Where(f => f.T >= starts && Left(f) <= left).Select(f => f.T).FirstOrDefault();
        // the goal moved after it had set out
        int turns = 0; double turned = 0;
        (double W, double H) goal = seen.Count > 0 ? (seen[0].Tw, seen[0].Th) : (0, 0);
        var told = new StringBuilder();
        foreach (var f in seen)
        {
            if (Math.Abs(f.Tw - goal.W) < 0.6 && Math.Abs(f.Th - goal.H) < 0.6) continue;
            if (f.T > starts + 20) { turns++; turned += Math.Abs(f.Tw - goal.W) + Math.Abs(f.Th - goal.H); told.Append($" {f.T:0} ms: {goal.W:0}×{goal.H:0}→{f.Tw:0}×{f.Th:0};"); }
            goal = (f.Tw, f.Th);
        }
        var way = new Way(what, starts, ends, moving.Count, gaps.Count > 0 ? gaps.Max(g => g.Ms) : 0, gaps.Count(g => g.Ms > usual * 1.6), turns, turned, watch.Long.Count > 0 ? watch.Long.Max(l => l.Ms) : 0, told.ToString());
        _ways.Add(way);
        Log.Write($"own: moves, {what}: {w0:0}×{h0:0} → {Island.Width:0}×{Island.Height:0}; asked in {asked:0} ms, sets out at {starts:0}, 90 % at {Till(most / 10):0}, all but 2 px at {Till(2):0}, there at {ends:0}; {moving.Count} frames of {usual:0.0} ms, the longest {string.Join(", ", gaps.OrderByDescending(g => g.Ms).Take(3).Select(g => $"{g.Ms:0} at {g.At:0}"))}, late {way.Late}; changed its mind {turns} times{told}; longest work {string.Join(", ", watch.Long.OrderByDescending(l => l.Ms).Take(3).Select(l => $"{l.Ms:0} {l.Name}"))}{(kept ? "" : "; the open view is laid out anew all the way")}{(way.Worst > 120 ? " | " + all : "")}");
        return way;
    }

    /// <summary>The ready shadow against the exact one: the same, where it can be seen.</summary>
    private async Task SameShadowAsync(string folder, Action<string, bool> check)
    {
        // made while nobody asks for them: soon after the start, and as the shadow takes the colour of a song's cover
        bool Ready() => Views.SoftShadow.Made(ShadowLook(RestRadius(600))) && Views.SoftShadow.Made(ShadowLook(RestRadius(CompactHeight)));
        var lite = _settings.LiteGraphics;
        _settings.LiteGraphics = false;
        var (shadow, reactive) = (_settings.ShowShadow, _settings.Reactive);
        _settings.ShowShadow = _settings.Reactive = true;   // (off as the program comes)
        ApplyLook();
        SetMode(Mode.Compact);
        ShadowsAhead();
        for (int i = 0; i < 120 && !Ready(); i++) await Task.Delay(100);
        check($"folded, a while after the start: the shadow of the open island is ready ({IslandShadow.Color})", Ready());
        PlayMade("Кукушка", "Кино", "ru.yandex.desktop.music");
        await Task.Delay(4000);
        check($"a song plays, the shadow has its colour ({IslandShadow.Color}): that is ready too, before the island opens", IslandShadow.Color != Colors.Black && Ready());
        PlayMade("", "", "");
        await Task.Delay(3000);
        _settings.LiteGraphics = lite;
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        Expand();
        ShadowsAhead();
        await Task.Delay(3500);
        byte[] Drawn(string name)
        {
            const int by = 60;
            int w = (int)Island.ActualWidth + 2 * by, h = (int)Island.ActualHeight + 2 * by;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                dc.DrawRectangle(new VisualBrush(ShadowHost) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, Viewbox = new Rect(VisualTreeHelper.GetOffset(ShadowHost).X - by, VisualTreeHelper.GetOffset(ShadowHost).Y - by, w, h), ViewboxUnits = BrushMappingMode.Absolute }, null, new Rect(0, 0, w, h));
            }
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var fs = System.IO.File.Create(System.IO.Path.Combine(folder, name + ".png"))) enc.Save(fs);
            var px = new byte[w * h * 4];
            bmp.CopyPixels(px, w * 4, 0);
            return px;
        }
        foreach (bool dark in new[] { true, false })
        {
            if (_settings.DarkTheme != dark) ToggleTheme();
            ShadowsAhead();
            await Task.Delay(2500);
            UpdateShape(false);
            await Task.Delay(200);
            bool soft = ShadowCut.Visibility == Visibility.Visible;
            var ready = Drawn($"shadow-ready-{(dark ? "dark" : "light")}");
            _shadowColoursTill = long.MaxValue; UpdateShape(false);
            await Task.Delay(200);
            var exact = Drawn($"shadow-exact-{(dark ? "dark" : "light")}");
            _shadowColoursTill = 0; UpdateShape(false);
            // outside the outline only: the exact one is cut along it
            int wide = (int)Island.ActualWidth + 120, worst = 0; long sum = 0, n = 0; (int X, int Y) at = default;
            double r = RestRadius(Island.ActualHeight), hw = Island.ActualWidth / 2, hh = Island.ActualHeight / 2;
            for (int y = 0; y * wide * 4 < ready.Length; y++)
                for (int x = 0; x < wide; x++)
                {
                    double qx = Math.Abs(x + 0.5 - 60 - hw) - hw + r, qy = Math.Abs(y + 0.5 - 60 - hh) - hh + r;
                    if (Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - r < 4) continue;   // inside, or on the very rim
                    int i = (y * wide + x) * 4, d = Math.Abs(ready[i] - exact[i]);
                    sum += d; n++;
                    if (d > worst) { worst = d; at = (x - 60, y - 60); }
                }
            check($"the ready shadow is the exact one's double, {(dark ? "dark" : "light")} (shown: {soft}; off by {(double)sum / n:0.00} of 255 on average, {worst} at worst, at {at.X},{at.Y} of {Island.ActualWidth:0}×{Island.ActualHeight:0})", soft && worst <= 10 && (double)sum / n < 1.5);
        }
        if (!_settings.DarkTheme) ToggleTheme();
        (_settings.ShowShadow, _settings.Reactive) = (shadow, reactive);
        ApplyLook();
        await Task.Delay(400);
        check($"the shadow switched {(shadow ? "on" : "off")} is {(shadow ? "there" : "not there")}", (ShadowCut.Visibility == Visibility.Visible || ShadowKept.Visibility == Visibility.Visible) == shadow);
    }

    private async Task OwnMovesAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        Services.Motion.TestSystemReduced = false;   // a server's Windows asks for no motion
        ApplyGlass();
        FillShelves(folder, 40, 25);
        _settings.HomeWidgets.Clear();
        foreach (var (id, shape) in new[] { ("games", "M"), ("manga", "M"), ("system", "M"), ("todo", "M"), ("calendar", "S") }) _settings.HomeWidgets[id] = shape;
        BuildHome();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(9000);   // the pages made ahead are done by then
        void Aurora(bool on) { _settings.Backdrop = on ? "aurora" : ""; ApplyScene(); SetLook("tiles.blur", on ? "40" : ""); AtelierRefresh(all: true); }
        void Glass(bool on) { _frostTestBackdrop = on ? (w, h) => Stripes(w, h, light: true) : null; (_settings.Glass, _settings.GlassTint) = (on, on ? 45 : 60); ApplyGlass(); }
        // without motion, as it comes since own.9, and with all of it
        foreach (var (name, level, set) in new (string, string, Action)[]
        {
            ("still, plain", "off", () => { }), ("still, glass", "off", () => Glass(true)),
            ("still, glass and the plates blurred", "off", () => SetLook("tiles.blur", "40")),
            ("still, aurora and the plates blurred", "off", () => { Glass(false); Aurora(true); }),
            ("moving, plain", "full", () => Aurora(false)), ("moving, the dungeon on", "full", () => PutOnLook(GameLooks.First(l => l.Id == "dungeon"))),
        })
        {
            if (MovesOnly is { Length: > 0 } only && !name.Contains(only)) continue;
            (_settings.MotionLevel, _settings.Reactive, _settings.ShowShadow) = (level, level == "full", level == "full");
            ApplyMotionLevel(); ApplyLook();
            set();
            await Task.Delay(3000);
            _pinnedOpen = true;
            TabHome.IsChecked = true;
            for (int i = 1; i <= 3; i++)
            {
                await WatchWay($"{name}, opens, time {i}", Expand);
                await Task.Delay(500);
                await WatchWay($"{name}, folds, time {i}", () => SetMode(Mode.Compact));
                await Task.Delay(700);
            }
            Expand();
            await Task.Delay(1800);
            foreach (int round in new[] { 1, 2 }.Take(level == "off" ? 2 : 1))
                foreach (var t in PageTabs.Where(t => t != TabChat && t != TabMusic).Append(TabSettings).Append(TabHome))
                {
                    if (t.IsChecked == true) continue;
                    await WatchWay($"{name}, round {round}, {t.Name}", () => t.IsChecked = true);
                    await Task.Delay(500);
                }
            SetMode(Mode.Compact);
            _pinnedOpen = false;
            await Task.Delay(900);
        }
        TakeLookOff();
        foreach (var kind in new[] { "opens", "folds", "round 1", "round 2" })
            foreach (var look in _ways.Select(w => w.What[..w.What.LastIndexOf(", ", w.What.LastIndexOf(", ", StringComparison.Ordinal) - 1, StringComparison.Ordinal)]).Distinct().ToList())
            {
                var of = _ways.Where(w => w.What.StartsWith(look) && w.What.Contains(kind)).ToList();
                if (of.Count == 0) continue;
                Log.Write($"own: moves, sum, {look}, {kind}: sets out after {of.Average(w => w.Starts):0} ms (worst {of.Max(w => w.Starts):0}), there at {of.Average(w => w.Ends):0} ms, longest frame {of.Average(w => w.Worst):0} (worst {of.Max(w => w.Worst):0}), late frames {of.Sum(w => w.Late)}, changed its mind {of.Sum(w => w.Turns)} times by {of.Sum(w => w.Turned):0} px, longest work {of.Max(w => w.Work):0} ms");
            }
        check("measured", true);
    }
}
#endif
