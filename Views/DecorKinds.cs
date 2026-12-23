using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Views;

/// <summary>
/// Own: what hangs round the folded pill on any day of the year, beside the New Year's garlands. Each kind is a picture drawn
/// once, soft lights that twinkle (<see cref="Glows"/>) and about a dozen small things that go their way by themselves
/// (<see cref="Movers"/>): both are moved by Windows' composition on the graphics card, and drawn here only where there is none.
/// Nothing goes over the pill's own words: what moves keeps to its rim, its sides and the room under it.
/// </summary>
public sealed partial class GarlandView
{
    /// <summary>All that can be chosen here, as it is offered.</summary>
    public static readonly string[] Decors = ["neon", "comet", "halo", "music", "fireflies", "bubbles", "sakura", "ivy", "leaves", "rain", "night", "hearts", "flags", "lanterns", "halloween", "runes", "chains", "dice", "rats", "mushrooms"];

    public static bool Known(string kind) => Kinds.Contains(kind) || Decors.Contains(kind);

    /// <summary>The kinds made of light: their colours can be chosen.</summary>
    public static bool Tinted(string kind) => kind is "neon" or "comet" or "halo" or "music" or "fireflies" or "bubbles";

    /// <summary>The colours of a kind made of light; empty: its own.</summary>
    public Color[] Tint
    {
        get => _tint;
        set { if (_tint.SequenceEqual(value)) return; _tint = value; _builtFor = default; InvalidateVisual(); }
    }
    private Color[] _tint = [];

    /// <summary>The corner radius of the pill it hangs round; by default a pill's, half its height.</summary>
    public double Corner
    {
        get => _corner;
        set { if (Math.Abs(_corner - value) < 0.5) return; _corner = value; _builtFor = default; InvalidateVisual(); }
    }
    private double _corner = 1000;

    // ---------------------------------------------------------------- small pictures that move

    public enum Form { Dot, Bar, Light }

    /// <summary>One part of a small picture: a dot (W, H its radii), a bar (W, H its sizes; Round its corners, by default an end of half its thickness), a soft light; Line: drawn as a line so thick, not filled.</summary>
    public readonly record struct Bit(Form Form, double X, double Y, double W, double H, Color Color, double Turn = 0, double Line = 0, double Round = -1)
    {
        public double Corner => Round >= 0 ? Round : Math.Min(W, H) / 2;
    }

    /// <summary>Where a small picture is at a moment, how strong, how turned (degrees) and how large.</summary>
    public readonly record struct Pose(double X, double Y, double Strength = 1, double Turn = 0, double Size = 1);

    /// <summary>A small picture and its way: round and round in so many seconds, from this part of it (0…1), read in so many steps.</summary>
    public sealed record Mover(Bit[] Picture, double Seconds, double Phase, Func<double, Pose> Way, int Steps = 20)
    {
        /// <summary>Half the box all of it fits in, turned as it may be.</summary>
        public double Half { get; } = Picture.Max(b => Math.Sqrt(b.X * b.X + b.Y * b.Y) + (b.Form == Form.Bar ? Math.Sqrt(b.W * b.W + b.H * b.H) / 2 : Math.Max(b.W, b.H)) + b.Line) + 1;
    }

    private readonly List<Mover> _movers = [];
    private readonly List<Glow> _glows = [];

    /// <summary>What moves by itself, as built now.</summary>
    public IReadOnlyList<Mover> Movers => _movers;

    /// <summary>A bar that stands on the rim and grows with the sound: where, which way, the colour, and which part of the sound (0 the bass … 1 the treble).</summary>
    public readonly record struct SoundBar(Point At, Vector Out, Color Color, double Part);
    private readonly List<SoundBar> _bars = [];
    public IReadOnlyList<SoundBar> Bars => _bars;
    public const double BarThick = 2.6, BarLeast = 2.6, BarMost = 13;

    /// <summary>The sound now, bass first (0…1): how long the bars are.</summary>
    public float[] Sound { get; set; } = [];

    public double BarLength(SoundBar b) => Sound.Length == 0 ? BarLeast : BarLeast + (BarMost - BarLeast) * Math.Clamp(Sound[Math.Min(Sound.Length - 1, (int)(b.Part * Sound.Length))], 0, 1);

    // ---------------------------------------------------------------- colours

