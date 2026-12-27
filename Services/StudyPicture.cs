using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>What a report for the teacher says; what is empty isn't there.</summary>
public sealed class StudySheet
{
    public string Pupil { get; set; } = "";
    public string Under { get; set; } = "";
    public List<(string Number, string Words)> Facts { get; set; } = [];
    public List<(string Name, StudyBook.Far Far)> Sets { get; set; } = [];
    /// <summary>Day by day, the last one today.</summary>
    public List<StudyDay> Days { get; set; } = [];
    public string From { get; set; } = "";
    /// <summary>"170 ответов": in the last seven days.</summary>
    public string Week { get; set; } = "";
    public List<(string Term, string Meaning, int Wrong)> Hard { get; set; } = [];

    /// <summary>The same in words, for a chat.</summary>
    public string Text()
    {
        var t = new System.Text.StringBuilder();
        t.AppendLine((Pupil.Length > 0 ? Pupil + ", " : "") + Under);
        t.AppendLine(string.Join(", ", Facts.Select(f => f.Number + " " + f.Words)) + (Week.Length > 0 ? ", " + L.F("за неделю {0}", Week) : ""));
        foreach (var (name, far) in Sets) t.AppendLine(L.F("{0}: выучено {1} из {2}, учится {3}", name, far.Known, far.All, far.Begun));
        if (Hard.Count > 0) t.AppendLine(L.T("Трудные слова") + ": " + string.Join(", ", Hard.Select(h => $"{h.Term} ({h.Meaning})")));
        return t.ToString().TrimEnd();
    }
}

/// <summary>Own: the report for the teacher as a picture, to be sent into a chat: how much is known, day by day, which words are hard.</summary>
public static class StudyPicture
{
    private const int W = 1080;
    private const double Edge = 64, Pad = 34;
    private static readonly Color Right = Color.FromRgb(0x30, 0xD1, 0x58), Begun = Color.FromRgb(0xFF, 0x9F, 0x0A), Wrong = Color.FromRgb(0xFF, 0x45, 0x3A);
    private static readonly Brush Ink = Solid(0xFF, 0xF5, 0xF7, 0xFF), Dim = Solid(0xFF, 0xA3, 0xAC, 0xC4), Tile = Solid(0x14, 0xFF, 0xFF, 0xFF), Track = Solid(0x24, 0xFF, 0xFF, 0xFF);
    private static readonly FontFamily Face = new("Segoe UI Variable Text, Segoe UI"), Display = new("Segoe UI Variable Display, Segoe UI");

    public static Task<BitmapSource> DrawAsync(StudySheet sheet) => CoverArt.OnItsOwnThread(() => Draw(sheet));

