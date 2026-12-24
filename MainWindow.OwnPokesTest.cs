#if DEBUG   // a check with a real mouse: not in the release build
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; pokes": does every click on the folded pill reach it, or does the window behind get some of them? A plain
/// window of another thread lies under the island and counts what it gets; the mouse is moved and pressed for real, from a thread of
/// its own (the island's may be busy), at a person's pace: a flight towards the pill, a short stop, a press.
/// </summary>
public partial class MainWindow
{
    private int _pokes = -1;   // counted instead of opening the island: PillClicked

    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
    [System.Runtime.InteropServices.DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

    /// <summary>The window behind: on its own thread, so it answers whatever the island does.</summary>
    private sealed class Behind : IDisposable
    {
        public volatile int Downs, Ups;
        private Window? _w;
        public Behind(double width, double height)
        {
            using var ready = new ManualResetEventSlim();
            var t = new Thread(() =>
            {
                _w = new Window
                {
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Left = 0, Top = 0, Width = width, Height = height,
                    Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x4A, 0x5E)), Title = "behind",
                };
                _w.PreviewMouseDown += (_, _) => { Downs++; _w.CaptureMouse(); };   // as programs do: the release is theirs too
                _w.PreviewMouseUp += (_, _) => { Ups++; _w.ReleaseMouseCapture(); };
                _w.Show();
                ready.Set();
                Dispatcher.Run();
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            ready.Wait(5000);
        }

        public void Dispose() => _w?.Dispatcher.BeginInvoke(() => { _w.Close(); Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); });
    }

