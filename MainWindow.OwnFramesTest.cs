#if DEBUG   // a check of what is drawn: not in the release build
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; frames[-pictures][-icons][:aurora-off,plain]": the island opens, turns its pages and folds while time stands between the frames
/// (<see cref="FilmClock"/>), and each frame is looked at: does anything on it come and go (a flicker), is something there late, does the
/// picture jump as the motion ends. In every level of motion, with and without the blur under the plates.
/// </summary>
public partial class MainWindow
{
    /// <summary>One frame: its size, how much of it differs from the one before, how many of its points came and went.</summary>
    private readonly record struct Shot(double W, double H, double Change, double Flicker, double Plates, double Page, double At);

    private sealed class FrameEye(MainWindow island)
    {
        // in the points of the screen, whatever its scale is
        private readonly RenderTargetBitmap _to = new((int)(island.Root.ActualWidth * island.Dpi), (int)(760 * island.Dpi), 96 * island.Dpi, 96 * island.Dpi, PixelFormats.Pbgra32);
        // the same three over and over: a large piece of memory asked for with every frame has it all swept, which takes seconds while time stands
        private byte[] _now = Room(island), _was = Room(island), _before = Room(island);
        private static byte[] Room(MainWindow island) => new byte[(int)(island.Root.ActualWidth * island.Dpi) * (int)(760 * island.Dpi) * 4];
        private int _seen;
        public int Wide => _to.PixelWidth;
        public int High => _to.PixelHeight;

        /// <summary>The window as it is drawn at this moment, over an even grey.</summary>
        private void Look(byte[] px)
        {
            _to.Clear();
            _to.Render(island.Root);
            _to.CopyPixels(px, Wide * 4, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                int left = 255 - px[i + 3];
                for (int c = i; c < i + 3; c++) px[c] = (byte)Math.Min(255, px[c] + left * 0x70 / 255);
                px[i + 3] = 255;
            }
        }

        public void Forget() => _seen = 0;

        /// <summary>The next frame, and what the one before it was: only then is it known which of its points were there for that frame alone.</summary>
        public (double Change, double Flicker) Next(Int32Rect inside)
        {
            (_before, _was, _now) = (_was, _now, _before);
            Look(_now);
            _seen++;
            if (_seen < 2 || inside.Width < 1 || inside.Height < 1) return default;
            long sum = 0; int came = 0, n = 0;
            for (int y = inside.Y; y < inside.Y + inside.Height; y++)
                for (int x = inside.X; x < inside.X + inside.Width; x++)
                {
                    int i = (y * Wide + x) * 4, most = 0; bool gone = false;
                    for (int c = i; c < i + 3; c++)
                    {
                        int d = _now[c] - _was[c];
                        most = Math.Max(most, Math.Abs(d));
                        if (_seen > 2 && Math.Abs(d) > 26) { int e = _was[c] - _before[c]; if (Math.Abs(e) > 26 && Math.Sign(d) != Math.Sign(e) && Math.Abs(_now[c] - _before[c]) < 14) gone = true; }
                    }
                    sum += most; n++;
                    if (gone) came++;
                }
            return ((double)sum / n, 100.0 * came / n);
        }

