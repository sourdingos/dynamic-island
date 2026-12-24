#if DEBUG   // what is really on the screen: not in the release build
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;
using Dots = System.Drawing.Imaging.PixelFormat;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; screen": the island is opened by a real click, its pages are turned, it folds, and meanwhile the screen itself is
/// photographed as fast as it can be. In each picture is looked for what is there for that one alone: a flicker the eye would catch. With the
/// settings the program comes with, plain and on a living background with the plates blurred; then the same with all of its motion.
/// </summary>
public partial class MainWindow
{
    private sealed record Photo(double At, byte[] Px);

    /// <summary>Pictures of this piece of the screen, one after another, half as large each way, on a thread of its own till it is stopped.</summary>
    private static (Thread Thread, List<Photo> All, Action Stop) Photograph(System.Drawing.Rectangle at)
    {
        var all = new List<Photo>();
        bool go = true;
        var t = new Thread(() =>
        {
            using var bmp = new System.Drawing.Bitmap(at.Width, at.Height, Dots.Format32bppRgb);
            using var g = System.Drawing.Graphics.FromImage(bmp);
            int w = at.Width / 2, h = at.Height / 2;
            var clock = Stopwatch.StartNew();
            while (go && all.Count < 160)
            {
                double now = clock.Elapsed.TotalMilliseconds;
                g.CopyFromScreen(at.X, at.Y, 0, 0, bmp.Size);
                var bits = bmp.LockBits(new System.Drawing.Rectangle(0, 0, at.Width, at.Height), ImageLockMode.ReadOnly, Dots.Format32bppRgb);
                var row = new byte[bits.Stride];
                var px = new byte[w * h * 3];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(bits.Scan0 + y * 2 * bits.Stride, row, 0, row.Length);
                    for (int x = 0, i = y * w * 3; x < w; x++, i += 3) { px[i] = row[x * 8]; px[i + 1] = row[x * 8 + 1]; px[i + 2] = row[x * 8 + 2]; }
                }
                bmp.UnlockBits(bits);
                all.Add(new(now, px));
            }
        }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        t.Start();
        return (t, all, () => { go = false; t.Join(); });
    }

