using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Views;

namespace DynamicIsland.Services;

/// <summary>One title on a picture to share.</summary>
/// <param name="Line">what stands under its name: the time, the chapter</param>
/// <param name="Weight">how long its bar is among the others</param>
/// <param name="Icon">stands in for a cover that isn't there</param>
public sealed record ShareTitle(string Name, string Line, string Cover, BitmapSource? Icon = null, int Score = 0, bool Loved = false, double Weight = 0)
{
    internal BitmapSource? Art { get; set; }
}

public sealed record ShareFact(string Number, string Words);
public sealed record ShareGroup(string Name, string Color, List<ShareTitle> Titles);
public sealed record SharePart(string Name, string Color, int Count);
/// <param name="From">what stands under the first bar</param>
/// <param name="To">…and under the last</param>
/// <param name="Most">what the longest bar says</param>
public sealed record ShareBars(string Name, List<double> Values, string From, string To, string Most);

/// <summary>What a picture shows, from the top down; what is empty isn't there.</summary>
public sealed class ShareSheet
{
    public string Heading { get; set; } = "";
    public string Under { get; set; } = "";
    public List<ShareFact> Facts { get; set; } = [];
    /// <summary>Rows of covers, each under its name.</summary>
    public List<ShareGroup> Groups { get; set; } = [];
    /// <summary>All of these: as covers, or numbered in a list.</summary>
    public List<ShareTitle> Titles { get; set; } = [];
    public bool Listed { get; set; }
    /// <summary>Bars beside the titles: who has the most.</summary>
    public ShareGroup? Top { get; set; }
    public (string Name, List<SharePart> Parts)? States { get; set; }
    public ShareBars? Weeks { get; set; }
    /// <summary>One title, large, and its words and facts beside it.</summary>
    public ShareTitle? One { get; set; }
    public (string Name, string Color) OneState { get; set; }
    /// <summary>What the player says of it.</summary>
    public string Quote { get; set; } = "";

    /// <summary>"" as long as it needs to be, "square", "story" (9:16), "wide" (16:9).</summary>
    public string Shape { get; set; } = "";
    /// <summary>"" from the covers' colours, "dark", "light".</summary>
    public string Ground { get; set; } = "";
    public bool Names { get; set; } = true;
    public bool Lines { get; set; } = true;
    public bool Scores { get; set; } = true;
}

/// <summary>
/// Own: a picture of what one plays or reads, to be sent to friends: covers, numbers, who has the most. It is drawn on a thread of its
/// own (<see cref="CoverArt.OnItsOwnThread"/>) from what it is given, nothing else of the shelf gets onto it.
/// </summary>
public static class SharePicture
{
    /// <summary>More covers than this would be stamps.</summary>
    private const int MostTitles = 70;
    private const double CoverRatio = 1.38;

    public static Task<BitmapSource> DrawAsync(ShareSheet sheet) => CoverArt.OnItsOwnThread(() => Draw(sheet));

    public static byte[] Png(BitmapSource picture)
    {
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var s = new MemoryStream();
        png.Save(s);
        return s.ToArray();
    }

    /// <summary>H 0: as high as it needs to be. Many rows of covers stand in two columns then: a tall strip is shown small in a chat.</summary>
    internal static (int W, int H) SizeOf(ShareSheet s) => s.Shape switch { "square" => (1080, 1080), "story" => (1080, 1920), "wide" => (1920, 1080), _ => (s.Groups.Count(g => g.Titles.Count > 0) >= 4 ? 1350 : 1080, 0) };

    internal static BitmapSource Draw(ShareSheet sheet)
    {
        var (w, h) = SizeOf(sheet);
        foreach (var t in sheet.Titles.Take(MostTitles).Concat(sheet.Groups.SelectMany(g => g.Titles.Take(12))).Concat(sheet.Top?.Titles ?? []).Append(sheet.One).OfType<ShareTitle>())
            if (t.Art == null && t.Cover.Length > 0) t.Art = Read(t.Cover, t == sheet.One ? 800 : 400);
        var hand = new Hand(sheet, w);
        var words = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(words, BitmapScalingMode.HighQuality);
        double tall;
        using (var dc = words.RenderOpen()) tall = hand.Everything(dc, h);
        if (h == 0) h = (int)Math.Ceiling(Math.Max(tall, 480));
        var ground = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(ground, BitmapScalingMode.HighQuality);
        using (var dc = ground.RenderOpen()) hand.Ground(dc, w, h);
        var made = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        made.Render(ground);
        made.Render(words);
        made.Freeze();
        return made;
    }

