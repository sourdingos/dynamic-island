#if DEBUG   // a look at what hangs round the capsule and moves behind it: not in the release build
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; decor": the garland as the island folds (it flashed round the whole open island). "decormoves": every
/// decoration as the screen shows it (its lights and small things are drawn by Windows there), and whether it moves.
/// </summary>
public partial class MainWindow
{
    private async Task OwnDecorMovesAsync(string folder, Action<string, bool> check)
    {
        _settings.NewYearMode = "off"; _settings.NewYearHats = false; _settings.DecorPace = "";
        var graphics = _settings.LiteGraphics;
        _settings.LiteGraphics = false;
        _pinnedOpen = false; SetMode(Mode.Compact);
        PlayMade("", "", "");
        ApplyNewYear();
        // a plain wall behind it: whatever else is on this screen neither shows nor moves
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        var wall = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Left = s.Left / Dpi, Top = s.Top / Dpi, Width = s.Width / Dpi, Height = 400,
            Background = new LinearGradientBrush(Color.FromRgb(0x39, 0x55, 0x80), Color.FromRgb(0x70, 0x4A, 0x7C), 20) };
        wall.Show();
        Native.KeepTopmost(new System.Windows.Interop.WindowInteropHelper(wall).Handle);
        Native.KeepTopmost(_hwnd);
        await Task.Delay(1500);
        var all = new List<System.Drawing.Bitmap>();
        foreach (var kind in Views.GarlandView.Decors)
        {
            _settings.Decor = kind; ApplyGarland();
            await Task.Delay(1400);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Garland.InvalidateVisual(); Garland.UpdateLayout();
            double built = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            _glowsOf = default;
            if (Garland.GlowElsewhere) ShowGlows();
            double placed = clock.Elapsed.TotalMilliseconds;
            await Task.Delay(300);
            var one = Middle(480, 150);
            if (kind == "music") PushSoundBars([.. Enumerable.Range(0, 16).Select(i => 0.95f - i * 0.05f)]);
            await Task.Delay(1300);
            var two = Middle(480, 150);
            int moved = Different(one, two);
            one.Dispose(); all.Add(two);
            check($"{kind}: {Garland.Movers.Count} things that move, {Garland.Glows.Count()} lights, {moved} points of the screen changed in a second (built in {built:0.0} ms, put on the card in {placed:0.0} ms, on the card {Garland.GlowElsewhere})",
                _garlandShown && moved > 150 && (kind is "neon" or "lanterns" or "music" || Garland.Movers.Count > 1));
        }
        Sheet(all, 3, 1).Save(System.IO.Path.Combine(folder, "decor-moves.png"));
        // stands still if so chosen
        _settings.Decor = "sakura"; _settings.DecorPace = "none"; ApplyGarland();
        await Task.Delay(1600);
        var a = Middle(480, 150);
        await Task.Delay(1200);
        var b = Middle(480, 150);
        check($"without motion: {Different(a, b)} points changed in a second", Different(a, b) < 60);
        // the pill leans to the pointer and gives way under it: what Windows draws goes along, and isn't made again for it
        _settings.Decor = "halloween"; _settings.DecorPace = ""; ApplyGarland();
        await Task.Delay(1500);
        if (Garland.GlowElsewhere)
        {
            int made = _glowRebuilds;
            var at = _glowsAt;
            Kick(12);
            double most = 0;
            for (int i = 0; i < 60; i++) { await Task.Delay(12); if (GarlandAt() is { } g) most = Math.Max(most, Math.Abs(g.OffsetY - _glowsAt.OffsetY) + Math.Abs(g.OffsetX - _glowsAt.OffsetX)); }
            await Task.Delay(1500);
            check($"pushed: the lights go along with the pill (behind by {most:0.0} at most), made again {_glowRebuilds - made} times, and are back where they were", _glowRebuilds == made && most < 6 && Math.Abs(_glowsAt.OffsetX - at.OffsetX) < 0.6 && Math.Abs(_glowsAt.OffsetY - at.OffsetY) < 0.6);
        }
        // carried across the screen: all of it goes along
        if (Garland.GlowElsewhere)
        {
            var from = CursorDip();
            _pressCursor = from; _pressWindow = new Point(_px.Value, _py.Value); _pressed = true; _dragging = true; _posActive = true;
            _px.Use(MotionSpec.Hand); _py.Use(MotionSpec.Hand);
            _testCursor = (from, new Vector(160, 60), DateTime.UtcNow);
            StartRendering();
            var way = new List<System.Drawing.Bitmap>();
            bool seen = true;
            double lag = 0;
            for (int i = 0; i < 6; i++)
            {
                await Task.Delay(150);
                seen &= _glowLayer is { IsVisible: true };
                if (GarlandAt() is { } g) lag = Math.Max(lag, Math.Abs(g.OffsetY - _glowsAt.OffsetY) + Math.Abs(g.OffsetX - _glowsAt.OffsetX));
                way.Add(Middle(480, 150));
            }
            _dragging = false; _pressed = false; _testCursor = null;
            _px.Use(MotionSpec.Glide); _py.Use(MotionSpec.Glide);
            ClampPosition(); StartRendering();
            Sheet(way, 3, 1).Save(System.IO.Path.Combine(folder, "decor-carried.png"));
            check($"carried across the screen: the lights are seen all the way {seen}, behind the pill by {lag:0.0} at most", seen && lag < 6);
        }
        wall.Close();
        _settings.Decor = _settings.DecorPace = ""; _settings.LiteGraphics = graphics; ApplyGarland();
    }

    /// <summary>The screen round the folded pill.</summary>
    private System.Drawing.Bitmap Middle(int width, int height)
    {
        var at = Island.PointToScreen(new Point(Island.ActualWidth / 2, 0));
        var bmp = new System.Drawing.Bitmap(width, height);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        g.CopyFromScreen((int)at.X - width / 2, Math.Max(0, (int)at.Y - 24), 0, 0, bmp.Size);
        return bmp;
    }

    /// <summary>How many points differ in two such pictures, the pill itself (its eyes, its clock) left out.</summary>
    private int Different(System.Drawing.Bitmap a, System.Drawing.Bitmap b)
    {
        int n = 0, half = (int)(Island.ActualWidth * Dpi / 2), low = 24 + (int)(Island.ActualHeight * Dpi);
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
            {
                if (y >= 24 && y < low && Math.Abs(x - a.Width / 2) < half) continue;
                var (p, q) = (a.GetPixel(x, y), b.GetPixel(x, y));
                if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 24) n++;
            }
        return n;
    }

    private async Task OwnDecorAsync(string folder, Action<string, bool> check)
    {
        _settings.NewYearMode = "on"; _settings.NewYearSnow = false; _settings.NewYearFrost = false; _settings.NewYearSnowfall = false; _settings.NewYearHats = false;
        foreach (var kind in Views.GarlandView.Kinds.Concat(["neon", "halo", "halloween"]))
        {
            if (Views.GarlandView.Kinds.Contains(kind)) _settings.Garland = kind; else _settings.Decor = kind;
            ApplyNewYear();
            _pinnedOpen = false;
            SetMode(Mode.Compact);
            await Task.Delay(1800);
            var folded = Shining();
            TabHome.IsChecked = true;
            _pinnedOpen = true;
            int built = Garland.Builds;
            Expand();
            await Task.Delay(1300);
            var open = Shining();
            // every few milliseconds while it folds: where something of the garland is lit
            var frames = new List<System.Drawing.Bitmap>();
            Rect lit = Rect.Empty;
            _pinnedOpen = false;
            long set = Environment.TickCount64, back0 = 0;
            SetMode(Mode.Compact);
            // (a busy machine folds the island more slowly: it is waited for, and told how long it took)
            for (long from = set; Environment.TickCount64 - from < (back0 == 0 ? 5000 : 1100);)
            {
                var now = Shining();
                if (back0 == 0 && Environment.TickCount64 - set > 150 && !now.IsEmpty) back0 = Environment.TickCount64 - set;
                lit.Union(now);
                if (kind == "lights" && frames.Count < 12) frames.Add(Grab(420));
                await Task.Delay(12);
            }
            if (frames.Count > 0) Sheet(frames, 4).Save(System.IO.Path.Combine(folder, "decor-folding-" + kind + ".png"));
            await Task.Delay(700);
            var back = Shining();
            var room = folded;
            room.Inflate(12, 12);
            check($"{kind}: folding, nothing shines further than round the capsule (folded {Of(folded)}, open {Of(open)}, on the way {Of(lit)}), and it is back after {back0} ms", !folded.IsEmpty && open.IsEmpty && back0 > 0 && room.Contains(lit) && room.Contains(back) && Garland.Opacity > 0.9);
            check($"{kind}: opening and folding it was built {Garland.Builds - built} times", Garland.Builds - built <= 2);
        }
        _settings.Decor = "";
        ApplyNewYear();
        // a line of text makes the pill longer: the garland goes along, and is made for the new length once
        _settings.PillClock = "custom"; SetLook("clock.format", "HH:mm"); await Task.Delay(2500);
        var before = Shining();
        int was = Garland.Builds;
        SetLook("clock.format", "HH:mm '- something much longer here'");
        double least = 1;
        for (int i = 0; i < 160; i++) { await Task.Delay(12); least = Math.Min(least, Garland.Opacity); }
        await Task.Delay(700);
        check($"the pill gets longer: the garland stays and goes along ({Of(before)} -> {Of(Shining())}, least seen {least:0.00}, built {Garland.Builds - was} times)", Shining().Width > before.Width + 60 && least > 0.9 && Garland.Builds - was is >= 1 and <= 3);
        _settings.PillClock = "time"; SetLook("clock.format", "");
        // seen through (the cursor on a see-through island, a picture of the screen): the lights on the card too
        SetIslandOpacity(0);
        check("a picture of the screen without the island: what Windows draws over it is gone too", _overRoot == null || _overRoot.Opacity == 0);
        SetIslandOpacity(1);
        _settings.Garland = null; _settings.NewYearMode = "off"; ApplyNewYear();
    }

    /// <summary>Where in the window (DIP) the garland is lit now: its lights drawn by Windows, and itself; empty: it isn't seen.</summary>
    private Rect Shining()
    {
        var lit = Rect.Empty;
        if (_glowLayer is { IsVisible: true } layer)
            foreach (var g in layer.Children) lit.Union(new Rect(g.Offset.X / Dpi, g.Offset.Y / Dpi, g.Size.X / Dpi, g.Size.Y / Dpi));
        if (Garland.IsVisible && Garland.Opacity > 0.03) lit.Union(Garland.TransformToAncestor(this).TransformBounds(new Rect(0, 0, Garland.ActualWidth, Garland.ActualHeight)));
        return lit;
    }

    private static string Of(Rect r) => r.IsEmpty ? "nothing" : $"{r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}";

    /// <summary>The middle of the screen's top, so high.</summary>
    private static System.Drawing.Bitmap Grab(int height)
    {
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        int w = Math.Min(900, s.Width);
        var bmp = new System.Drawing.Bitmap(w, height);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        g.CopyFromScreen(s.Left + (s.Width - w) / 2, s.Top, 0, 0, bmp.Size);
        return bmp;
    }

    /// <summary>Pictures in rows, each half as large (or as many times smaller as said).</summary>
    private static System.Drawing.Bitmap Sheet(List<System.Drawing.Bitmap> all, int inRow, int smaller = 2)
    {
        int w = all[0].Width / smaller, h = all[0].Height / smaller, rows = (all.Count + inRow - 1) / inRow;
        var sheet = new System.Drawing.Bitmap(w * inRow, h * rows);
        using var g = System.Drawing.Graphics.FromImage(sheet);
        for (int i = 0; i < all.Count; i++) { g.DrawImage(all[i], i % inRow * w, i / inRow * h, w - 2, h - 2); all[i].Dispose(); }
        return sheet;
    }
}
#endif