    private async Task OwnScreenAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        Motion.TestSystemReduced = Motion.TestNoTransparency = false;
        ApplyGlass();
        FillShelves(folder, 14, 12);
        _settings.HomeWidgets.Clear();
        foreach (var (id, shape) in new[] { ("games", "M"), ("manga", "M"), ("todo", "M"), ("calendar", "S") }) _settings.HomeWidgets[id] = shape;
        BuildHome();
        _pinnedOpen = false; SetMode(Mode.Compact);
        Island.IsHitTestVisible = true;
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        var wall = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Left = s.Left / Dpi, Top = s.Top / Dpi, Width = s.Width / Dpi, Height = s.Height / Dpi, Background = new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)) };
        wall.Show();
        Native.KeepTopmost(new System.Windows.Interop.WindowInteropHelper(wall).Handle);
        Native.KeepTopmost(_hwnd);
        Native.SetCursorPos(300, 700);
        await Task.Delay(9000);

        foreach (var (level, look, blur) in new[] { ("off", "", 0), ("off", "aurora", 40), ("full", "", 0), ("full", "aurora", 40) })
        {
            (_settings.MotionLevel, _settings.Reactive, _settings.ShowShadow) = (level, level == "full", level == "full");
            ApplyMotionLevel(); ApplyLook();
            _settings.Backdrop = look; ApplyScene();
            SetLook("tiles.blur", blur.ToString()); AtelierRefresh(all: true);
            TabHome.IsChecked = true;
            await Task.Delay(1500);
            var pill = Island.PointToScreen(new Point(Island.ActualWidth / 2, Island.ActualHeight / 2));
            var piece = new System.Drawing.Rectangle((int)pill.X - 380, 0, 760, 640);
            async Task Look(string what, Func<Task> act, int ms)
            {
                var (_, all, stop) = Photograph(piece);
                await act();
                await Task.Delay(ms);
                await Task.Run(stop);
                int w = piece.Width / 2, h = piece.Height / 2;
                // which points are there in one picture alone, unlike the one before it and the one after it, which are alike
                var gone = new List<double>();
                for (int n = 1; n < all.Count - 1; n++)
                {
                    int count = 0;
                    var (a, b, c) = (all[n - 1].Px, all[n].Px, all[n + 1].Px);
                    for (int i = 0; i < b.Length; i += 3)
                        for (int k = i; k < i + 3; k++)
                            if (Math.Abs(b[k] - a[k]) > 26 && Math.Abs(b[k] - c[k]) > 26 && Math.Abs(a[k] - c[k]) < 14) { count++; break; }
                    gone.Add(100.0 * count / (w * h));
                }
                // the pictures in which something moved, on one sheet
                var moved = Enumerable.Range(1, all.Count - 1).Where(n => { int d = 0; for (int i = 0; i < all[n].Px.Length; i += 9) if (Math.Abs(all[n].Px[i] - all[n - 1].Px[i]) > 8) d++; return d > 60; }).ToList();
                int first = moved.Count > 0 ? moved[0] : 1, last = moved.Count > 0 ? moved[^1] : 1;
                string who = $"{level}-{(look.Length > 0 ? look : "plain")}-{what}";
                using (var sheet = new System.Drawing.Bitmap(6 * (w + 4), 5 * (h + 4)))
                {
                    using var g = System.Drawing.Graphics.FromImage(sheet);
                    foreach (var (n, i) in Enumerable.Range(Math.Max(0, first - 1), 30).Where(n => n < all.Count).Select((n, i) => (n, i)))
                    {
                        using var one = new System.Drawing.Bitmap(w, h, Dots.Format24bppRgb);
                        var bits = one.LockBits(new System.Drawing.Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, Dots.Format24bppRgb);
                        for (int y = 0; y < h; y++) Marshal.Copy(all[n].Px, y * w * 3, bits.Scan0 + y * bits.Stride, w * 3);
                        one.UnlockBits(bits);
                        g.DrawImage(one, i % 6 * (w + 4), i / 6 * (h + 4));
                    }
                    sheet.Save(Path.Combine(folder, $"screen-{who}.png"));
                }
                var gaps = all.Zip(all.Skip(1), (a, b) => b.At - a.At).Order().ToList();
                double worst = gone.Count > 0 ? gone.Max() : 0;
                int worstAt = gone.IndexOf(worst) + 1;
                Log.Write($"own: screen, {who}: {all.Count} pictures, one in {gaps[gaps.Count / 2]:0} ms; it moves from {all[first].At:0} to {all[last].At:0} ms in {moved.Count} of them; there for one picture alone: {worst:0.00} % of it at most (picture {worstAt - first + 2} of the sheet), {gone.Sum():0.0} in all");
            }
            // a hand: it comes to the capsule, stops, presses
            await Look("opens", () => Task.Run(() => Poke(new Point(300, 700), pill, 380, 120, 80)), 1300);
            check($"{level}, {(look.Length > 0 ? look : "plain")}: a click opens it ({_mode})", _mode == Mode.Expanded);
            if (_mode != Mode.Expanded) Expand();
            _pinnedOpen = true;
            await Task.Delay(500);
            await Look("turns", () => { TabCalendar.IsChecked = true; return Task.CompletedTask; }, 1100);
            await Look("back", () => { TabHome.IsChecked = true; return Task.CompletedTask; }, 1100);
            Native.SetCursorPos(300, 700);
            await Task.Delay(300);
            _pinnedOpen = false;
            await Look("folds", () => { SetMode(Mode.Compact); return Task.CompletedTask; }, 1100);
            await Look("notice", () => { ShowToast("\uE8BD", "Анна Соколова", "Привет! Ты завтра свободна? Хотела позвать на каток", ms: 60_000); return Task.CompletedTask; }, 900);
            await Look("goes", () => { SetMode(Mode.Compact); return Task.CompletedTask; }, 900);
        }
        wall.Close();
        Island.IsHitTestVisible = false;
    }
}
#endif