    private static BitmapSource? Read(string file, int width)
    {
        try { return File.Exists(file) ? CoverArt.Decode(File.ReadAllBytes(file), width) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// So many covers in this room: how many stand in a row, how wide each is, how many are seen. With no height given they take as much of
    /// it as they need.
    /// </summary>
    /// <param name="under">the height of the words under a cover of this width</param>
    internal static (int Cols, double Wide, int Seen) Covers(double w, double h, int count, double gap, Func<double, double> under)
    {
        if (count == 0) return (1, w, 0);
        if (h <= 0)
        {
            int cols = count switch { 1 or 2 => 2, 3 => 3, 4 => 4, <= 6 => 3, <= 8 => 4, 9 => 3, <= 12 => 4, <= 20 => 5, <= 36 => 6, <= 49 => 7, _ => 8 };
            return (cols, Math.Min((w - gap * (cols - 1)) / cols, w * 0.42), Math.Min(count, MostTitles));
        }
        (int Cols, double Wide, int Seen) best = (1, 0, 0);
        double most = 0;
        const double least = 104;
        for (int seen = Math.Min(count, MostTitles); seen > 0 && best.Wide < least; seen--)
            for (int cols = 1; cols <= Math.Min(seen, 14); cols++)
            {
                int rows = (seen + cols - 1) / cols;
                // the words' height hangs on the width, which hangs on it: twice is near enough
                double wide = (w - gap * (cols - 1)) / cols, tall = (h - gap * (rows - 1)) / rows;
                for (int i = 0; i < 3; i++) wide = Math.Min(wide, (tall - under(wide)) / CoverRatio);
                double rank = wide * (1 + 0.05 * Math.Min(rows - 1, 2));   // nearly as large in more rows: that fills the picture better
                if (rank > most) (best, most) = ((cols, wide, seen), rank);
            }
        return best;
    }

    /// <summary>What draws one sheet: its measure, its colours, where it is.</summary>
    private sealed class Hand
    {
        private static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI"), Text = new("Segoe UI Variable Text, Segoe UI");
        private static readonly Geometry Heart = Shape("M 12,21 C 5,15.6 2,12.4 2,8.5 C 2,5.4 4.4,3 7.4,3 C 9.3,3 11,4 12,5.6 C 13,4 14.7,3 16.6,3 C 19.6,3 22,5.4 22,8.5 C 22,12.4 19,15.6 12,21 Z");
        private static readonly Geometry Star = StarShape();

        private readonly ShareSheet _s;
        private readonly double _w, _edge = 60;
        private readonly bool _light;
        private readonly Brush _fg, _dim, _plate, _track;
        private readonly Color _accent;
        private readonly List<Color> _colours;
        /// <summary>Names take two lines where one is too short for them.</summary>
        private bool _two;

        public Hand(ShareSheet sheet, double w)
        {
            (_s, _w) = (sheet, w);
            _light = sheet.Ground == "light";
            _fg = Paint(_light ? Color.FromRgb(0x17, 0x17, 0x1C) : Colors.White);
            _dim = Paint(_light ? Color.FromArgb(0xA6, 0x17, 0x17, 0x1C) : Color.FromArgb(0xA8, 0xFF, 0xFF, 0xFF));
            _plate = Paint(_light ? Color.FromArgb(0x0E, 0, 0, 0) : Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF));
            _track = Paint(_light ? Color.FromArgb(0x16, 0, 0, 0) : Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));
            _colours = [.. Seen().Select(t => t.Art ?? t.Icon).OfType<BitmapSource>().Take(8).Select(b => IconArt.Of(b).Main).Where(c => ColorTools.ToHsv(c).S > 0.12)];
            if (_colours.Count == 0) _colours.Add(Color.FromRgb(0x5E, 0x72, 0xE4));
            var (hue, sat, _) = ColorTools.ToHsv(_colours[0]);
            _accent = _light ? ColorTools.FromHsv(hue, Math.Clamp(sat, 0.5, 0.8), 0.72) : ColorTools.FromHsv(hue, Math.Clamp(sat, 0.35, 0.62), 0.98);
        }

        private IEnumerable<ShareTitle> Seen() => (_s.One is { } one ? [one] : Array.Empty<ShareTitle>()).Concat(_s.Titles.Take(MostTitles)).Concat(_s.Groups.SelectMany(g => g.Titles.Take(6))).Concat(_s.Top?.Titles ?? []);

        private static SolidColorBrush Paint(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static SolidColorBrush Paint(string hex) => Paint((Color)ColorConverter.ConvertFromString(hex));
        private static Geometry Shape(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }

        private static Geometry StarShape()
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
                for (int i = 0; i < 10; i++)
                {
                    double a = Math.PI * (i / 5.0 - 0.5), r = i % 2 == 0 ? 11 : 4.9;
                    var p = new Point(12 + r * Math.Cos(a), 12.6 + r * Math.Sin(a));
                    if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
                }
            g.Freeze();
            return g;
        }

        // ------------------------------------------------------------ behind everything

        public void Ground(DrawingContext dc, double w, double h)
        {
            var all = new Rect(0, 0, w, h);
            if (_s.Ground == "dark") { dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1B, 0x1B, 0x20), Color.FromRgb(0x0C, 0x0C, 0x0F), 90), null, all); return; }
            if (_light) { dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0xFC, 0xFB, 0xF9), Color.FromRgb(0xEC, 0xE9, 0xE4), 90), null, all); return; }
            Color Of(int i, double sat, double light) { var (hue, s, _) = ColorTools.ToHsv(_colours[i % _colours.Count]); return ColorTools.FromHsv(hue + (i >= _colours.Count ? 28 * i : 0), Math.Clamp(s, 0.3, sat), light); }
            dc.DrawRectangle(new LinearGradientBrush(Of(0, 0.62, 0.24), Of(1, 0.66, 0.10), new Point(0, 0), new Point(0.75, 1)), null, all);
            void Glow(int i, double x, double y, double r, byte alpha, double light)
            {
                var c = Of(i, 0.7, light);
                dc.DrawEllipse(new RadialGradientBrush([new(Color.FromArgb(alpha, c.R, c.G, c.B), 0), new(Color.FromArgb((byte)(alpha * 0.45), c.R, c.G, c.B), 0.45), new(Color.FromArgb(0, c.R, c.G, c.B), 1)]), null, new Point(w * x, h * y), r, r);
            }
            double far = Math.Max(w, h);
            Glow(1, 0.96, 0.02, far * 0.62, 0x8C, 0.52);
            Glow(2, 0.02, 0.55, far * 0.50, 0x66, 0.44);
            Glow(3, 0.92, 0.98, far * 0.56, 0x70, 0.40);
            dc.DrawRectangle(Paint(Color.FromArgb(0x30, 0, 0, 0)), null, all);   // white is read on all of it
        }

        // ------------------------------------------------------------ all of it, from the top down

        /// <param name="h">the picture's height; 0: as much as it takes</param>
        /// <returns>the height it has taken</returns>
        public double Everything(DrawingContext dc, double h)
        {
            double x = _edge, w = _w - _edge * 2, y = _edge;
            y += Head(dc, x, y, w);
            double room = h > 0 ? h - y - _edge : 0;
            // measured first: what a picture of a set height has left over is shared out above and below
            double Body(DrawingContext? d, double at) =>
                _s.One != null ? OneTitle(d, x, at, w, room)
                : _s.Groups.Count > 0 || _s.Top != null || _s.States != null ? Blocks(d, x, at, w, room)
                : _s.Listed ? Listing(d, x, at, w, room) : Shelf(d, x, at, w, room, _s.Titles);
            double takes = Body(null, y);
            if (room > takes) y += (room - takes) * 0.42;
            Body(dc, y);
            return y + takes + _edge;
        }

        private double Head(DrawingContext dc, double x, double y, double w)
        {
            double tall = 0;
            if (_s.Heading.Length > 0)
            {
                double size = 62;
                var t = Words(_s.Heading, size, FontWeights.SemiBold, _fg);
                if (t.Width > w) { size = Math.Max(44, size * w / t.Width); t = Words(_s.Heading, size, FontWeights.SemiBold, _fg, w, 2); }
                dc.DrawText(t, new Point(x - 2, y - size * 0.14));
                tall += t.Height - size * 0.08;
            }
            if (_s.Under.Length > 0)
            {
                var t = Words(_s.Under, 26, FontWeights.Normal, _dim, w);
                dc.DrawText(t, new Point(x, y + tall));
                tall += t.Height;
            }
            return tall > 0 ? tall + 34 : 0;
        }

        // ------------------------------------------------------------ covers

        private double NameSize(double wide) => Math.Clamp(wide * 0.108, 17, 29);
        private double UnderCover(double wide) => (_s.Names ? NameSize(wide) * (_two ? 2.72 : 1.38) + 11 : 0) + (_s.Lines ? NameSize(wide) * 0.86 * 1.38 + (_s.Names ? 0 : 11) : 0);

        /// <summary>All of them, side by side, row under row.</summary>
        private double Shelf(DrawingContext? dc, double x, double y, double w, double h, List<ShareTitle> titles)
        {
            double gap = titles.Count > 20 ? 20 : 26;
            _two = false;
            if (titles.Count == 0) return Nothing(dc, x, y);
            var (cols, wide, seen) = Covers(w, h, titles.Count, gap, UnderCover);
            if (_s.Names && wide >= 150 && titles.Take(seen).Any(t => Words(t.Name, NameSize(wide), FontWeights.SemiBold, _fg).Width > wide))
            {
                _two = true;
                (cols, wide, seen) = Covers(w, h, titles.Count, gap, UnderCover);
            }
            double high = wide * CoverRatio, step = high + UnderCover(wide) + gap;
            int rows = (seen + cols - 1) / cols, more = titles.Count - seen;
            if (dc != null)
                for (int i = 0; i < seen; i++)
                {
                    int inRow = Math.Min(cols, seen - i / cols * cols);
                    // in a picture of a set size they stand in the middle; a last row that isn't full stands under the first ones
                    double left = h > 0 ? x + (w - (rows == 1 ? inRow : cols) * wide - ((rows == 1 ? inRow : cols) - 1) * gap) / 2 : x;
                    var at = new Point(left + i % cols * (wide + gap), y + i / cols * step);
                    if (more > 0 && i == seen - 1) More(dc, new Rect(at.X, at.Y, wide, high), more + 1); else Cover(dc, titles[i], at.X, at.Y, wide, true);
                }
            return rows * step - gap;
        }

        private double Nothing(DrawingContext? dc, double x, double y)
        {
            var t = Words(L.T("Здесь пока пусто."), 30, FontWeights.Normal, _dim);
            dc?.DrawText(t, new Point(x, y));
            return t.Height;
        }

        /// <summary>One cover and the words under it.</summary>
        private void Cover(DrawingContext dc, ShareTitle t, double x, double y, double wide, bool words)
        {
            var r = new Rect(x, y, wide, wide * CoverRatio);
            Picture(dc, t, r);
            if (_s.Scores && wide >= 84)
            {
                double k = Math.Clamp(wide / 190, 0.62, 1.15), high = 32 * k;
                if (t.Score > 0)
                {
                    var n = Words(t.Score.ToString(Loc.Culture), 21 * k, FontWeights.SemiBold, Paint(Colors.White));
                    double pill = n.Width + 40 * k;
                    var p = new Rect(r.Right - pill - 9 * k, r.Top + 9 * k, pill, high);
                    dc.DrawRoundedRectangle(Paint(Color.FromArgb(0xB4, 0x0A, 0x0A, 0x0E)), null, p, high / 2, high / 2);
                    Sign(dc, Star, Paint("#FFD60A"), p.Left + 9 * k, p.Top + high / 2, 17 * k);
                    dc.DrawText(n, new Point(p.Right - n.Width - 10 * k, p.Top + (high - n.Height) / 2));
                }
                if (t.Loved)
                {
                    var c = new Point(r.Left + 9 * k + high / 2, r.Top + 9 * k + high / 2);
                    dc.DrawEllipse(Paint(Color.FromArgb(0xB4, 0x0A, 0x0A, 0x0E)), null, c, high / 2, high / 2);
                    Sign(dc, Heart, Paint("#FF5C8A"), c.X - 9 * k, c.Y + 0.5, 18 * k);
                }
            }
            if (!words) return;
            double size = NameSize(wide), at = r.Bottom + 11;
            if (_s.Names) { var n = Words(t.Name, size, FontWeights.SemiBold, _fg, wide, _two ? 2 : 1); dc.DrawText(n, new Point(x, at)); at += Math.Max(n.Height, size * 1.34); }
            if (_s.Lines) dc.DrawText(Words(t.Line, size * 0.86, FontWeights.Normal, _dim, wide), new Point(x, at));
        }

        private void Picture(DrawingContext dc, ShareTitle t, Rect r)
        {
            double round = Math.Clamp(r.Width * 0.075, 6, 26);
            if (!_light || r.Width > 60)
                foreach (var (down, out_, a) in new[] { (r.Width * 0.05, 3.0, 0x18), (r.Width * 0.035, 1.5, 0x20), (r.Width * 0.018, 0.0, 0x26) })
                    dc.DrawRoundedRectangle(Paint(Color.FromArgb((byte)(_light ? a / 2 : a), 0, 0, 0)), null, new Rect(r.X - out_, r.Y + down - out_, r.Width + out_ * 2, r.Height + out_ * 2), round + out_, round + out_);
            var shape = new RectangleGeometry(r, round, round);
            dc.PushClip(shape);
            if (t.Art is { } art) dc.DrawImage(art, Filling(art, r));
            else Stand(dc, t, r);
            dc.Pop();
            dc.DrawGeometry(null, new Pen(Paint(_light ? Color.FromArgb(0x1C, 0, 0, 0) : Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), 1.2), new RectangleGeometry(new Rect(r.X + 0.6, r.Y + 0.6, r.Width - 1.2, r.Height - 1.2), round - 0.6, round - 0.6));
        }

        /// <summary>In place of a cover: the icon over its own colours, or the name's letters.</summary>
        private void Stand(DrawingContext dc, ShareTitle t, Rect r)
        {
            Color main;
            if (t.Icon is { } own) main = IconArt.Of(own).Main;
            else { int n = 17; foreach (char ch in t.Name) n = unchecked(n * 31 + ch); main = ColorTools.FromHsv((n & 0x7fffffff) % 360, 0.5, 0.75); }
            var (hue, sat, _) = ColorTools.ToHsv(main);
            dc.DrawRectangle(new LinearGradientBrush(ColorTools.FromHsv(hue, Math.Min(0.75, sat), 0.5), ColorTools.FromHsv(hue, Math.Min(0.8, sat), 0.2), 90), null, r);
            if (t.Icon is { } icon)
            {
                var haze = new TransformedBitmap(icon, new ScaleTransform(9.0 / icon.PixelWidth, 9.0 / icon.PixelHeight));
                dc.PushOpacity(0.7);
                dc.DrawImage(haze, new Rect(r.X - r.Width * 0.2, r.Y - r.Height * 0.2, r.Width * 1.4, r.Height * 1.4));
                dc.Pop();
                double side = r.Width * 0.54;
                dc.DrawImage(icon, new Rect(r.X + (r.Width - side) / 2, r.Y + (r.Height - side) / 2, side, side));
                return;
            }
            var letters = Words(MainWindow.Letters(t.Name), r.Width * 0.3, FontWeights.SemiBold, Paint(Color.FromArgb(0xDC, 0xFF, 0xFF, 0xFF)));
            dc.DrawText(letters, new Point(r.X + (r.Width - letters.Width) / 2, r.Y + (r.Height - letters.Height) / 2));
        }

        private void More(DrawingContext dc, Rect r, int more)
        {
            double round = Math.Clamp(r.Width * 0.075, 6, 26);
            dc.DrawRoundedRectangle(_plate, null, r, round, round);
            var t = Words("+" + more, r.Width * 0.24, FontWeights.SemiBold, _dim);
            dc.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
        }

        private static Rect Filling(BitmapSource b, Rect r)
        {
            double k = Math.Max(r.Width / b.PixelWidth, r.Height / b.PixelHeight), w = b.PixelWidth * k, h = b.PixelHeight * k;
            return new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
        }

        // ------------------------------------------------------------ a numbered list

        private double Listing(DrawingContext? dc, double x, double y, double w, double h)
        {
            const double gap = 14;
            double row = 96;
            if (_s.Titles.Count == 0) return Nothing(dc, x, y);
            bool two = _w > 1500 && _s.Titles.Count > 4 || h == 0 && _s.Titles.Count > 16;
            double wide = two ? (w - 48) / 2 : w;
            int Most(double room) => room > 0 ? Math.Max(1, (int)((room + gap) / (row + gap))) * (two ? 2 : 1) : MostTitles;
            int seen = Math.Min(_s.Titles.Count, Most(h));
            double tail = 0;
            if (seen < _s.Titles.Count) { tail = 46; if (h > 0) { h -= tail; seen = Math.Min(_s.Titles.Count, Most(h)); } }
            int lines = two ? (seen + 1) / 2 : seen;
            if (h > 0 && lines > 0) row = Math.Min(130, (h - gap * (lines - 1)) / lines);
            if (dc != null)
                for (int i = 0; i < seen; i++)
                    Row(dc, _s.Titles[i], i + 1, x + (two && i >= lines ? wide + 48 : 0), y + i % lines * (row + gap), wide, row, 0);
            double takes = Math.Max(0, lines * (row + gap) - gap);
            if (tail > 0) dc?.DrawText(Words(L.F("и ещё {0}", _s.Titles.Count - seen), 26, FontWeights.Normal, _dim), new Point(x + 58 * row / 96, y + takes + 12));
            return takes + tail;
        }

        /// <summary>How wide the heart and the stars at the end of a row are.</summary>
        private double Marks(ShareTitle t, double k) => !_s.Scores ? 0
            : (t.Score > 0 ? Words(t.Score.ToString(Loc.Culture), 27 * k, FontWeights.SemiBold, _fg).Width + 46 * k : 0) + (t.Loved ? 40 * k : 0);

        /// <param name="end">what the marks at the end take in every row: the bars before them can be compared</param>
        /// <param name="most">the longest bar's weight; 0: no bars</param>
        private void Row(DrawingContext dc, ShareTitle t, int number, double x, double y, double w, double high, double most, double end = 0)
        {
            double k = high / 96, thumb = high / CoverRatio;
            var n = Words(number.ToString(Loc.Culture), 27 * k, FontWeights.SemiBold, _dim);
            dc.DrawText(n, new Point(x + 40 * k - n.Width, y + (high - n.Height) / 2));
            Picture(dc, t, new Rect(x + 58 * k, y, thumb, high));
            double left = x + 58 * k + thumb + 20 * k, right = x + w;
            if (_s.Scores && t.Score > 0)
            {
                var s = Words(t.Score.ToString(Loc.Culture), 27 * k, FontWeights.SemiBold, _fg);
                dc.DrawText(s, new Point(right - s.Width, y + (high - s.Height) / 2));
                right -= s.Width + 30 * k;
                Sign(dc, Star, Paint(_light ? "#E0A100" : "#FFD60A"), right, y + high / 2, 23 * k);
                right -= 16 * k;
            }
            if (_s.Scores && t.Loved) { right -= 24 * k; Sign(dc, Heart, Paint("#FF5C8A"), right, y + high / 2, 23 * k); right -= 16 * k; }
            bool bars = most > 0;
            if (bars) right = x + w - end;
            double room = Math.Max(40, right - left);
            if (bars)
            {
                var line = Words(t.Line, 23 * k, FontWeights.Normal, _dim, room);
                double beside = _s.Lines ? line.Width + 18 : 0;
                var name = Words(t.Name, 27 * k, FontWeights.SemiBold, _fg, Math.Max(40, room - beside));
                double top = y + (high - name.Height - 22 * k) / 2;
                dc.DrawText(name, new Point(left, top));
                if (_s.Lines) dc.DrawText(line, new Point(right - line.Width, top + (name.Height - line.Height) * 0.7));
                var bar = new Rect(left, top + name.Height + 9 * k, room, 10 * k);
                dc.DrawRoundedRectangle(_track, null, bar, bar.Height / 2, bar.Height / 2);
                dc.DrawRoundedRectangle(Paint(_accent), null, new Rect(bar.X, bar.Y, Math.Max(bar.Height, room * Math.Clamp(t.Weight / most, 0, 1)), bar.Height), bar.Height / 2, bar.Height / 2);
                return;
            }
            var title = Words(t.Name, 30 * k, FontWeights.SemiBold, _fg, room);
            var under = Words(t.Line, 24 * k, FontWeights.Normal, _dim, room);
            double all = title.Height + (_s.Lines ? under.Height : 0), at = y + (high - all) / 2;
            dc.DrawText(title, new Point(left, at));
            if (_s.Lines) dc.DrawText(under, new Point(left, at + title.Height));
        }

        // ------------------------------------------------------------ numbers, rows of covers, who has the most

        private double Blocks(DrawingContext? dc, double x, double y, double w, double h)
        {
            const double gap = 38;
            double from = y;
            if (_w > 1500 && _s.Top != null)
            {
                // two columns: the numbers on the left, the bars on the right
                double left = 760, right = w - left - 64, at = y;
                at += Facts(dc, x, at, left, 2);
                if (_s.States != null) at += gap + States(dc, x, at + gap, left);
                if (_s.Weeks != null && (h == 0 || at + gap + 190 - y <= h)) at += gap + Weeks(dc, x, at + gap, left, 118);
                return Math.Max(at - y, Top(dc, x + left + 64, y, right, h));
            }
            if (_s.Facts.Count > 0) y += Facts(dc, x, y, w, _s.Facts.Count) + gap;
            double rest = (_s.States != null ? 118 + gap : 0) + (_s.Weeks != null ? 200 + gap : 0);
            bool weeks = _s.Weeks != null && (h == 0 || h - (y - from) - rest >= 330);
            if (_s.Weeks != null && !weeks) rest -= 200 + gap;
            if (_s.Top != null) y += Top(dc, x, y, w, h == 0 ? 0 : h - (y - from) - rest) + gap;
            if (_s.States != null) y += States(dc, x, y, w) + gap;
            if (weeks) y += Weeks(dc, x, y, w, 118) + gap;
            if (_s.Groups.Count > 0) y += Groups(dc, x, y, w, h == 0 ? 0 : h - (y - from)) + gap;
            return y - from - gap;
        }

        private double Facts(DrawingContext? dc, double x, double y, double w, int cols)
        {
            const double gap = 16, high = 128;
            int rows = (_s.Facts.Count + cols - 1) / Math.Max(1, cols);
            double wide = (w - gap * (cols - 1)) / Math.Max(1, cols);
            if (dc != null)
                for (int i = 0; i < _s.Facts.Count; i++)
                {
                    var (number, words) = _s.Facts[i];
                    bool alone = i == _s.Facts.Count - 1 && i % cols == 0 && cols > 1;   // it takes the whole row
                    var r = new Rect(x + i % cols * (wide + gap), y + i / cols * (high + gap), alone ? w : wide, high);
                    dc.DrawRoundedRectangle(_plate, null, r, 24, 24);
                    double size = 48;
                    var n = Words(number, size, FontWeights.SemiBold, _fg);
                    if (n.Width > wide - 44) n = Words(number, size * (wide - 44) / n.Width, FontWeights.SemiBold, _fg);
                    var t = Words(words, 21, FontWeights.Normal, _dim, wide - 40);
                    double top = r.Y + (high - 60 - t.Height) / 2;
                    dc.DrawText(n, new Point(r.X + 22, top + (60 - n.Height) / 2));
                    dc.DrawText(t, new Point(r.X + 22, top + 60));
                }
            return Math.Max(0, rows * (high + gap) - gap);
        }

        private double Caption(DrawingContext? dc, string words, string color, double x, double y, double w, int count = 0)
        {
            var t = Words(words, 28, FontWeights.SemiBold, _fg, w - 40);
            if (dc != null)
            {
                double left = x;
                if (color.Length > 0) { dc.DrawEllipse(Paint(color), null, new Point(x + 8, y + t.Height * 0.54), 7.5, 7.5); left += 28; }
                dc.DrawText(t, new Point(left, y));
                if (count > 0) dc.DrawText(Words(count.ToString(Loc.Culture), 28, FontWeights.Normal, _dim), new Point(left + t.Width + 12, y));
            }
            return t.Height + 14;
        }

        /// <summary>Rows of covers, each under its name, in one column or in two: as many of the rows as there is room for, then as many covers.</summary>
        private double Groups(DrawingContext? dc, double x, double y, double w, double h)
        {
            const double gap = 24, between = 36, beside = 56, head = 52;
            var groups = _s.Groups.Where(g => g.Titles.Count > 0).ToList();
            if (groups.Count == 0) return 0;
            _two = false;
            double Column(int cols) => (w - beside * (cols - 1)) / cols;
            double Wide(int cols, int per) => (Column(cols) - gap * (per - 1)) / per;
            double Each(int cols, int per) => head + Wide(cols, per) * CoverRatio + UnderCover(Wide(cols, per));
            var (cols, per, rows) = groups.Count >= 4 ? (2, 4, (groups.Count + 1) / 2) : (1, 5, groups.Count);
            if (h > 0)
            {
                double most = 0;
                (cols, per, rows) = (1, 9, 1);   // the smallest there is
                for (int c = 1; c <= 2; c++)
                    for (int p = 3; p <= 9 && Wide(c, p) >= 112; p++)
                    {
                        int fit = Math.Min((groups.Count + c - 1) / c, (int)((h + between + 0.5) / (Each(c, p) + between)));
                        if (fit < 1) continue;
                        var seen = groups.Take(fit * c).ToList();
                        double rank = seen.Count * 1000 + seen.Sum(g => Math.Min(p, g.Titles.Count)) * 10 + Wide(c, p) / 100;
                        if (rank > most) (cols, per, rows, most) = (c, p, fit, rank);
                    }
            }
            double wide = Wide(cols, per), each = Each(cols, per);
            for (int n = 0; n < Math.Min(groups.Count, rows * cols) && dc != null; n++)
            {
                var g = groups[n];
                double left = x + n % cols * (Column(cols) + beside), top = y + n / cols * (each + between);
                Caption(dc, g.Name, g.Color, left, top, Column(cols), g.Titles.Count);
                top += head;
                int seen = Math.Min(per, g.Titles.Count), more = g.Titles.Count - seen;
                for (int i = 0; i < seen; i++)
                {
                    double at = left + i * (wide + gap);
                    if (more > 0 && i == seen - 1) More(dc, new Rect(at, top, wide, wide * CoverRatio), more + 1); else Cover(dc, g.Titles[i], at, top, wide, true);
                }
            }
            return rows * (each + between) - between;
        }

        private double Top(DrawingContext? dc, double x, double y, double w, double h)
        {
            if (_s.Top is not { Titles.Count: > 0 } top) return 0;
            const double gap = 14;
            double head = Caption(dc, top.Name, top.Color, x, y, w), row = 84;
            int seen = Math.Min(top.Titles.Count, 10);
            if (h > 0)
            {
                seen = Math.Clamp((int)((h - head + gap) / (row + gap)), 1, seen);
                row = Math.Clamp((h - head - gap * (seen - 1)) / seen, 60, 104);
            }
            double most = top.Titles.Take(seen).Max(t => t.Weight), marks = top.Titles.Take(seen).Max(t => Marks(t, row / 96));
            if (dc != null) for (int i = 0; i < seen; i++) Row(dc, top.Titles[i], i + 1, x, y + head + i * (row + gap), w, row, Math.Max(most, 0.001), marks);
            return head + seen * (row + gap) - gap;
        }

        /// <summary>One bar of all of them, by how each stands.</summary>
        private double States(DrawingContext? dc, double x, double y, double w)
        {
            var (name, parts) = _s.States!.Value;
            double from = y;
            y += Caption(dc, name, "", x, y, w);
            const double high = 24, gap = 5;
            int all = Math.Max(1, parts.Sum(p => p.Count));
            double room = w - gap * (parts.Count - 1), at = x;
            if (dc != null)
            {
                dc.PushClip(new RectangleGeometry(new Rect(x, y, w, high), high / 2, high / 2));
                foreach (var p in parts) { double wide = room * p.Count / all; dc.DrawRoundedRectangle(Paint(p.Color), null, new Rect(at, y, wide, high), 4, 4); at += wide + gap; }
                dc.Pop();
            }
            y += high + 14;
            // what each colour is
            double left = x, line = 0;
            foreach (var p in parts)
            {
                var t = Words(p.Name + " ", 22, FontWeights.Normal, _dim);
                var n = Words(p.Count.ToString(Loc.Culture), 22, FontWeights.SemiBold, _fg);
                double wide = 24 + t.WidthIncludingTrailingWhitespace + n.Width;
                if (left > x && left + wide > x + w) { left = x; y += line + 4; }
                line = t.Height;
                if (dc != null)
                {
                    dc.DrawEllipse(Paint(p.Color), null, new Point(left + 7, y + t.Height * 0.54), 6.5, 6.5);
                    dc.DrawText(t, new Point(left + 24, y));
                    dc.DrawText(n, new Point(left + 24 + t.WidthIncludingTrailingWhitespace, y));
                }
                left += wide + 30;
            }
            return y + line - from;
        }

        private double Weeks(DrawingContext? dc, double x, double y, double w, double high)
        {
            var bars = _s.Weeks!;
            double from = y, most = Math.Max(1e-9, bars.Values.Max());
            y += Caption(dc, bars.Name, "", x, y, w);
            const double gap = 10;
            double wide = (w - gap * (bars.Values.Count - 1)) / bars.Values.Count;
            int longest = bars.Values.IndexOf(bars.Values.Max());
            if (dc != null)
            {
                for (int i = 0; i < bars.Values.Count; i++)
                {
                    double tall = Math.Max(5, (high - 30) * bars.Values[i] / most), left = x + i * (wide + gap), round = Math.Min(8, tall / 2);
                    dc.DrawRoundedRectangle(bars.Values[i] > 0 ? Paint(_accent) : _track, null, new Rect(left, y + high - tall, wide, tall), round, round);
                }
                var says = Words(bars.Most, 20, FontWeights.SemiBold, _fg);
                dc.DrawText(says, new Point(Math.Clamp(x + longest * (wide + gap) + (wide - says.Width) / 2, x, x + w - says.Width), y - 2));
                var first = Words(bars.From, 20, FontWeights.Normal, _dim); var end = Words(bars.To, 20, FontWeights.Normal, _dim);
                dc.DrawText(first, new Point(x, y + high + 8));
                dc.DrawText(end, new Point(x + w - end.Width, y + high + 8));
            }
            return y + high + 8 + 27 - from;
        }

        // ------------------------------------------------------------ one title

        private double OneTitle(DrawingContext? dc, double x, double y, double w, double h)
        {
            var t = _s.One!;
            bool story = _s.Shape == "story";
            double wide = story ? 560 : _w > 1500 ? Math.Min(560, h / CoverRatio) : 400, high = wide * CoverRatio;
            double left = story ? x : x + wide + 52, room = story ? w : w - wide - 52, from = y;
            if (dc != null) Picture(dc, t, new Rect(story ? x + (w - wide) / 2 : x, y, wide, high));
            double at = story ? y + high + 44 : y;
            var name = Words(t.Name, 54, FontWeights.SemiBold, _fg, room, story ? 2 : 4);
            if (name.Height > (story ? 160 : 300)) name = Words(t.Name, 44, FontWeights.SemiBold, _fg, room, story ? 2 : 4);
            // its state, its marks
            double before = at;
            if (_s.OneState.Name.Length > 0 || t.Loved)
            {
                double pill = x == left || !story ? left : left;
                if (_s.OneState.Name.Length > 0)
                {
                    var s = Words(_s.OneState.Name, 24, FontWeights.SemiBold, _fg);
                    if (dc != null)
                    {
                        dc.DrawRoundedRectangle(_plate, null, new Rect(pill, at, s.Width + 62, 46), 23, 23);
                        dc.DrawEllipse(Paint(_s.OneState.Color.Length > 0 ? _s.OneState.Color : "#8E8E93"), null, new Point(pill + 25, at + 23), 7.5, 7.5);
                        dc.DrawText(s, new Point(pill + 42, at + (46 - s.Height) / 2));
                    }
                    pill += s.Width + 74;
                }
                if (t.Loved && dc != null) { dc.DrawEllipse(_plate, null, new Point(pill + 23, at + 23), 23, 23); Sign(dc, Heart, Paint("#FF5C8A"), pill + 11, at + 23.5, 24); }
                at += 62;
            }
            dc?.DrawText(name, new Point(left - 2, at - 6));
            at += name.Height + 2;
            if (t.Line.Length > 0) { var l = Words(t.Line, 26, FontWeights.Normal, _dim, room, 2); dc?.DrawText(l, new Point(left, at)); at += l.Height; }
            if (_s.Scores && t.Score > 0)
            {
                at += 20;
                double star = Math.Min(42, (room - 60) / 10);
                for (int i = 0; i < 10 && dc != null; i++) Sign(dc, Star, i < t.Score ? Paint(_light ? "#E0A100" : "#FFD60A") : _track, left + i * star, at + 20, star * 0.86);
                at += 44;
            }
            bool across = _w > 1500;
            if (_s.Facts.Count > 0) { at += 26; at += Facts(dc, left, at, room, story || across ? _s.Facts.Count : 2); }
            if (_s.Quote.Length > 0)
            {
                at += 26;
                var q = Words(_s.Quote, 27, FontWeights.Normal, _fg, room - 24, h > 0 ? Math.Clamp((int)((y + h - at) / 37), 1, 9) : 9);
                dc?.DrawRoundedRectangle(Paint(_accent), null, new Rect(left, at + 4, 5, Math.Max(20, q.Height - 8)), 2.5, 2.5);
                dc?.DrawText(q, new Point(left + 24, at));
                at += q.Height;
            }
            if (across && _s.Weeks != null && at + 40 + 200 - from <= Math.Max(h, high)) { at += 40; at += Weeks(dc, left, at, room, 118); }
            double end = Math.Max(at, y + (story ? 0 : high));
            if (!across && _s.Weeks != null && (h == 0 || end + 44 + 200 - from <= h)) { end += 44; end += Weeks(dc, x, end, w, 118); }
            return end - from;
        }

        // ------------------------------------------------------------ words and signs

        /// <summary>A sign of 24×24 points, this wide, its middle at this height.</summary>
        private static void Sign(DrawingContext dc, Geometry sign, Brush brush, double x, double middle, double wide)
        {
            double k = wide / 24;
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, x, middle - wide / 2));
            dc.DrawGeometry(brush, new Pen(brush, 1.6) { LineJoin = PenLineJoin.Round }, sign);
            dc.Pop();
        }

        /// <param name="max">no wider than this (0: as wide as it is), at most so many lines, the rest cut with an ellipsis</param>
        private static FormattedText Words(string words, double size, FontWeight weight, Brush brush, double max = 0, int lines = 1)
        {
            var t = new FormattedText(words, Loc.Culture, FlowDirection.LeftToRight, new Typeface(size >= 24 ? Display : Text, FontStyles.Normal, weight, FontStretches.Normal), size, brush, 1);
            if (max > 0) { t.MaxTextWidth = Math.Max(4, max); t.MaxLineCount = lines; t.Trimming = lines > 1 ? TextTrimming.WordEllipsis : TextTrimming.CharacterEllipsis; }
            return t;
        }
    }
}