        public void Save(string file)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Wide, High, 96, 96, PixelFormats.Bgr32, null, _now, Wide * 4)));
            using var fs = File.Create(file);
            enc.Save(fs);
        }
    }

    /// <summary>What the island covers in this frame, a little inside its rim.</summary>
    private Int32Rect InsideNow()
    {
        var at = Island.TransformToAncestor(Root).TransformBounds(new Rect(Island.RenderSize));
        double k = Dpi;
        int x = (int)Math.Ceiling(at.X * k) + 5, y = (int)Math.Ceiling(at.Y * k) + 5, r = (int)Math.Floor(Math.Min(Root.ActualWidth, at.Right) * k) - 5, b = (int)Math.Floor(Math.Min(760, at.Bottom) * k) - 5;
        return new Int32Rect(x, y, Math.Max(0, r - x), Math.Max(0, b - y));
    }

    private static Int32Rect Both(Int32Rect a, Int32Rect b)
    {
        int x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y), r = Math.Min(a.X + a.Width, b.X + b.Width), d = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return new Int32Rect(x, y, Math.Max(0, r - x), Math.Max(0, d - y));
    }

    private Action<string, bool>? _framesCheck;

    private async Task<List<Shot>> FramesOf(FrameEye eye, string folder, string name, Action go, bool pictures, int frames = 54)
    {
        eye.Forget();
        var was = InsideNow();
        double fromW = Island.ActualWidth, fromH = Island.ActualHeight;
        eye.Next(was);
        if (pictures) eye.Save(Path.Combine(folder, $"{name}-00.png"));
        go();
        var all = new List<Shot>();
        for (int i = 1; i <= frames; i++)
        {
            await FilmClock.Step(1 / 60.0);
            var now = InsideNow();
            var (change, flicker) = eye.Next(Both(was, now));
            was = now;
            double plates = PlatesBlurred ? PlateBlurHost.Visibility == Visibility.Visible && _platesAt.Count > 0 ? PlateBlurHost.Opacity : 0 : -1;
            // where what is on it stands: the middle of it, in points of the screen
            FrameworkElement what = _mode switch { Mode.Expanded => CurrentPage, Mode.Toast => ToastView, _ => CompactView };
            double at = what.IsVisible && what.ActualWidth > 1 ? what.TransformToAncestor(Root).Transform(new Point(what.ActualWidth / 2, 0)).X * Dpi : double.NaN;
            all.Add(new(Island.ActualWidth, Island.ActualHeight, change, flicker, plates, (ExpandedView.IsVisible ? ExpandedView.Opacity : 0) * (_shownPage?.Opacity ?? 1), at));
            if (pictures) eye.Save(Path.Combine(folder, $"{name}-{i:00}.png"));
        }
        // by then all of it is over: what it looks like now is what it should have been going to
        string Row(Func<Shot, double> f, string how) => string.Join(" ", all.Select(s => f(s).ToString(how, System.Globalization.CultureInfo.InvariantCulture)));
        int there = all.FindIndex(s => Math.Abs(s.W - all[^1].W) < 0.5 && Math.Abs(s.H - all[^1].H) < 0.5) + 1, page = all.FindIndex(s => s.Page > 0.98) + 1, plate = all[^1].Plates < 0 ? 0 : all.FindIndex(s => s.Plates > 0.98) + 1;
        Log.Write($"own: frames, {name}: at its size in frame {there}, the page there in {page}, the plates' blur in {plate}; flicker at most {all.Max(s => s.Flicker):0.00} %, in all {all.Sum(s => s.Flicker):0.0}");
        // how often it goes there and back again
        static int Turns(IEnumerable<double> way, double least) => way.Zip(way.Skip(1), (a, b) => b - a).Where(d => Math.Abs(d) > least).Select(Math.Sign).Aggregate((Turns: 0, Last: 0), (t, s) => (t.Turns + (t.Last != 0 && s != t.Last ? 1 : 0), s)).Turns;
        var off = all.Select(s => s.At - all[^1].At).Where(o => !double.IsNaN(o)).ToList();
        Log.Write($"own: frames, {name}: off its place by {Row(s => s.At - all[^1].At, "0.0")}; it turned back {Turns(off, 0.3)} times");
        // how far the outline goes past where it ends up
        double Past(double from, Func<Shot, double> f) => Math.Max(0, all.Max(s => (f(s) - f(all[^1])) * Math.Sign(f(all[^1]) - from)));
        double wide = Past(fromW, s => s.W), high = Past(fromH, s => s.H);
        int turned = Turns(all.Select(s => s.W).Prepend(fromW).ToList(), 0.3), stood = Turns(all.Select(s => s.H).Prepend(fromH).ToList(), 0.3);
        Log.Write($"own: frames, {name}: the outline past its goal by {wide:0.0} across and {high:0.0} down, turned back {turned} and {stood} times; {Row(s => s.W, "0")}; {Row(s => s.H, "0")}");
        if (Services.Motion.Calm) _framesCheck?.Invoke($"{name}: without bounce the outline goes straight to its size (past it by {wide:0.0} and {high:0.0}, turned back {turned} and {stood} times)", wide < 1 && high < 1 && turned + stood == 0);
        Log.Write($"own: frames, {name}: change {Row(s => s.Change, "0.0")}");
        Log.Write($"own: frames, {name}: flicker {Row(s => s.Flicker, "0.00")}");
        return all;
    }

    private async Task OwnFramesAsync(string folder, string how, Action<string, bool> check)
    {
        _framesCheck = check;
        bool pictures = how.Contains("-pictures");
        if (how.Contains("-icons")) { _settings.TabIcons = "always"; ApplyTabIconsMode(); }   // as with the cursor on the header
        string[] wanted = how.Contains(':') ? how[(how.IndexOf(':') + 1)..].Split(',') : [""];
        _settings.LiteGraphics = false;
        Services.Motion.TestSystemReduced = Services.Motion.TestNoTransparency = false;
        _overFailed = true;   // what Windows' composition moves is not in WPF's own picture
        _settings.Reactive = false; _settings.ShowShadow = false; ApplyLook();
        FillShelves(folder, 14, 12);
        _settings.HomeWidgets.Clear();
        foreach (var (id, shape) in new[] { ("games", "M"), ("manga", "M"), ("todo", "M"), ("calendar", "S") }) _settings.HomeWidgets[id] = shape;
        BuildHome();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(5000);   // the pages made ahead are done by then
        FilmClock.Take(Dispatcher, new DateTime(2026, 12, 24, 18, 24, 0));
        async Task Rest(double seconds) { for (int i = (int)(seconds * 60); i > 0; i--) await FilmClock.Step(1 / 60.0); }
        await Rest(1);
        var eye = new FrameEye(this);
        foreach (var (look, blur) in new[] { ("plain", 0), ("aurora", 40) }.Where(l => wanted.Any(w => w.StartsWith(l.Item1) || l.Item1.StartsWith(w))))
        {
            _settings.Backdrop = look == "plain" ? "" : look;
            ApplyScene();
            SetLook("tiles.blur", blur.ToString());
            AtelierRefresh(all: true);
            await Rest(0.5);
            foreach (var level in new[] { "off", "calm", "full" }.Where(l => wanted.Any($"{look}-{l}".StartsWith)))
            {
                _settings.MotionLevel = level; ApplyMotionLevel();
                TabHome.IsChecked = true;
                await Rest(0.5);
                Island_MouseEnter(this, null!);   // the cursor comes first
                await Rest(0.3);
                _pinnedOpen = true;
                string who = $"{look}-{level}";
                var opens = await FramesOf(eye, folder, who + "-opens", Expand, pictures);
                await Rest(0.6);
                var turns = await FramesOf(eye, folder, who + "-turns", () => TabCalendar.IsChecked = true, pictures);
                await Rest(0.6);
                var back = await FramesOf(eye, folder, who + "-back", () => TabHome.IsChecked = true, pictures);
                await Rest(0.6);
                _pinnedOpen = false;
                var folds = await FramesOf(eye, folder, who + "-folds", () => SetMode(Mode.Compact), pictures);
                await Rest(0.6);
                await FramesOf(eye, folder, who + "-notice", () => ShowToast("\uE8BD", "Анна Соколова", "Привет! Ты завтра свободна? Хотела позвать на каток", ms: 600_000), pictures);
                await Rest(0.6);
                await FramesOf(eye, folder, who + "-goes", () => SetMode(Mode.Compact), pictures);
                await Rest(0.4);
            }
        }
        check("looked at", true);
        // the program would wait for a time that stands
        Log.Write("own: done, 0 failed");
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }
}
#endif