    private async Task OwnPokesAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        ApplyGlass();
        var fake = _fakeCursor;
        _fakeCursor = null;
        _pinnedOpen = false;
        NoClickOutside = true;
        Island.IsHitTestVisible = true;
        _settings.ExpandOnHover = false;
        SetMode(Mode.Compact);
        using var behind = new Behind(SystemParameters.PrimaryScreenWidth, Math.Min(900, SystemParameters.PrimaryScreenHeight - 80));
        await Task.Delay(3000);
        var setups = new (string Name, Action Set, Action Off)[]
        {
            ("plain", () => { }, () => { }),
            ("a look: the dungeon", () => PutOnLook(GameLooks.First(l => l.Id == "dungeon")), TakeLookOff),
            ("a busy computer: the island's thread stops for 90 ms three times a second", () => _holdUp = 90, () => _holdUp = 0),
        };
        var held = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(330) };
        held.Tick += (_, _) => { if (_holdUp > 0) Thread.Sleep(_holdUp); };
        held.Start();
        foreach (var (name, set, off) in setups)
        {
            set();
            await Task.Delay(2500);
            await PokeAsync(name, behind, check);
            off();
            await Task.Delay(800);
        }
        held.Stop();
        Native.SetCursorPos(60, 900);
        Island.IsHitTestVisible = false;
        _pokes = -1;
        _fakeCursor = fake;
    }

    /// <summary>"capture": Settings → General: the island is in pictures of the screen, or it isn't (a real Windows only).</summary>
    private async Task OwnCaptureAsync(string folder, Action<string, bool> check)
    {
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        using var behind = new Behind(SystemParameters.PrimaryScreenWidth, 500);
        await Task.Delay(1200);
        Native.KeepTopmost(_hwnd);
        async Task<bool> Seen(string name)
        {
            await Task.Delay(900);
            var a = Island.PointToScreen(new Point(-40, -8)); var b = Island.PointToScreen(new Point(Island.ActualWidth + 40, Island.ActualHeight + 30));
            using var bmp = new System.Drawing.Bitmap((int)(b.X - a.X), (int)(b.Y - a.Y));
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen((int)a.X, Math.Max(0, (int)a.Y), 0, 0, bmp.Size);
            bmp.Save(System.IO.Path.Combine(folder, name + ".png"));
            int other = 0, all = 0;
            for (int x = 60; x < bmp.Width - 60; x += 3)
                for (int y = 14; y < 40; y += 3) { var p = bmp.GetPixel(x, y); all++; if (Math.Abs(p.R - 0x3A) + Math.Abs(p.G - 0x4A) + Math.Abs(p.B - 0x5E) > 40) other++; }
            return other > all / 2;
        }
        void Choose(bool shown)
        {
            CaptureSwitch.IsChecked = shown;
            CaptureSwitch.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        TabSettings.IsChecked = true;
        SetMode(Mode.Compact);
        RefreshSettingsPage();
        Choose(false);
        bool hidden = await Seen("capture-off");
        Choose(true);
        bool shown = await Seen("capture-on");
        check($"off, a picture of the screen has the window behind in the island's place ({!hidden}); on, the island is in it ({shown}); kept in the settings ({_settings.CaptureHidden})", !hidden && shown && _settings.CaptureHidden == false);
        TabHome.IsChecked = true;
    }

    private int _holdUp;

    /// <summary>Where on the pill, and how long after coming there the press: every place many times.</summary>
    private async Task PokeAsync(string name, Behind behind, Action<string, bool> check)
    {
        _pokes = 0;
        Native.SetCursorPos(300, 700);
        await Task.Delay(700);
        var tl = Island.PointToScreen(new Point(0, 0));
        var br = Island.PointToScreen(new Point(Island.ActualWidth, Island.ActualHeight));
        double w = br.X - tl.X, h = br.Y - tl.Y;
        var places = new (string Name, int Times, Func<Random, Point> At)[]
        {
            ("the middle", 24, r => new(tl.X + w * (0.2 + 0.6 * r.NextDouble()), tl.Y + h * (0.25 + 0.5 * r.NextDouble()))),
            ("its ends", 20, r => new(r.Next(2) == 0 ? tl.X + 3 + 8 * r.NextDouble() : br.X - 3 - 8 * r.NextDouble(), tl.Y + h * (0.42 + 0.16 * r.NextDouble()))),
            ("the lower edge", 20, r => new(tl.X + w * (0.2 + 0.6 * r.NextDouble()), br.Y - 1 - 2 * r.NextDouble())),
            ("the edge of the screen above it", 16, r => new(tl.X + w * (0.2 + 0.6 * r.NextDouble()), Math.Max(0, tl.Y - 8) + (tl.Y > 1 ? 5 * r.NextDouble() : 0))),
        };
        var rnd = new Random(11);
        foreach (var (where, times, at) in places)
        {
            int got = 0, whole = 0, onlyUp = 0, none = 0, twice = 0;
            var lost = new List<string>();
            for (int i = 0; i < times; i++)
            {
                int stop = new[] { 5, 25, 60, 120, 200 }[i % 5];
                var to = at(rnd);
                var from = new Point(tl.X + w / 2 + (rnd.NextDouble() - 0.5) * 900, 220 + rnd.NextDouble() * 330);
                int before = _pokes, downs = behind.Downs, ups = behind.Ups;
                await Task.Run(() => Poke(from, to, 130 + rnd.Next(150), stop, 45 + rnd.Next(50)));
                await Task.Delay(170);
                for (int k = 0; k < 10 && _pokes == before && behind.Ups == ups; k++) await Task.Delay(30);   // late is not lost
                int mine = _pokes - before, down = behind.Downs - downs, up = behind.Ups - ups;
                if (mine == 1 && down == 0 && up == 0) got++;
                else
                {
                    if (mine > 1) twice++; else if (down > 0) whole++; else if (up > 0) onlyUp++; else none++;
                    lost.Add($"{to.X - tl.X:0}×{to.Y - tl.Y:0} after {stop} ms");
                }
                Native.SetCursorPos(300, 700);
                await Task.Delay(260);
            }
            string told = got == times ? "" : $": the whole click went to the window behind {whole}, only the release {onlyUp}, nobody got it {none}, twice {twice} ({string.Join("; ", lost.Take(6))})";
            check($"{name}: {where} ({w:0}×{h:0}): {got} of {times} clicks reached the pill{told}", got == times);
        }
        // and the other way round: beside it, on its shadow and further off, every click is the other window's
        int theirs = 0, all = 0;
        var kept = new List<string>();
        // (nearer than the rim reaches out to the cursor, 12 pixels, it is neither here nor there)
        foreach (var by in new[] { new Vector(-22, 14), new Vector(-70, 10), new Vector(-190, 20), new Vector(w + 22, 14), new Vector(w + 90, 8), new Vector(w + 240, 24), new Vector(w / 2, h + 18), new Vector(w * 0.3, h + 26), new Vector(w * 0.7, h + 60), new Vector(w / 2, h + 130) })
            foreach (int stop in new[] { 40, 120 })
            {
                int downs = behind.Downs, ups = behind.Ups, before = _pokes;
                var from = new Point(tl.X + w / 2 + (rnd.NextDouble() - 0.5) * 900, 330 + rnd.NextDouble() * 200);
                await Task.Run(() => Poke(from, tl + by, 150 + rnd.Next(150), stop, 60));
                await Task.Delay(200);
                all++;
                if (behind.Downs == downs + 1 && behind.Ups == ups + 1 && _pokes == before) theirs++;
                else kept.Add($"{by.X:0}×{by.Y:0} after {stop} ms: down {behind.Downs - downs}, up {behind.Ups - ups}, ours {_pokes - before}");
                Native.SetCursorPos(300, 700);
                await Task.Delay(220);
            }
        check($"{name}: beside the pill {theirs} of {all} clicks reached the window behind{(kept.Count > 0 ? ": " + string.Join("; ", kept.Take(6)) : "")}", theirs == all);
        _pokes = -1;
    }

    /// <summary>One click of a hand: it flies there, slows down, stops a moment, presses, trembles a little, lets go. On any thread.</summary>
    private static void Poke(Point from, Point to, int flight, int stop, int hold)
    {
        timeBeginPeriod(1);
        try
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < flight)
            {
                double k = clock.Elapsed.TotalMilliseconds / flight;
                k = Math.Min(1, k);
                k = k * k * k * (10 - 15 * k + 6 * k * k);   // as hands move: slowly away, fast, slowly there
                Native.SetCursorPos((int)Math.Round(from.X + (to.X - from.X) * k), (int)Math.Round(from.Y + (to.Y - from.Y) * k));
                Thread.Sleep(7);
            }
            Native.SetCursorPos((int)Math.Round(to.X), (int)Math.Round(to.Y));
            Thread.Sleep(stop);
            mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
            Thread.Sleep(hold / 2);
            Native.SetCursorPos((int)Math.Round(to.X) + 1, (int)Math.Round(to.Y));   // no hand is quite still
            Thread.Sleep(hold / 2);
            mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
        }
        finally { timeEndPeriod(1); }
    }
}
#endif