    private static Color Rgb(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    private static Color Faint(Color c, double a) => Color.FromArgb((byte)(c.A * a), c.R, c.G, c.B);
    private static Color Blend(Color a, Color b, double k) => Color.FromArgb((byte)(a.A + (b.A - a.A) * k), (byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));

    private Color[] Own => _kind switch
    {
        "neon" => [Rgb(0xFF2E9A), Rgb(0x7A5CFF), Rgb(0x25D7FF)],
        "comet" => [Rgb(0x4CC9FF), Rgb(0xFF6AD5)],
        "halo" => [Rgb(0x6A5CFF), Rgb(0xFF5CA8), Rgb(0xFFB24C), Rgb(0x2EE6A8), Rgb(0x2EC4FF)],
        "music" => [Rgb(0xFF4D8D), Rgb(0xB45CFF), Rgb(0x3DA9FF)],
        "bubbles" => [Rgb(0x9ADCFF), Rgb(0xC9B8FF)],
        _ => [Rgb(0xD8FF7A), Rgb(0xFFE27A)],   // fireflies
    };

    /// <summary>The colour at this part (0…1) of the way round: one flows into the next, the last into the first.</summary>
    private Color Tone(double along)
    {
        var all = _tint.Length > 0 ? _tint : Own;
        double at = (along - Math.Floor(along)) * all.Length;
        int i = (int)at % all.Length;
        return Blend(all[i], all[(i + 1) % all.Length], at - Math.Floor(at));
    }

    // ---------------------------------------------------------------- the rim

    private static Pen Stroke(Color c, double thick)
    {
        var p = new Pen(Solid(c), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    /// <summary>A line along the rim, so far outside it (in one piece, or from one of its points to another).</summary>
    private static StreamGeometry Along(List<(Point P, Vector N)> line, double off, bool closed, int from = 0, int to = int.MaxValue)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (int i = from; i <= Math.Min(to, line.Count - 1); i++)
            {
                var q = line[i].P + line[i].N * off;
                if (i == from) c.BeginFigure(q, false, closed); else c.LineTo(q, true, true);
            }
        g.Freeze();
        return g;
    }

    private static Point At(List<(Point P, Vector N)> line, double along, double off)
    {
        var (p, n) = line[(int)Math.Clamp(along * line.Count, 0, line.Count - 1)];
        return p + n * off;
    }

    /// <summary>In at the start of its way, out at its end.</summary>
    private static double InOut(double u, double soon = 0.12, double late = 0.35) => Math.Clamp(Math.Min(u / soon, (1 - u) / late), 0, 1);

    private void BuildDecor(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        switch (_kind)
        {
            case "neon": BuildNeon(dc, line); break;
            case "comet": BuildComet(dc, line); break;
            case "halo": BuildHalo(line); break;
            case "music": BuildMusic(line, pill); break;
            case "fireflies": BuildFireflies(pill, 13); break;
            case "bubbles": BuildBubbles(dc, line, pill); break;
            case "sakura": BuildSakura(dc, line, pill); break;
            case "ivy": BuildIvy(dc, line, pill); break;
            case "leaves": BuildLeaves(dc, line, pill); break;
            case "rain": BuildRain(dc, pill); break;
            case "night": BuildNight(dc, line, pill); break;
            case "hearts": BuildHearts(dc, line, pill); break;
            case "flags": BuildFlags(dc, line, pill); break;
            case "lanterns": BuildLanterns(dc, line, pill); break;
            case "halloween": BuildHalloween(dc, line, pill); break;
            // DecorKinds.Games.cs
            case "runes": BuildRunes(dc, line, pill); break;
            case "chains": BuildChains(dc, line, pill); break;
            case "dice": BuildDice(dc, line, pill); break;
            case "rats": BuildRats(dc, line, pill); break;
            case "mushrooms": BuildMushrooms(dc, line, pill); break;
        }
    }

    // ---------------------------------------------------------------- light

    /// <summary>A glass tube round the pill, its light breathing and running along it.</summary>
    private void BuildNeon(DrawingContext dc, List<(Point P, Vector N)> line)
    {
        // pieces of the rim, each in its colour, overlapping a little
        const int pieces = 48;
        foreach (var (thick, strength, white) in new[] { (10.0, 0.12, 0.0), (6.5, 0.22, 0), (3.0, 1, 0.05), (1.2, 0.9, 0.8) })
            for (int i = 0; i < pieces; i++)
            {
                int from = i * line.Count / pieces, to = Math.Min(line.Count - 1, (i + 1) * line.Count / pieces);
                var c = Blend(Tone((i + 0.5) / pieces), Colors.White, white);
                var pen = new Pen(Solid(Faint(c, strength)), thick) { LineJoin = PenLineJoin.Round };   // flat ends: see-through pieces don't double where they meet
                pen.Freeze();
                dc.DrawGeometry(null, pen, Along(line, 3.2, false, from, to));
                if (i == pieces - 1 && !Docked) dc.DrawLine(pen, line[^1].P + line[^1].N * 3.2, line[0].P + line[0].N * 3.2);
            }
        int lights = Math.Max(8, line.Count / 20);
        for (int i = 0; i < lights; i++)
        {
            double u = (i + 0.5) / lights;
            _glows.Add(new Glow(At(line, u, 4), Tone(u), 17, 1.5, u * Math.Tau * 2, 0.42, 0.34));
        }
    }

    /// <summary>Two lights running round the rim, a tail behind each.</summary>
    private void BuildComet(DrawingContext dc, List<(Point P, Vector N)> line)
    {
        dc.DrawGeometry(null, Stroke(Faint(Tone(0.25), 0.22), 1.2), Along(line, 2.8, !Docked));
        const int tail = 14;
        for (int comet = 0; comet < 2; comet++)
            for (int i = 0; i < tail; i++)
            {
                double k = i / (double)(tail - 1), r = 9.5 - 5 * k;
                var c = Blend(Tone(comet * 0.5), Colors.White, i == 0 ? 0.55 : 0);
                double strength = i == 0 ? 1 : 0.85 * (1 - k) + 0.06;
                Bit[] picture = i == 0 ? [new(Form.Light, 0, 0, r, r, c), new(Form.Dot, 0, 0, 1.9, 1.9, Colors.White)] : [new(Form.Light, 0, 0, r, r, c)];
                _movers.Add(new Mover(picture, 6, Frac(comet * 0.5 - i * 3.6 / line.Count), u =>   // 3.6 px apart: seen as one tail
                {
                    var at = At(line, u, 3);
                    return new Pose(at.X, at.Y, Docked ? strength * InOut(u, 0.04, 0.04) : strength);   // docked: the rim has two ends
                }, 56));
            }
    }

    /// <summary>Soft colours drifting round the pill.</summary>
    private void BuildHalo(List<(Point P, Vector N)> line)
    {
        int spots = Math.Clamp(line.Count / 34, 9, 18);
        for (int i = 0; i < spots; i++)
        {
            double phase = i / (double)spots, r = 28 + 5 * (i % 3);
            _movers.Add(new Mover([new Bit(Form.Light, 0, 0, r, r, Tone(phase))], 22 + i % 3, phase, u =>
            {
                var at = At(line, u, 8 + 2.5 * Math.Sin(u * Math.Tau * 3 + phase * 9));
                return new Pose(at.X, at.Y, (0.70 + 0.22 * Math.Sin(u * Math.Tau * 4 + phase * 20)) * (Docked ? InOut(u, 0.05, 0.05) : 1));
            }, 48));
        }
    }

    /// <summary>Bars on the rim that dance to the sound: the bass in the middle, the treble at the ends.</summary>
    private void BuildMusic(List<(Point P, Vector N)> line, Rect pill)
    {
        int count = Math.Max(12, line.Count / 7);
        for (int i = 0; i < count; i++)
        {
            double u = (i + 0.5) / count;
            var (p, n) = line[(int)(u * line.Count)];
            double aside = Math.Clamp(Math.Abs(p.X - (pill.Left + pill.Width / 2)) / (pill.Width / 2), 0, 1);
            _bars.Add(new SoundBar(p + n * 2.4, n, Tone(aside * 0.66), aside * 0.98));
        }
    }

    private void BuildFireflies(Rect pill, int count)
    {
        var rnd = new Random(19);
        for (int i = 0; i < count; i++)
        {
            double k = (i + 0.5) / count, x0 = pill.Left - 14 + k * (pill.Width + 28) + (rnd.NextDouble() - 0.5) * 16;
            double y0 = NoStrands ? pill.Top - 8 : pill.Bottom + 14 + rnd.NextDouble() * 26;
            double a = rnd.NextDouble() * Math.Tau, b = rnd.NextDouble() * Math.Tau, wide = 9 + rnd.NextDouble() * 8, high = NoStrands ? 3 : 5 + rnd.NextDouble() * 3;
            // two or three have the ends of the pill to themselves
            if (i % 5 == 0) { y0 = pill.Top + pill.Height * (0.3 + 0.5 * rnd.NextDouble()); x0 = i % 2 == 0 ? pill.Left - 15 : pill.Right + 15; wide = 6; high = 9; }
            var c = Tone(rnd.NextDouble());
            _movers.Add(new Mover([new Bit(Form.Light, 0, 0, 7, 7, c), new Bit(Form.Dot, 0, 0, 1.15, 1.15, Blend(c, Colors.White, 0.7))], 11 + rnd.NextDouble() * 7, rnd.NextDouble(), u =>
            {
                double t = u * Math.Tau;
                return new Pose(x0 + wide * Math.Sin(t + a) + 4 * Math.Sin(t * 2 + b), y0 + high * Math.Sin(t * 2 + b) + 2 * Math.Cos(t + a), Math.Clamp(0.42 + 0.75 * Math.Sin(t * 3 + a), 0, 1));
            }, 36));
        }
    }

    private void BuildBubbles(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        var rnd = new Random(31);
        Bit[] Bubble(double r, Color c) => [new(Form.Dot, 0, 0, r, r, Faint(c, 0.16)), new(Form.Dot, 0, 0, r, r, Faint(Blend(c, Colors.White, 0.35), 0.85), Line: 0.8), new(Form.Dot, -r * 0.36, -r * 0.4, r * 0.2, r * 0.2, Faint(Colors.White, 0.9))];
        // foam on the rim
        for (int i = 4; i < line.Count; i += 8 + rnd.Next(9))
        {
            var (p, n) = line[i];
            double r = 1.8 + rnd.NextDouble() * 3.6;
            var at = p + n * (r * 0.75 + 0.6);
            foreach (var b in Bubble(r, Tone(i / (double)line.Count))) DrawBit(dc, b with { X = b.X + at.X, Y = b.Y + at.Y });
        }
        for (int i = 0; i < 13; i++)
        {
            bool side = i % 4 == 0;
            double r = 2 + rnd.NextDouble() * 2.6, k = (i + 0.5) / 13;
            double x0 = side ? i % 8 == 0 ? pill.Left - 14 : pill.Right + 14 : pill.Left + 10 + k * (pill.Width - 20);
            double low = NoStrands ? pill.Bottom - 4 : pill.Bottom + 44 + rnd.NextDouble() * 20, high = side || NoStrands ? pill.Top - 6 : pill.Bottom + r + 5;
            if (NoStrands && !side) continue;   // no room under it
            double sway = 2 + rnd.NextDouble() * 3, a = rnd.NextDouble() * Math.Tau;
            _movers.Add(new Mover(Bubble(r, Tone(k)), 4.5 + rnd.NextDouble() * 4, rnd.NextDouble(), u =>
                new Pose(x0 + sway * Math.Sin(u * Math.Tau * 1.5 + a), low + (high - low) * u, InOut(u, 0.18, 0.06), 0, u > 0.95 ? 1 + (u - 0.95) * 9 : 0.55 + 0.45 * Math.Min(1, u * 2.5)), 22));
        }
    }

    // ---------------------------------------------------------------- what grows and falls

    /// <summary>Something falling from under the pill, swaying and turning as it goes.</summary>
    private void Falls(Bit[] picture, double x, double from, double to, double seconds, double phase, double sway, double turns, double first = 0) =>
        _movers.Add(new Mover(picture, seconds, phase, u => new Pose(x + sway * Math.Sin(u * Math.Tau * 1.2 + first), from + (to - from) * u, InOut(u), first * 57 + 360 * turns * u), 20));

    private void BuildSakura(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        var rnd = new Random(8);
        // two branches: from the right end back along the rim, a shorter one from the left end
        foreach (var (from, to) in new[] { (0.30, 0.66), (0.97, 0.76) })
        {
            int a = (int)(line.Count * from), b = (int)(line.Count * to), step = Math.Sign(b - a);
            var g = new StreamGeometry();
            using (var c = g.Open())
                for (int i = a, k = 0; i != b; i += step, k++)
                {
                    var q = line[i].P + line[i].N * (3 + 1.5 * Math.Sin(k / 17.0) + 0.7 * Math.Sin(k / 5.0));
                    if (k == 0) c.BeginFigure(q, false, false); else c.LineTo(q, true, true);
                }
            g.Freeze();
            dc.DrawGeometry(null, Stroke(Rgb(0x6B453C), 2.1), g);
            dc.DrawGeometry(null, Stroke(Rgb(0x8E6153), 0.8), g);
            for (int i = a + step * 5; (b - i) * step > 0; i += step * (7 + rnd.Next(8)))
            {
                var (p, n) = line[i];
                double off = 2 + rnd.NextDouble() * 6;
                var at = p + n * off + new Vector(-n.Y, n.X) * (rnd.NextDouble() * 6 - 3);
                if (off > 4.5) dc.DrawLine(Stroke(Rgb(0x7A5046), 0.9), p + n * 3, at);
                if (rnd.NextDouble() < 0.2) dc.DrawEllipse(Solid(Rgb(0xF07AA5)), null, at, 1.7, 2.1);   // a bud
                else SeasonView.Blossom(dc, at, 3.4 + rnd.NextDouble() * 2, rnd.NextDouble() * 72, SeasonView.PetalFills[rnd.Next(3)]);
            }
        }
        if (NoStrands) return;
        Bit[] petal = [new(Form.Dot, 0, 0, 3, 1.8, Rgb(0xFFB9D2)), new(Form.Dot, 0.8, -0.2, 1.6, 0.8, Rgb(0xFFE6EF))];
        for (int i = 0; i < 11; i++)
            Falls(petal, pill.Left + pill.Width * (0.06 + 0.9 * rnd.NextDouble()), pill.Bottom + 8, pill.Bottom + 52 + rnd.NextDouble() * 14, 5 + rnd.NextDouble() * 3.5, rnd.NextDouble(), 7 + rnd.NextDouble() * 6, rnd.NextDouble() < 0.5 ? 1 : -1, rnd.NextDouble() * 6);
    }

    private static readonly Color[] Greens = [Rgb(0x2F8F4E), Rgb(0x4DB868), Rgb(0x1F6E3C), Rgb(0x7BCB6B)];
    private static readonly Geometry IvyLeaf = Shape("M 0,0 C -1.4,-0.6 -5,-1.2 -4.6,-4.2 C -4.4,-5.8 -2.6,-5.6 -2.2,-5 C -2.4,-7 -0.8,-8.6 0,-9.4 C 0.8,-8.6 2.4,-7 2.2,-5 C 2.6,-5.6 4.4,-5.8 4.6,-4.2 C 5,-1.2 1.4,-0.6 0,0 Z");

    private static Geometry Shape(string path) { var g = Geometry.Parse(path); g.Freeze(); return g; }

    private static void Leaf(DrawingContext dc, Point at, double angle, double size, Color c)
    {
        dc.PushTransform(new MatrixTransform(Turned(at, angle, size)));
        var fill = new LinearGradientBrush(Blend(c, Colors.White, 0.16), Blend(c, Colors.Black, 0.18), 90);
        fill.Freeze();
        dc.DrawGeometry(fill, null, IvyLeaf);
        dc.DrawLine(Stroke(Faint(Blend(c, Colors.White, 0.5), 0.7), 0.4), new Point(0, -0.6), new Point(0, -7));
        dc.Pop();
    }

    private static Matrix Turned(Point at, double angle, double size) { var m = Matrix.Identity; m.Scale(size, size); m.Rotate(angle); m.Translate(at.X, at.Y); return m; }
    private static double AngleOf(Vector v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;

    private void BuildIvy(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        var rnd = new Random(14);
        var stem = Rgb(0x3E6B3A);
        // twigs hanging under it first: the leaves of the rim lie over them
        for (double x = pill.Left + pill.Height * 0.7; !NoStrands && x < pill.Right - pill.Height * 0.5; x += 26 + rnd.NextDouble() * 24)
        {
            double len = 12 + rnd.NextDouble() * 26, bend = 3 + rnd.NextDouble() * 3, y0 = pill.Bottom + 2;
            double X(double y) => x + bend * Math.Sin(y / 13);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(X(0), y0), false, false);
                for (double y = 2; y <= len; y += 2) c.LineTo(new Point(X(y), y0 + y), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, Stroke(stem, 1.1), g);
            for (double y = 6; y < len; y += 6.5) Leaf(dc, new Point(X(y), y0 + y), (((int)(y / 6.5)) % 2 == 0 ? 118 : 242) + rnd.NextDouble() * 20 - 10, 0.62 - 0.2 * y / len, Greens[rnd.Next(4)]);
            Leaf(dc, new Point(X(len), y0 + len - 1), 180 + rnd.NextDouble() * 20 - 10, 0.5, Greens[3]);
        }
        var vine = new StreamGeometry();
        using (var c = vine.Open())
            for (int i = 0; i < line.Count; i++)
            {
                var q = line[i].P + line[i].N * (2.6 + 1.6 * Math.Sin(i / 11.0));
                if (i == 0) c.BeginFigure(q, false, !Docked); else c.LineTo(q, true, true);
            }
        vine.Freeze();
        dc.DrawGeometry(null, Stroke(stem, 1.7), vine);
        for (int i = 3; i < line.Count; i += 7 + rnd.Next(5))
        {
            var (p, n) = line[i];
            Leaf(dc, p + n * 2, AngleOf(n) + 90 + rnd.NextDouble() * 110 - 55, 0.72 + rnd.NextDouble() * 0.32, Greens[rnd.Next(4)]);
        }
        // small white flowers
        for (int i = 20; i < line.Count; i += 58 + rnd.Next(26))
        {
            var at = line[i].P + line[i].N * 5;
            for (int k = 0; k < 5; k++) { double a = k * Math.Tau / 5; dc.DrawEllipse(Brushes.White, null, at + new Vector(Math.Cos(a), Math.Sin(a)) * 1.7, 1.35, 1.35); }
            dc.DrawEllipse(Solid(Rgb(0xFFC93C)), null, at, 1.1, 1.1);
        }
        BuildFireflies(pill, 6);
    }

    private void BuildLeaves(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        var rnd = new Random(5);
        Wire(dc, line, 2.6, 1.8, 60, Rgb(0x6B4A2C), !Docked);
        for (int i = 4; i < line.Count; i += 11 + rnd.Next(7))
        {
            var (p, n) = line[i];
            var at = p + n * (3.4 + rnd.NextDouble() * 3);
            SeasonView.MapleLeaf(dc, at.X, at.Y, 6.4 + rnd.NextDouble() * 2.8, AngleOf(n) + 90 + rnd.NextDouble() * 100 - 50, 1, rnd.Next(4));
        }
        // rowan berries here and there
        for (int i = 16; i < line.Count; i += 44 + rnd.Next(20))
            foreach (var (x, y) in new[] { (0.0, 0.0), (2.4, 0.8), (0.9, 2.4) }) dc.DrawEllipse(Solid(Rgb(0xE2452C)), null, line[i].P + line[i].N * 4 + new Vector(x, y), 1.5, 1.5);
        if (NoStrands) return;
        Color[] tones = [Rgb(0xF2762E), Rgb(0xFFB93C), Rgb(0xE0482E), Rgb(0xFFD35A)];
        for (int i = 0; i < 9; i++)
        {
            var c = tones[i % 4];
            Bit[] leaf = [new(Form.Bar, -4.6, 0, 3.4, 0.8, Rgb(0x8A5A34)), new(Form.Dot, 0, 0, 3.9, 2.1, c), new(Form.Dot, 0.9, -0.3, 2.3, 0.9, Blend(c, Colors.White, 0.35))];
            Falls(leaf, pill.Left + pill.Width * (0.05 + 0.9 * rnd.NextDouble()), pill.Bottom + 9, pill.Bottom + 54 + rnd.NextDouble() * 12, 4.5 + rnd.NextDouble() * 3, rnd.NextDouble(), 8 + rnd.NextDouble() * 7, rnd.NextDouble() < 0.5 ? 1 : -1, rnd.NextDouble() * 6);
        }
    }

    /// <summary>The pill is a cloud, and it rains from it.</summary>
    private void BuildRain(DrawingContext dc, Rect pill)
    {
        var rnd = new Random(12);
        double edge = NoStrands ? pill.Top : pill.Bottom;
        for (int layer = 0; layer < 2; layer++)
            for (double x = pill.Left + 6; x < pill.Right - 4; x += 7 + rnd.NextDouble() * 6)
            {
                double r = (layer == 0 ? 7.5 : 5.5) + rnd.NextDouble() * 3;
                var fill = new LinearGradientBrush(layer == 0 ? Rgb(0x6F8099) : Rgb(0xA9B8CD), layer == 0 ? Rgb(0x4E5C73) : Rgb(0x7587A2), 90);
                fill.Freeze();
                dc.DrawEllipse(fill, null, new Point(x, edge + (NoStrands ? -1 : 1) * (layer == 0 ? 4.5 : 1.5 + rnd.NextDouble() * 2)), r, r * 0.82);
            }
        if (NoStrands) return;
        Bit[] drop = [new(Form.Bar, 0, 0, 1.4, 7, Rgb(0x7CC4FF))];
        for (int i = 0; i < 16; i++)
        {
            double x = pill.Left + 8 + (i + rnd.NextDouble() * 0.8) / 16 * (pill.Width - 16);
            double to = pill.Bottom + 50 + rnd.NextDouble() * 16;
            _movers.Add(new Mover(drop, 0.95 + rnd.NextDouble() * 0.5, rnd.NextDouble(), u => new Pose(x - 5 * u, pill.Bottom + 13 + (to - pill.Bottom - 13) * (0.55 * u + 0.45 * u * u), InOut(u, 0.12, 0.3) * 0.9, 5), 10));
        }
    }

    // ---------------------------------------------------------------- what hangs on a string

    /// <summary>Places along the pill's bottom, evenly, with a length for each: long and short in turn.</summary>
    private List<(double X, double Length)> Hanging(Rect pill, double apart, double least, double most, int seed)
    {
        var all = new List<(double, double)>();
        if (NoStrands) return all;
        double inset = Math.Min(pill.Height * 0.5, 18), room = pill.Width - inset * 2;
        int n = Math.Max(2, (int)Math.Round(room / apart));
        var rnd = new Random(seed);
        for (int i = 0; i < n; i++)
            all.Add((pill.Left + inset + room * (i + 0.5) / n, i % 2 == 0 ? least + (most - least) * (0.55 + 0.45 * rnd.NextDouble()) : least + (most - least) * 0.3 * rnd.NextDouble()));
        return all;
    }

    private static readonly Geometry HeartShape = Shape("M 0,4.6 C -1.6,3.2 -5,0.8 -5,-1.9 C -5,-4 -3.5,-4.8 -2.4,-4.8 C -1.2,-4.8 -0.3,-4 0,-3 C 0.3,-4 1.2,-4.8 2.4,-4.8 C 3.5,-4.8 5,-4 5,-1.9 C 5,0.8 1.6,3.2 0,4.6 Z");

    private static void Heart(DrawingContext dc, Point at, double size, double angle, Color c)
    {
        dc.PushTransform(new MatrixTransform(Turned(at, angle, size)));
        var fill = new LinearGradientBrush(Blend(c, Colors.White, 0.3), Blend(c, Colors.Black, 0.12), 90);
        fill.Freeze();
        dc.DrawGeometry(fill, null, HeartShape);
        dc.DrawEllipse(Solid(Faint(Colors.White, 0.55)), null, new Point(-2.4, -2.7), 1.1, 0.8);
        dc.Pop();
    }

    private void BuildHearts(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        Color[] reds = [Rgb(0xFF3B6B), Rgb(0xFF7AA5), Rgb(0xE5254F)];
        Wire(dc, line, 2.4, 1.6, 70, Rgb(0x8E2F48), !Docked);
        int k = 0;
        var down = Hanging(pill, 34, 9, 30, 4);
        foreach (var (x, len) in down)
        {
            double y0 = pill.Bottom + 2;
            dc.DrawLine(Stroke(Rgb(0x8E2F48), 0.9), new Point(x, y0), new Point(x, y0 + len));
            Heart(dc, new Point(x, y0 + len + 4), k % 2 == 0 ? 1.15 : 0.85, k % 2 == 0 ? -8 : 8, reds[k % 3]);
            _glows.Add(new Glow(new Point(x, y0 + len + 4), reds[k % 3], 13, 1.1, k * 1.7, 0.34, 0.26));
            k++;
        }
        for (int i = 10; i < line.Count; i += 24, k++)
        {
            var (p, n) = line[i];
            if (n.Y > 0.9 && down.Count > 0) continue;   // the bottom has its own
            Heart(dc, p + n * 5, k % 2 == 0 ? 0.85 : 0.62, n.X * 22, reds[k % 3]);
        }
        if (NoStrands) return;
        var rnd = new Random(6);
        for (int i = 0; i < 9; i++)
        {
            var c = reds[i % 3];
            double s = 0.7 + rnd.NextDouble() * 0.5, x0 = pill.Left + 8 + (i + 0.5) / 9 * (pill.Width - 16), low = pill.Bottom + 60, sway = 3 + rnd.NextDouble() * 4, a = rnd.NextDouble() * 6;
            // a heart: a square on its corner and two dots
            Bit[] heart = [new(Form.Bar, 0, 0.4 * s, 4.3 * s, 4.3 * s, c, 45, 0, 0.3), new(Form.Dot, -1.52 * s, -1.12 * s, 2.15 * s, 2.15 * s, c), new(Form.Dot, 1.52 * s, -1.12 * s, 2.15 * s, 2.15 * s, c)];
            _movers.Add(new Mover(heart, 5 + rnd.NextDouble() * 3, rnd.NextDouble(), u => new Pose(x0 + sway * Math.Sin(u * Math.Tau * 1.3 + a), low - 48 * u, InOut(u, 0.2, 0.4) * 0.95, 10 * Math.Sin(u * Math.Tau + a), 0.7 + 0.4 * u), 18));
        }
    }

    private static readonly Color[] Bright = [Rgb(0xFF4D5E), Rgb(0xFFC93C), Rgb(0x34C77B), Rgb(0x3A9BFF), Rgb(0xB56CFF), Rgb(0xFF8A2A)];

    private void BuildFlags(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        // a string of pennants: all round but the top
        dc.DrawGeometry(null, Stroke(Rgb(0xD9D2C4), 1.1), Along(line, 2.2, !Docked));
        int k = 0;
        for (int i = 6; i < line.Count - 4; i += 14)
        {
            var (p, n) = line[i];
            if (n.Y < -0.35 && !NoStrands || NoStrands && n.Y > 0.35) continue;
            var c = Bright[k++ % Bright.Length];
            var along = new Vector(-n.Y, n.X);
            Point a = p + n * 2.2 + along * 5.4, b = p + n * 2.2 - along * 5.4, tip = p + n * 15;
            var g = new StreamGeometry();
            using (var x = g.Open()) { x.BeginFigure(a, true, true); x.LineTo(b, true, true); x.LineTo(tip, true, true); }
            g.Freeze();
            dc.DrawGeometry(Solid(c), Stroke(Blend(c, Colors.Black, 0.12), 0.8), g);
            dc.DrawLine(Stroke(Faint(Colors.White, 0.55), 1), p + n * 4 + along * 3.2, p + n * 4 - along * 3.2);
        }
        if (NoStrands) return;
        var rnd = new Random(9);
        for (int i = 0; i < 15; i++)
        {
            Bit[] piece = i % 3 == 0 ? [new(Form.Dot, 0, 0, 1.5, 1.5, Bright[i % 6])] : [new(Form.Bar, 0, 0, 4.4, 2, Bright[i % 6], 0, 0, 0.5)];
            Falls(piece, pill.Left + pill.Width * (0.03 + 0.94 * rnd.NextDouble()), pill.Bottom + 18, pill.Bottom + 60 + rnd.NextDouble() * 8, 2.6 + rnd.NextDouble() * 2, rnd.NextDouble(), 4 + rnd.NextDouble() * 5, rnd.NextDouble() < 0.5 ? 2 : -2, rnd.NextDouble() * 6);
        }
    }

    private void BuildLanterns(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        var gold = Rgb(0xE8B04A);
        Wire(dc, line, 2.2, 1.2, 80, Rgb(0x7A2A20), !Docked);
        Color[] papers = [Rgb(0xE5342E), Rgb(0xF2762E), Rgb(0xD42A4C)];
        int k = 0;
        foreach (var (x, len) in Hanging(pill, 40, 4, 22, 2))
        {
            var c = papers[k % 3];
            double y = pill.Bottom + 2, s = k % 2 == 0 ? 1 : 0.84, cy = y + len + 7.5 * s;
            dc.DrawLine(Stroke(gold, 0.9), new Point(x, y), new Point(x, cy - 6.5 * s));
            var body = new RadialGradientBrush(Blend(c, Rgb(0xFFE08A), 0.62), c) { RadiusX = 0.62, RadiusY = 0.7 };
            body.Freeze();
            dc.DrawEllipse(body, null, new Point(x, cy), 9 * s, 6.8 * s);
            var rib = Stroke(Faint(Blend(c, Colors.Black, 0.35), 0.55), 0.6);
            dc.DrawEllipse(null, rib, new Point(x, cy), 5.4 * s, 6.8 * s);
            dc.DrawLine(rib, new Point(x, cy - 6.8 * s), new Point(x, cy + 6.8 * s));
            dc.DrawRoundedRectangle(Solid(gold), null, new Rect(x - 3.6 * s, cy - 7.6 * s, 7.2 * s, 1.8), 0.6, 0.6);
            dc.DrawRoundedRectangle(Solid(gold), null, new Rect(x - 3.6 * s, cy + 6 * s, 7.2 * s, 1.8), 0.6, 0.6);
            for (int t = -1; t <= 1; t++) dc.DrawLine(Stroke(gold, 0.8), new Point(x + t * 1.3, cy + 7.8 * s), new Point(x + t * 1.8, cy + 7.8 * s + (t == 0 ? 6.5 : 5)));
            _glows.Add(new Glow(new Point(x, cy), Rgb(0xFF9A3C), 21 * s, 0.9 + 0.23 * k, k * 2.1, 0.5, 0.2));
            k++;
        }
        for (int i = 12; i < line.Count; i += 26)
        {
            var (p, n) = line[i];
            if (n.Y > 0.9 && !NoStrands) continue;
            dc.DrawEllipse(Solid(Rgb(0xFFD98A)), null, p + n * 3.6, 1.9, 1.9);
            _glows.Add(new Glow(p + n * 3.6, Rgb(0xFFA83C), 9, 1.3 + i % 5 * 0.2, i, 0.5, 0.25));
        }
    }

    private static readonly Geometry MoonShape = Shape("M 3.4,-8.4 A 9,9 0 1 0 8.4,3.2 A 7.4,7.4 0 0 1 3.4,-8.4 Z");

    private void BuildNight(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        var silver = Rgb(0x8E9BB8);
        dc.DrawGeometry(null, Stroke(Faint(silver, 0.7), 1), Along(line, 2.2, !Docked));
        var places = Hanging(pill, 25, 8, 38, 13);
        int moon = places.Count * 3 / 4, k = 0;
        foreach (var (x, len) in places)
        {
            double y0 = pill.Bottom + 2, l = k == moon ? 13 : len;
            dc.DrawLine(Stroke(Faint(silver, 0.65), 0.7), new Point(x, y0), new Point(x, y0 + l));
            if (k == moon)
            {
                dc.PushTransform(new TranslateTransform(x - 2, y0 + l + 8));
                var fill = new LinearGradientBrush(Rgb(0xFFF6D6), Rgb(0xF2C75C), 60);
                fill.Freeze();
                dc.DrawGeometry(fill, null, MoonShape);
                dc.Pop();
                _glows.Add(new Glow(new Point(x - 2, y0 + l + 9), Rgb(0xFFE08A), 24, 0.7, 1, 0.5, 0.16));
            }
            else
            {
                double r = k % 2 == 0 ? 4.6 : 3.4;
                var at = new Point(x, y0 + l + r * 0.8);
                dc.PushTransform(new TranslateTransform(at.X, at.Y));
                dc.DrawGeometry(Solid(Rgb(0xFFEFB8)), null, Star(r));
                dc.Pop();
                _glows.Add(new Glow(at, Rgb(0xFFDC82), r * 2.9, 1.2 + k % 4 * 0.35, k * 1.9, 0.45, 0.4));
            }
            k++;
        }
        for (int i = 8; i < line.Count; i += 17, k++)
        {
            var (p, n) = line[i];
            if (n.Y > 0.9 && places.Count > 0) continue;
            var at = p + n * (3.5 + k * 7 % 5);
            dc.DrawEllipse(Brushes.White, null, at, 0.9, 0.9);
            _glows.Add(new Glow(at, Rgb(0xBFD0FF), 6.5, 1.4 + k % 3 * 0.5, k, 0.45, 0.45));
        }
        if (NoStrands) return;
        // a star falls now and then: seen for a tenth of its time
        double way = Math.Min(120, pill.Width * 0.7), slope = 0.32, angle = Math.Atan(slope) * 180 / Math.PI;
        Bit[] star = [new(Form.Bar, -9, 0, 18, 1.1, Faint(Colors.White, 0.35)), new(Form.Bar, -4.5, 0, 9, 1.5, Faint(Colors.White, 0.6)), new(Form.Light, 0, 0, 5, 5, Colors.White), new(Form.Dot, 0, 0, 1.3, 1.3, Colors.White)];
        for (int i = 0; i < 2; i++)
        {
            double x0 = pill.Left + pill.Width * (i == 0 ? 0.02 : 0.34), y0 = pill.Bottom + (i == 0 ? 16 : 24);
            _movers.Add(new Mover(star, 11 + i * 6, i == 0 ? 0.6 : 0.15, u =>
            {
                double f = Math.Clamp(u / 0.1, 0, 1);
                return new Pose(x0 + way * f, y0 + way * slope * f, u < 0.1 ? InOut(f, 0.25, 0.45) : 0, angle);
            }, 60));
        }
    }

    private void BuildHalloween(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        Color orange = Rgb(0xFF8A1E), violet = Rgb(0xA45CFF), green = Rgb(0x7BE05A), thread = Rgb(0xB8B4C8);
        Wire(dc, line, 2.4, 1.6, 80, Rgb(0x3A3346), !Docked);
        int k = 0;
        for (int i = 8; i < line.Count; i += 21, k++)
        {
            var (p, n) = line[i];
            var c = (k % 3) switch { 0 => orange, 1 => violet, _ => green };
            var at = p + n * 4;
            dc.DrawEllipse(Solid(Blend(c, Colors.White, 0.45)), null, at, 2.1, 2.1);
            _glows.Add(new Glow(at, c, 10.5, 1.3 + k % 4 * 0.4, k * 2.3, 0.55, 0.35));
        }
        var places = Hanging(pill, 46, 3, 14, 3);
        for (int i = 0; i < places.Count; i++)
        {
            var (x, len) = places[i];
            double y0 = pill.Bottom + 2, s = i % 2 == 0 ? 1 : 0.8, cy = y0 + len + 8 * s;
            dc.DrawLine(Stroke(Rgb(0x3A3346), 1), new Point(x, y0), new Point(x, cy - 6 * s));
            Pumpkin(dc, new Point(x, cy), s);
            _glows.Add(new Glow(new Point(x, cy + s), Rgb(0xFFB03C), 17 * s, 5.2 + i * 0.9, i * 2, 0.5, 0.18));   // a candle inside
        }
        // a web in the lower left corner
        var web = Stroke(Faint(thread, 0.6), 0.6);
        double rad = Math.Min(pill.Height / 2, 18);
        var hub = new Point(pill.Left - 3, pill.Bottom + 3);
        Point Ray(double a, double r) => hub + new Vector(Math.Cos(a), Math.Sin(a)) * r;
        double[] rays = [-1.75, -1.05, -0.4, 0.2];
        foreach (var a in rays) dc.DrawLine(web, hub, Ray(a, rad * 0.95));
        for (int ring = 1; ring <= 3; ring++)
            for (int i = 0; i + 1 < rays.Length; i++) dc.DrawLine(web, Ray(rays[i], rad * 0.3 * ring), Ray(rays[i + 1], rad * 0.3 * ring));
        if (NoStrands) return;
        // a spider going up and down its thread
        double sx = pill.Right - rad - 6, top = pill.Bottom + 4;
        dc.DrawLine(Stroke(Faint(thread, 0.7), 0.6), new Point(sx, top - 2), new Point(sx, top + 44));
        var black = Rgb(0x17131F);
        var spider = new List<Bit> { new(Form.Light, 0, 1, 11, 11, Faint(violet, 0.55)), new(Form.Dot, 0, 0, 2.9, 3.3, black), new(Form.Dot, 0, 3.6, 1.8, 1.7, black), new(Form.Dot, 0, -0.6, 0.9, 1.2, orange), new(Form.Dot, -0.7, 4.1, 0.45, 0.45, Colors.White), new(Form.Dot, 0.7, 4.1, 0.45, 0.45, Colors.White) };
        for (int leg = 0; leg < 4; leg++)
            foreach (int side in new[] { -1, 1 }) spider.Add(new Bit(Form.Bar, side * 4.4, -1.6 + leg * 1.5, 5, 0.7, black, side * (-34 + leg * 22)));
        _movers.Add(new Mover(spider.ToArray(), 9, 0.2, u => new Pose(sx, top + 14 + 13 * (1 - Math.Cos(u * Math.Tau)), 1, 5 * Math.Sin(u * Math.Tau * 3)), 30));
        // two bats round the ends of the pill
        Bit[] bat = [new(Form.Light, 0, 0, 14, 14, Faint(violet, 0.6)), new(Form.Bar, -3, -0.7, 6.4, 1.9, black, 24), new(Form.Bar, 3, -0.7, 6.4, 1.9, black, -24), new(Form.Dot, 0, 0.5, 1.5, 2, black), new(Form.Dot, -0.5, 0, 0.35, 0.35, orange), new(Form.Dot, 0.5, 0, 0.35, 0.35, orange)];
        for (int i = 0; i < 3; i++)
        {
            double cx = i == 0 ? pill.Left - 2 : i == 1 ? pill.Left + pill.Width * 0.42 : pill.Right + 2, cy = pill.Bottom + 34 + i * 6, wide = i == 1 ? 34 : 17;
            _movers.Add(new Mover(bat, 7 + i * 1.7, i * 0.37, u => new Pose(cx + wide * Math.Sin(u * Math.Tau), cy + 8 * Math.Sin(u * Math.Tau * 2) + 1.6 * Math.Sin(u * Math.Tau * 14), 1, 12 * Math.Cos(u * Math.Tau), 0.9 + 0.1 * Math.Sin(u * Math.Tau * 14)), 44));
        }
    }

    private static readonly Geometry PumpkinFace = Shape("M -4.6,-1.6 L -2.4,-1.6 L -3.5,-3.8 Z M 4.6,-1.6 L 2.4,-1.6 L 3.5,-3.8 Z M -5,0.8 L -3,1.6 L -2,0.8 L -0.8,1.8 L 0.8,1.8 L 2,0.8 L 3,1.6 L 5,0.8 C 4.2,3.4 2,4.2 0,4.2 C -2,4.2 -4.2,3.4 -5,0.8 Z");

    private static void Pumpkin(DrawingContext dc, Point at, double s)
    {
        dc.PushTransform(new MatrixTransform(Turned(at, 0, s)));
        dc.DrawRoundedRectangle(Solid(Rgb(0x5E8C3A)), null, new Rect(-1.3, -8.6, 2.6, 3.4), 0.8, 0.8);
        dc.DrawEllipse(Solid(Rgb(0xC9560E)), null, new Point(-4.8, 0), 4.2, 5.8);
        dc.DrawEllipse(Solid(Rgb(0xC9560E)), null, new Point(4.8, 0), 4.2, 5.8);
        dc.DrawEllipse(Solid(Rgb(0xE8701A)), null, new Point(-2.4, 0), 4.2, 6.2);
        dc.DrawEllipse(Solid(Rgb(0xE8701A)), null, new Point(2.4, 0), 4.2, 6.2);
        dc.DrawEllipse(Solid(Rgb(0xFF8A2A)), null, new Point(0, 0), 3.6, 6.4);
        dc.DrawGeometry(Solid(Rgb(0xFFE58A)), null, PumpkinFace);
        dc.Pop();
    }

    // ---------------------------------------------------------------- drawing what moves here, where there is no composition

    public static double Frac(double v) => v - Math.Floor(v);

    /// <summary>Is there anything that goes its way (not only lights that twinkle)?</summary>
    public bool Moves => _movers.Count > 0;

    /// <summary>Where a mover is now, with this kind's clock.</summary>
    public Pose Now(Mover m) => m.Way(Frac(_t / m.Seconds + m.Phase));

    private void DrawMoving(DrawingContext dc)
    {
        foreach (var g in _glows) GlowAt(dc, g.Color, Math.Clamp(g.Base + g.Amp * (Still ? 0.6 : Math.Sin(_t * g.Speed + g.Phase)), 0, 1), g.At, g.Radius);
        foreach (var m in _movers)
        {
            var p = Now(m);
            if (p.Strength < 0.03) continue;
            if (m.Picture is [{ Form: Form.Light } only]) { GlowAt(dc, only.Color, p.Strength, new Point(p.X, p.Y), only.W * p.Size); continue; }
            dc.PushTransform(new MatrixTransform(Turned(new Point(p.X, p.Y), p.Turn, p.Size)));
            if (p.Strength < 0.98) dc.PushOpacity(p.Strength);
            foreach (var b in m.Picture) DrawBit(dc, b);
            if (p.Strength < 0.98) dc.Pop();
            dc.Pop();
        }
        foreach (var b in _bars)
        {
            double len = BarLength(b);
            dc.PushTransform(new MatrixTransform(Turned(b.At, AngleOf(b.Out), 1)));
            dc.DrawRoundedRectangle(Solid(b.Color), null, new Rect(0, -BarThick / 2, len, BarThick), BarThick / 2, BarThick / 2);
            dc.Pop();
        }
    }

    private static void DrawBit(DrawingContext dc, Bit b)
    {
        if (b.Form == Form.Light) { GlowAt(dc, Color.FromRgb(b.Color.R, b.Color.G, b.Color.B), b.Color.A / 255.0, new Point(b.X, b.Y), b.W); return; }
        Brush? fill = b.Line > 0 ? null : Solid(b.Color);
        var pen = b.Line > 0 ? Stroke(b.Color, b.Line) : null;
        if (b.Turn != 0) dc.PushTransform(new RotateTransform(b.Turn, b.X, b.Y));
        if (b.Form == Form.Dot) dc.DrawEllipse(fill, pen, new Point(b.X, b.Y), b.W, b.H);
        else dc.DrawRoundedRectangle(fill, pen, new Rect(b.X - b.W / 2, b.Y - b.H / 2, b.W, b.H), b.Corner, b.Corner);
        if (b.Turn != 0) dc.Pop();
    }
}