    internal static BitmapSource Draw(StudySheet s)
    {
        var words = new DrawingVisual();
        double tall;
        using (var dc = words.RenderOpen()) tall = Everything(dc, s);
        int h = (int)Math.Ceiling(tall);
        var ground = new DrawingVisual();
        using (var dc = ground.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x14, 0x1B, 0x33), Color.FromRgb(0x0A, 0x0D, 0x18), 90), null, new Rect(0, 0, W, h));
            dc.DrawRectangle(new RadialGradientBrush(Color.FromArgb(0x50, 0x0A, 0x84, 0xFF), Color.FromArgb(0, 0x0A, 0x84, 0xFF)) { Center = new Point(0.85, 0), GradientOrigin = new Point(0.85, 0), RadiusX = 0.8, RadiusY = 0.5 }, null, new Rect(0, 0, W, Math.Min(h, 900)));
        }
        var made = new RenderTargetBitmap(W, h, 96, 96, PixelFormats.Pbgra32);
        made.Render(ground);
        made.Render(words);
        made.Freeze();
        return made;
    }

    private static Brush Solid(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    private static Brush Solid(Color c) => Solid(c.A, c.R, c.G, c.B);

    private static FormattedText Words(string text, double size, bool strong, Brush ink, double most, int lines = 1) =>
        new(text, Loc.Culture, FlowDirection.LeftToRight, new Typeface(size >= 28 ? Display : Face, FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, ink, 1)
        { MaxTextWidth = Math.Max(1, most), MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis };

    private static double Everything(DrawingContext dc, StudySheet s)
    {
        double y = Edge, wide = W - 2 * Edge;
        double Put(string text, double size, bool strong, Brush ink, double x, double top, double most, int lines = 1)
        {
            var t = Words(text, size, strong, ink, most, lines);
            dc.DrawText(t, new Point(x, top));
            return t.Height;
        }
        void Plate(double top, double high) => dc.DrawRoundedRectangle(Tile, null, new Rect(Edge, top, wide, high), 30, 30);
        double Caption(string text, double top) => Put(text, 25, true, Dim, Edge + Pad, top + Pad - 6, wide - 2 * Pad) + 14;

        y += Put(s.Pupil.Length > 0 ? s.Pupil : L.T("Английские слова"), 58, true, Ink, Edge, y, wide, 2);
        y += Put(s.Under, 28, false, Dim, Edge, y + 4, wide) + 40;

        // the numbers
        if (s.Facts.Count > 0)
        {
            double each = (wide - 20 * (s.Facts.Count - 1)) / s.Facts.Count, high = 168;
            for (int i = 0; i < s.Facts.Count; i++)
            {
                double x = Edge + i * (each + 20);
                dc.DrawRoundedRectangle(Tile, null, new Rect(x, y, each, high), 30, 30);
                Put(s.Facts[i].Number, 62, true, Ink, x + 28, y + 18, each - 40);
                Put(s.Facts[i].Words, 23, false, Dim, x + 28, y + 100, each - 40, 2);
            }
            y += high + 24;
        }

        // the lists
        if (s.Sets.Count > 0)
        {
            double high = Pad * 2 + 34 + s.Sets.Count * 78 - 12;
            Plate(y, high);
            double at = y + Pad - 6 + Caption(L.T("Списки"), y);
            foreach (var (name, far) in s.Sets)
            {
                var how = Words(L.F("{0} из {1}", far.Known, far.All), 26, false, Dim, 260);
                dc.DrawText(how, new Point(W - Edge - Pad - how.Width, at));
                Put(name, 28, true, Ink, Edge + Pad, at, wide - 2 * Pad - how.Width - 24);
                Bar(new Rect(Edge + Pad, at + 44, wide - 2 * Pad, 12), far);
                at += 78;
            }
            y += high + 24;
        }

        // the days
        if (s.Days.Count > 1 && s.Days.Exists(d => d.Answers > 0))
        {
            const double bars = 170;
            double high = Pad * 2 + 34 + bars + 46;
            Plate(y, high);
            double top = y + Pad - 6 + Caption(L.F("Верные ответы и ошибки по дням, за неделю {0}", s.Week), y), step = (wide - 2 * Pad) / s.Days.Count, most = Math.Max(1, s.Days.Max(d => d.Answers));
            for (int i = 0; i < s.Days.Count; i++)
            {
                double x = Edge + Pad + i * step, w = Math.Min(38, step - 10), foot = top + bars;
                var d = s.Days[i];
                if (d.Answers == 0) { dc.DrawRoundedRectangle(Track, null, new Rect(x, foot - 6, w, 6), 3, 3); continue; }
                double all = Math.Max(10, bars * d.Answers / most), bad = d.Wrong == 0 ? 0 : Math.Max(6, all * d.Wrong / d.Answers), good = all - bad - (bad > 0 ? 3 : 0);
                if (good > 0) dc.DrawRoundedRectangle(Solid(Right), null, new Rect(x, foot - good, w, good), Math.Min(6, good / 2), Math.Min(6, good / 2));
                if (bad > 0) dc.DrawRoundedRectangle(Solid(Wrong), null, new Rect(x, foot - all, w, bad), Math.Min(6, bad / 2), Math.Min(6, bad / 2));
            }
            Put(s.From, 22, false, Dim, Edge + Pad, top + bars + 10, 300);
            var today = Words(L.T("сегодня"), 22, false, Dim, 300);
            dc.DrawText(today, new Point(Edge + Pad + (s.Days.Count - 1) * step + Math.Min(38, step - 10) - today.Width, top + bars + 10));
            y += high + 24;
        }

        // the hard ones
        if (s.Hard.Count > 0)
        {
            double high = Pad * 2 + 34 + s.Hard.Count * 50 - 4;
            Plate(y, high);
            double at = y + Pad - 6 + Caption(L.T("Трудные слова"), y);
            foreach (var (term, meaning, wrong) in s.Hard)
            {
                var slips = Words(L.F("ошибок {0}", wrong), 24, false, Dim, 220);
                dc.DrawText(slips, new Point(W - Edge - Pad - slips.Width, at + 2));
                Put(term, 28, true, Ink, Edge + Pad, at, 360);
                Put(meaning, 26, false, Dim, Edge + Pad + 380, at + 2, wide - 2 * Pad - 380 - slips.Width - 24);
                at += 50;
            }
            y += high + 24;
        }
        y += 6;
        y += Put(Edition.Name, 22, false, Dim, Edge, y, wide);
        return y + 40;

        void Bar(Rect r, StudyBook.Far far)
        {
            dc.DrawRoundedRectangle(Track, null, r, r.Height / 2, r.Height / 2);
            double x = r.X;
            foreach (var (n, c) in new[] { (far.Known, Right), (far.Begun, Begun) })
            {
                if (n == 0) continue;
                double w = Math.Max(r.Height, r.Width * n / far.All);
                dc.DrawRoundedRectangle(Solid(c), null, new Rect(x, r.Y, Math.Min(w, r.Right - x), r.Height), r.Height / 2, r.Height / 2);
                x += w + 3;
            }
        }
    }
}
