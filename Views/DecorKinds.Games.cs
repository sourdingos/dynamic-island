using System.Windows;
using System.Windows.Media;

namespace DynamicIsland.Views;

/// <summary>
/// Own: what hangs round the pill in the mood of games, to go with the backgrounds of SeasonScenes.Games.cs: a golden frame with
/// stones, chains with a lantern, dice on strings, a family of rats, mushrooms that shine. Everything in them is made up here.
/// </summary>
public sealed partial class GarlandView
{
    /// <summary>Those that go with the looks in the mood of games.</summary>
    public static readonly string[] GameDecors = ["runes", "chains", "dice", "rats", "mushrooms"];

    private static Geometry Figure(params Point[] p)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(p[0], true, true); foreach (var q in p.Skip(1)) c.LineTo(q, true, true); }
        g.Freeze();
        return g;
    }

    /// <summary>A cut stone, longer than wide, its left half lit.</summary>
    private static void Gem(DrawingContext dc, Point at, double s, Color c, double angle = 0)
    {
        dc.PushTransform(new MatrixTransform(Turned(at, angle, s)));
        dc.DrawGeometry(Solid(c), Stroke(Blend(c, Colors.Black, 0.45), 0.5), Figure(new(0, -1.5), new(0.95, -0.35), new(0, 1.6), new(-0.95, -0.35)));
        dc.DrawGeometry(Solid(Blend(c, Colors.White, 0.55)), null, Figure(new(0, -1.5), new(0, -0.3), new(-0.95, -0.35)));
        dc.DrawGeometry(Solid(Blend(c, Colors.White, 0.22)), null, Figure(new(0, -0.3), new(0, 1.6), new(-0.95, -0.35)));
        dc.Pop();
    }

    /// <summary>A golden frame: two lines round the pill, points at its ends and in its middle, blue stones, and a few that hang.</summary>
    private void BuildRunes(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        Color gold = Rgb(0xE6B95C), pale = Rgb(0xFFE7A8), deep = Rgb(0x8A6424), blue = Rgb(0x36B4FF);
        dc.DrawGeometry(null, Stroke(deep, 2.6), Along(line, 2.6, !Docked));
        dc.DrawGeometry(null, Stroke(gold, 1.5), Along(line, 2.4, !Docked));
        dc.DrawGeometry(null, Stroke(Faint(gold, 0.6), 0.7), Along(line, 5.4, !Docked));
        double cx = pill.Left + pill.Width / 2, cy = pill.Top + pill.Height / 2;
        // wings of metal at both ends
        foreach (int side in new[] { -1, 1 })
        {
            double x = side < 0 ? pill.Left : pill.Right;
            for (int i = 0; i < 3; i++)
                foreach (int up in Docked ? [1] : new[] { -1, 1 })
                {
                    double a = 5 + i * 5.5, len = 17 - i * 4;
                    dc.DrawGeometry(Solid(i % 2 == 0 ? gold : deep), Stroke(deep, 0.4), Figure(new(x + side * 4, cy + up * (a - 2.4)), new(x + side * (4 + len), cy + up * (a * 1.25 + 1)), new(x + side * 3, cy + up * (a + 2.2))));
                }
            Gem(dc, new Point(x + side * 7, cy), 4.6, blue, 90);
            _glows.Add(new Glow(new Point(x + side * 7, cy), blue, 17, 1.1, side, 0.52, 0.3));
        }
        // over the middle and under it
        if (!Docked)
        {
            dc.DrawGeometry(Solid(gold), Stroke(deep, 0.5), Figure(new(cx - 26, pill.Top - 2), new(cx - 8, pill.Top - 5.5), new(cx, pill.Top - 12.5), new(cx + 8, pill.Top - 5.5), new(cx + 26, pill.Top - 2)));
            Gem(dc, new Point(cx, pill.Top - 5.6), 2.9, blue);
            _glows.Add(new Glow(new Point(cx, pill.Top - 6), blue, 12, 0.9, 1.4, 0.5, 0.3));
        }
        if (NoStrands) return;
        dc.DrawGeometry(Solid(gold), Stroke(deep, 0.5), Figure(new(cx - 34, pill.Bottom + 2), new(cx - 10, pill.Bottom + 6), new(cx, pill.Bottom + 15), new(cx + 10, pill.Bottom + 6), new(cx + 34, pill.Bottom + 2)));
        dc.DrawGeometry(Solid(pale), null, Figure(new(cx - 34, pill.Bottom + 2), new(cx - 10, pill.Bottom + 4.4), new(cx, pill.Bottom + 6), new(cx + 10, pill.Bottom + 4.4), new(cx + 34, pill.Bottom + 2)));
        int k = 0;
        foreach (var (x, len) in Hanging(pill, 38, 5, 20, 11))
        {
            if (Math.Abs(x - cx) < 24) continue;
            double y0 = pill.Bottom + 5, s = k % 2 == 0 ? 4 : 3;
            for (double y = y0; y < y0 + len; y += 3) dc.DrawEllipse(Solid(gold), null, new Point(x, y), 0.8, 0.8);
            Gem(dc, new Point(x, y0 + len + s * 1.4), s, k % 3 == 1 ? Rgb(0x7C6CFF) : blue);
            _glows.Add(new Glow(new Point(x, y0 + len + s * 1.4), k % 3 == 1 ? Rgb(0x7C6CFF) : blue, s * 3.2, 1.2 + k * 0.17, k * 1.7, 0.45, 0.35));
            k++;
        }
        Gem(dc, new Point(cx, pill.Bottom + 21), 4.6, blue);
        _glows.Add(new Glow(new Point(cx, pill.Bottom + 21), blue, 17, 0.8, 0.4, 0.5, 0.3));
        // sparks rising to the frame
        var rnd = new Random(3);
        for (int i = 0; i < 10; i++)
        {
            var c = i % 3 == 0 ? pale : Rgb(0x8CDCFF);
            double x = pill.Left + pill.Width * (0.04 + 0.92 * (i + rnd.NextDouble() * 0.8) / 10), low = pill.Bottom + 46 + rnd.NextDouble() * 16, sway = 2 + 3 * rnd.NextDouble(), a = rnd.NextDouble() * 6;
            _movers.Add(new Mover([new(Form.Light, 0, 0, 4, 4, c), new(Form.Bar, 0, 0, 1.5, 1.5, Blend(c, Colors.White, 0.5), 45, 0, 0)], 3.6 + rnd.NextDouble() * 3, rnd.NextDouble(), u => new Pose(x + sway * Math.Sin(u * Math.Tau + a), low - 40 * u, InOut(u, 0.2, 0.5)), 16));
        }
    }

    /// <summary>One link of a chain, seen flat or from its side.</summary>
    private static void Link(DrawingContext dc, Point at, double angle, bool flat, Color steel)
    {
        dc.PushTransform(new MatrixTransform(Turned(at, angle, 1)));
        if (flat)
        {
            dc.DrawRoundedRectangle(null, Stroke(Blend(steel, Colors.Black, 0.55), 2.3), new Rect(-3.6, -2.2, 7.2, 4.4), 2.2, 2.2);
            dc.DrawRoundedRectangle(null, Stroke(steel, 1.2), new Rect(-3.6, -2.4, 7.2, 4.4), 2.2, 2.2);
        }
        else
        {
            dc.DrawRoundedRectangle(Solid(Blend(steel, Colors.Black, 0.55)), null, new Rect(-3.4, -1.3, 6.8, 2.8), 1.3, 1.3);
            dc.DrawRoundedRectangle(Solid(Blend(steel, Colors.White, 0.12)), null, new Rect(-3, -1.2, 6, 1.2), 0.6, 0.6);
        }
        dc.Pop();
    }

    private void BuildChains(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        Color steel = Rgb(0x8C8A92), rust = Rgb(0x9A6A4A), fire = Rgb(0xFF8A2A);
        const double pitch = 5.4;
        int links = (int)(line.Count / pitch);
        links -= links % 2;
        for (int pass = 0; pass < 2; pass++)
            for (int i = pass; i < links; i += 2)
            {
                var (p, n) = line[(int)(i * (double)line.Count / links)];
                Link(dc, p + n * 3.8, AngleOf(n) + 90, pass == 0, i % 14 == 6 ? rust : steel);
            }
        if (NoStrands) { BuildSparks(pill, fire); return; }
        void Chain(double x, double y0, int n)
        {
            for (int pass = 0; pass < 2; pass++)
                for (int i = pass; i < n; i += 2) Link(dc, new Point(x, y0 + 4 + i * pitch), 90, pass == 0, i % 5 == 3 ? rust : steel);
        }
        int k = 0;
        var places = Hanging(pill, 44, 10, 26, 7);
        for (int i = 0; i < places.Count; i++, k++)
        {
            var (x, len) = places[i];
            int n = Math.Max(1, (int)(len / pitch));
            Chain(x, pill.Bottom + 3, n);
            double y = pill.Bottom + 7 + n * pitch;
            if (i == places.Count / 2) Lantern(x, y);
            else if (i % 3 == 0)
            {
                // a key
                dc.DrawEllipse(null, Stroke(Rgb(0xC9A25A), 1.6), new Point(x, y + 1.5), 2.7, 2.7);
                dc.DrawLine(Stroke(Rgb(0xC9A25A), 1.7), new Point(x, y + 4.4), new Point(x, y + 13));
                dc.DrawLine(Stroke(Rgb(0xC9A25A), 1.6), new Point(x, y + 12.6), new Point(x + 3, y + 12.6));
                dc.DrawLine(Stroke(Rgb(0xC9A25A), 1.6), new Point(x, y + 9.8), new Point(x + 2.4, y + 9.8));
            }
            else
            {
                // a hook
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(new Point(x, y - 1), false, false); c.LineTo(new Point(x, y + 4), true, true); c.ArcTo(new Point(x + 6.4, y + 4), new Size(3.2, 3.6), 0, true, SweepDirection.Counterclockwise, true, true); }
                g.Freeze();
                dc.DrawGeometry(null, Stroke(Blend(steel, Colors.Black, 0.5), 2.4), g);
                dc.DrawGeometry(null, Stroke(steel, 1.3), g);
            }
        }
        BuildSparks(pill, fire);

        void Lantern(double x, double y)
        {
            dc.DrawGeometry(Solid(Rgb(0x2A2628)), Stroke(steel, 0.7), Figure(new(x - 6.5, y + 4), new(x, y - 1.5), new(x + 6.5, y + 4)));
            dc.DrawRectangle(Solid(Rgb(0x1A1210)), null, new Rect(x - 5, y + 4, 10, 12));
            dc.DrawEllipse(Solid(Rgb(0xFFB03C)), null, new Point(x, y + 11), 2.6, 3.8);
            dc.DrawEllipse(Solid(Rgb(0xFFF0B4)), null, new Point(x, y + 12), 1.3, 2.2);
            foreach (double bar in new[] { -5.0, -1.8, 1.8, 5 }) dc.DrawLine(Stroke(steel, 0.9), new Point(x + bar, y + 4), new Point(x + bar, y + 16));
            dc.DrawRoundedRectangle(Solid(Rgb(0x3A3436)), Stroke(steel, 0.7), new Rect(x - 6.4, y + 15.6, 12.8, 2.8), 1, 1);
            _glows.Add(new Glow(new Point(x, y + 11), fire, 27, 6.3, 0.3, 0.55, 0.12));
            _glows.Add(new Glow(new Point(x, y + 11), Rgb(0xFFD080), 13, 9.1, 1.9, 0.5, 0.18));
        }
    }

    private void BuildSparks(Rect pill, Color fire)
    {
        var rnd = new Random(18);
        for (int i = 0; i < 11; i++)
        {
            var c = i % 3 == 0 ? Rgb(0xFFD27A) : fire;
            // with no room under it they fly up from its upper edge: never over the words
            double x = pill.Left + pill.Width * (0.06 + 0.88 * rnd.NextDouble()), low = NoStrands ? pill.Top - 3 : pill.Bottom + 56, high = NoStrands ? 9 : 50, sway = 4 + 6 * rnd.NextDouble(), a = rnd.NextDouble() * 6;
            _movers.Add(new Mover([new(Form.Light, 0, 0, 4.4, 4.4, Faint(c, 0.8)), new(Form.Dot, 0, 0, 0.95, 0.95, Blend(c, Colors.White, 0.4))], 3 + rnd.NextDouble() * 3, rnd.NextDouble(),
                u => new Pose(x + sway * Math.Sin(u * Math.Tau * 1.3 + a), low - high * u, InOut(u, 0.12, 0.55) * (0.7 + 0.3 * Math.Sin(u * 50))), 24));
        }
    }

    // ---------------------------------------------------------------- dice

    private void BuildDice(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        Color cord = Rgb(0x8A6A48);
        Wire(dc, line, 2.4, 1.4, 60, cord, !Docked);
        Color[] beads = [Rgb(0xE2435A), Rgb(0x4AA8E0), Rgb(0xF0B840), Rgb(0x62B866), Rgb(0xA06CE0)];
        int k = 0;
        for (int i = 9; i < line.Count; i += 19, k++)
        {
            var (p, n) = line[i];
            if (n.Y > 0.9 && !NoStrands) continue;
            Bead(p + n * 3.4, beads[k % beads.Length]);
        }
        if (NoStrands) return;
        k = 0;
        foreach (var (x, len) in Hanging(pill, 33, 5, 24, 5))
        {
            double y0 = pill.Bottom + 2, r = k % 2 == 0 ? 8.6 : 7.4;
            var at = new Point(x, y0 + len + r + 2);
            dc.DrawLine(Stroke(cord, 0.9), new Point(x, y0), new Point(x, at.Y - r + 1));
            Bead(new Point(x, at.Y - r - 1), beads[(k + 2) % beads.Length]);
            var c = beads[k % beads.Length];
            switch (k % 5)
            {
                case 0: CharacterView.TurnedDie(dc, at, r * 0.92, 0.35, -0.25, 0.1, CharacterView.DieRuby); break;
                case 1: Cube(at, r * 0.86, c); break;
                case 2: CharacterView.TurnedDie(dc, at, r * 0.92, -0.3, 0.3, 0.4, CharacterView.DieGold); break;
                case 3: Four(at, r, c); break;
                default: Eight(at, r, c); break;
            }
            _glows.Add(new Glow(at, c, r * 1.9, 0.9 + 0.2 * k, k * 1.6, 0.20, 0.14));
            k++;
        }
        // small numbers that rise from them, as if thrown
        var rnd = new Random(20);
        for (int i = 0; i < 7; i++)
        {
            var c = beads[i % beads.Length];
            double x = pill.Left + pill.Width * (0.06 + 0.88 * rnd.NextDouble()), turn = rnd.NextDouble() * 360, s = 0.8 + 0.5 * rnd.NextDouble();
            Bit[] small = [new(Form.Bar, 0, 0, 4.6 * s, 4.6 * s, c, 0, 0, 0.9), new(Form.Dot, -1 * s, -1 * s, 0.55 * s, 0.55 * s, Colors.White), new(Form.Dot, 1 * s, 1 * s, 0.55 * s, 0.55 * s, Colors.White), new(Form.Dot, 0, 0, 0.55 * s, 0.55 * s, Colors.White)];
            _movers.Add(new Mover(small, 3.4 + rnd.NextDouble() * 2.5, rnd.NextDouble(), u => new Pose(x + 5 * Math.Sin(u * 5 + i), pill.Bottom + 14 + 46 * (1.55 * u * u - 0.55 * u) + 6, InOut(u, 0.12, 0.3), turn + 540 * u), 22));
        }

        void Bead(Point at, Color c) { dc.DrawEllipse(Solid(Blend(c, Colors.Black, 0.25)), null, at, 2, 2); dc.DrawEllipse(Solid(Blend(c, Colors.White, 0.35)), null, new Point(at.X - 0.5, at.Y - 0.6), 0.9, 0.8); }
        void Cube(Point at, double r, Color c)
        {
            double x = r * 0.87;
            Point top = new(at.X, at.Y - r), mid = at, low = new(at.X, at.Y + r), lt = new(at.X - x, at.Y - r / 2), rt = new(at.X + x, at.Y - r / 2), lb = new(at.X - x, at.Y + r / 2), rb = new(at.X + x, at.Y + r / 2);
            dc.DrawGeometry(Solid(Blend(c, Colors.White, 0.35)), null, Figure(top, rt, mid, lt));
            dc.DrawGeometry(Solid(c), null, Figure(lt, mid, low, lb));
            dc.DrawGeometry(Solid(Blend(c, Colors.Black, 0.3)), null, Figure(mid, rt, rb, low));
            Point On(Point o, Point a, Point b, double u, double v) => o + (a - o) * u + (b - o) * v;
            void Pip(Point p) => dc.DrawEllipse(Brushes.White, null, p, 0.95, 0.95);
            Pip(On(lt, top, mid, 0.5, 0.5));
            foreach (var (u, v) in new[] { (0.27, 0.27), (0.5, 0.5), (0.73, 0.73) }) Pip(On(lt, mid, lb, u, v));
            foreach (var (u, v) in new[] { (0.27, 0.27), (0.73, 0.27), (0.27, 0.73), (0.73, 0.73) }) Pip(On(mid, rt, low, u, v));
        }
        void Four(Point at, double r, Color c)
        {
            Point top = new(at.X, at.Y - r), l = new(at.X - r * 0.95, at.Y + r * 0.62), rr = new(at.X + r * 0.95, at.Y + r * 0.62), near = new(at.X + r * 0.16, at.Y + r * 0.92);
            dc.DrawGeometry(Solid(Blend(c, Colors.White, 0.22)), null, Figure(top, near, l));
            dc.DrawGeometry(Solid(Blend(c, Colors.Black, 0.25)), null, Figure(top, rr, near));
            dc.DrawLine(Stroke(Faint(Colors.White, 0.6), 0.5), top, near);
        }
        void Eight(Point at, double r, Color c)
        {
            Point top = new(at.X, at.Y - r), low = new(at.X, at.Y + r), l = new(at.X - r * 0.86, at.Y - r * 0.05), rr = new(at.X + r * 0.86, at.Y - r * 0.12), near = new(at.X - r * 0.12, at.Y + r * 0.2);
            dc.DrawGeometry(Solid(Blend(c, Colors.White, 0.38)), null, Figure(top, near, l));
            dc.DrawGeometry(Solid(Blend(c, Colors.White, 0.12)), null, Figure(top, rr, near));
            dc.DrawGeometry(Solid(Blend(c, Colors.Black, 0.12)), null, Figure(l, near, low));
            dc.DrawGeometry(Solid(Blend(c, Colors.Black, 0.35)), null, Figure(near, rr, low));
        }
    }

    // ---------------------------------------------------------------- rats

    /// <summary>A rat as a small picture that can be moved: from the side, looking right or left, its feet at 0.</summary>
    private static Bit[] SmallRat(double s, bool left, Color fur, bool hat = false)
    {
        double d = left ? -1 : 1;
        Color skin = Rgb(0xE8949E), dark = Rgb(0x120F16);
        var all = new List<Bit>
        {
            // the tail in three pieces, legs, body, head, ear, eye, nose
            new(Form.Bar, -d * 6.4 * s, -1.6 * s, 4.6 * s, 0.8 * s, skin, d * 14), new(Form.Bar, -d * 9.8 * s, -2.8 * s, 3.8 * s, 0.7 * s, skin, d * 26), new(Form.Bar, -d * 12.4 * s, -3.3 * s, 2.8 * s, 0.6 * s, skin, -d * 12),
            new(Form.Bar, -d * 2.6 * s, -0.6 * s, 1 * s, 1.8 * s, skin, d * 18), new(Form.Bar, d * 2.4 * s, -0.6 * s, 1 * s, 1.8 * s, skin, -d * 18),
            new(Form.Dot, -d * 0.8 * s, -3.1 * s, 4.8 * s, 2.7 * s, fur), new(Form.Dot, d * 3.6 * s, -3.4 * s, 2.7 * s, 2.0 * s, fur), new(Form.Dot, d * 5.6 * s, -2.8 * s, 1.7 * s, 1.1 * s, fur),
            new(Form.Dot, d * 2.7 * s, -5.5 * s, 1.45 * s, 1.55 * s, fur), new(Form.Dot, d * 2.8 * s, -5.4 * s, 0.85 * s, 0.95 * s, skin), new(Form.Dot, d * 4.7 * s, -3.8 * s, 0.5 * s, 0.55 * s, dark), new(Form.Dot, d * 7.2 * s, -2.8 * s, 0.5 * s, 0.45 * s, skin),
        };
        if (hat) { all.Add(new(Form.Bar, d * 2.4 * s, -8.2 * s, 2.6 * s, 2.8 * s, dark, 0, 0, 0.3)); all.Add(new(Form.Bar, d * 2.4 * s, -7.3 * s, 2.6 * s, 0.7 * s, Rgb(0xC83C3C), 0, 0, 0)); all.Add(new(Form.Bar, d * 2.4 * s, -6.7 * s, 4.6 * s, 0.7 * s, dark, 0, 0, 0.3)); }
        return [.. all];
    }

    private static readonly Color[] Furs = [Rgb(0x8C8694), Rgb(0x6E6876), Rgb(0xA89A92)];

    private void BuildRats(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        // a rope they run on, with a knot here and there
        Color rope = Rgb(0xB08A58);
        dc.DrawGeometry(null, Stroke(Blend(rope, Colors.Black, 0.4), 2.8), Along(line, 2.6, !Docked));
        dc.DrawGeometry(null, Stroke(rope, 1.7), Along(line, 2.3, !Docked));
        for (int i = 3; i < line.Count; i += 5) { var (p, n) = line[i]; var along = new Vector(-n.Y, n.X); dc.DrawLine(Stroke(Faint(Blend(rope, Colors.Black, 0.5), 0.8), 0.6), p + n * 1.6 - along * 0.9, p + n * 3.4 + along * 0.9); }
        void Draw(Bit[] picture, Point at) { foreach (var b in picture) DrawBit(dc, b with { X = b.X + at.X, Y = b.Y + at.Y }); }
        if (!NoStrands)
        {
            int k = 0;
            foreach (var (x, len) in Hanging(pill, 46, 8, 24, 9))
            {
                double y0 = pill.Bottom + 3, y = y0 + len;
                dc.DrawLine(Stroke(rope, 1), new Point(x, y0), new Point(x, y));
                if (k % 2 == 0)
                {
                    // cheese on a string
                    dc.DrawGeometry(Solid(Rgb(0xFFCE4A)), null, Figure(new(x - 8, y + 8), new(x + 8, y + 8), new(x + 6, y - 1)));
                    dc.DrawGeometry(Solid(Rgb(0xE8A92C)), null, Figure(new(x - 8, y + 8), new(x + 8, y + 8), new(x + 7.6, y + 5.6), new(x - 4.4, y + 6.2)));
                    foreach (var (dx, dy, r) in new[] { (2.6, 4.2, 1.2), (5.0, 2.2, 0.8), (-0.8, 5.4, 0.8) }) dc.DrawEllipse(Solid(Rgb(0xCF8E1E)), null, new Point(x + dx, y + dy), r, r);
                    _glows.Add(new Glow(new Point(x + 2, y + 4), Rgb(0xFFC23C), 15, 0.9 + k * 0.1, k, 0.24, 0.1));
                }
                else
                {
                    // one hangs by its tail and looks up
                    var fur = Furs[k % 3];
                    var tail = new StreamGeometry();
                    using (var c = tail.Open()) { c.BeginFigure(new Point(x, y - 3), false, false); c.BezierTo(new Point(x + 4, y), new Point(x - 3, y + 2), new Point(x, y + 5), true, true); }
                    tail.Freeze();
                    dc.DrawGeometry(null, Stroke(Rgb(0xE8949E), 1.3), tail);
                    dc.DrawEllipse(Solid(fur), null, new Point(x, y + 9.4), 3.4, 5);
                    dc.DrawEllipse(Solid(fur), null, new Point(x, y + 15), 3, 2.8);
                    foreach (int side in new[] { -1, 1 }) { dc.DrawEllipse(Solid(fur), null, new Point(x + side * 2.9, y + 13.4), 1.7, 1.7); dc.DrawEllipse(Solid(Rgb(0xE8949E)), null, new Point(x + side * 2.9, y + 13.4), 1, 1); dc.DrawEllipse(Solid(Rgb(0x120F16)), null, new Point(x + side * 1.2, y + 15.2), 0.55, 0.55); dc.DrawLine(Stroke(fur, 1.2), new Point(x + side * 2.6, y + 8), new Point(x + side * 4.6, y + 11)); }
                    dc.DrawEllipse(Solid(Rgb(0xE8949E)), null, new Point(x, y + 17.4), 0.7, 0.6);
                }
                k++;
            }
        }
        if (Docked)
        {
            // nothing over it: they look round its corners
            foreach (int side in new[] { -1, 1 }) Draw(SmallRat(1, side > 0, Furs[1]), new Point(side < 0 ? pill.Left - 12 : pill.Right + 12, pill.Bottom - 2));
            return;
        }
        // the family on the top of it: father and mother sit, the small ones chase one another there and back
        double top = pill.Top - 3.4;
        Draw(SmallRat(1.22, false, Furs[1], hat: true), new Point(pill.Left + Math.Min(46, pill.Width * 0.24), top));
        Draw(SmallRat(1.1, true, Furs[2]), new Point(pill.Right - Math.Min(40, pill.Width * 0.2), top));
        double from = pill.Left + pill.Height * 0.5, way = pill.Width - pill.Height;
        for (int i = 0; i < 3; i++)
            foreach (bool back in new[] { false, true })
            {
                int n = i;
                // seen on its half of the round only: there it runs to the right, back to the left
                _movers.Add(new Mover(SmallRat(0.72, back, Furs[(i + 1) % 3]), 17, (back ? 0.5 : 0) + n * 0.035, u =>
                {
                    double f = Math.Clamp(u / 0.42, 0, 1);
                    return new Pose(from + way * (back ? 1 - f : f), top - Math.Abs(Math.Sin(f * way / 7.5)) * 1.7, u < 0.42 ? InOut(f, 0.05, 0.05) : 0, (back ? -1 : 1) * 5 * Math.Sin(f * way / 7.5 * 2));
                }, 110));
            }
    }

    // ---------------------------------------------------------------- mushrooms

    private void BuildMushrooms(DrawingContext dc, List<(Point P, Vector N)> line, Rect pill)
    {
        Color[] caps = [Rgb(0x5AD8FF), Rgb(0xB47CFF), Rgb(0x6AF0B8), Rgb(0xFF8AD0)];
        var rnd = new Random(24);
        // moss along the rim, and a vine in it
        Color moss = Rgb(0x2E6B48);
        for (int i = 0; i < line.Count; i += 3)
        {
            var (p, n) = line[i];
            double r = 1.8 + rnd.NextDouble() * 1.7;
            dc.DrawEllipse(Solid(Blend(moss, i % 2 == 0 ? Rgb(0x57A86A) : Colors.Black, 0.35 * rnd.NextDouble())), null, p + n * (1.6 + rnd.NextDouble()), r, r * 0.85);
        }
        // they grow outwards from the rim
        void Grow(Point foot, Vector n, double s, Color c)
        {
            dc.PushTransform(new MatrixTransform(Turned(foot, AngleOf(n) + 90, s)));
            dc.DrawGeometry(Solid(Blend(c, Colors.White, 0.72)), null, Shape("M -1.5,0 C -0.8,-3 -1.4,-5 -1.3,-6.4 L 1.3,-6.4 C 1.4,-5 0.8,-3 1.5,0 Z"));
            var fill = new LinearGradientBrush(Blend(c, Colors.White, 0.35), Blend(c, Rgb(0x142040), 0.35), 90);
            fill.Freeze();
            dc.DrawGeometry(fill, null, Shape("M -5.4,-5.6 C -4.8,-11.6 4.8,-11.6 5.4,-5.6 C 3,-4.8 -3,-4.8 -5.4,-5.6 Z"));
            foreach (var (x, y, r) in new[] { (-2.4, -7.6, 0.8), (0.9, -8.8, 0.95), (3.1, -6.9, 0.65) }) dc.DrawEllipse(Solid(Faint(Colors.White, 0.85)), null, new Point(x, y), r, r * 0.8);
            dc.Pop();
            _glows.Add(new Glow(foot + n * (7.5 * s), c, 13 * s, 0.8 + rnd.NextDouble() * 0.7, rnd.NextDouble() * 6, 0.42, 0.28));
        }
        int k = 0;
        for (int i = 5; i < line.Count; i += 15 + rnd.Next(15))
        {
            var (p, n) = line[i];
            if (n.Y > 0.5) continue;   // under it vines hang
            var straight = n.Y < -0.9 ? n : new Vector(n.X, n.Y - 0.35);
            straight.Normalize();
            Grow(p + n * 1.6, straight, 0.62 + rnd.NextDouble() * 0.42, caps[k++ % caps.Length]);
        }
        if (!NoStrands)
            foreach (var (x, len) in Hanging(pill, 21, 7, 32, 15))
            {
                double y0 = pill.Bottom + 1, bend = 2 + rnd.NextDouble() * 3;
                double X(double y) => x + bend * Math.Sin(y / 11);
                var g = new StreamGeometry();
                using (var c = g.Open()) { c.BeginFigure(new Point(X(0), y0), false, false); for (double y = 2; y <= len; y += 2) c.LineTo(new Point(X(y), y0 + y), true, true); }
                g.Freeze();
                dc.DrawGeometry(null, Stroke(moss, 1.1), g);
                for (double y = 5; y < len; y += 5) dc.DrawEllipse(Solid(Rgb(0x4FA06A)), null, new Point(X(y) + (((int)y / 5) % 2 == 0 ? 2 : -2), y0 + y), 2, 1.2);
                var bud = caps[k++ % caps.Length];
                var end = new Point(X(len), y0 + len + 1.6);
                dc.DrawEllipse(Solid(Blend(bud, Colors.White, 0.4)), null, end, 1.7, 2.2);
                _glows.Add(new Glow(end, bud, 8.5, 1 + rnd.NextDouble(), rnd.NextDouble() * 6, 0.5, 0.35));
            }
        // fairies round it: a light between two wings
        for (int i = 0; i < 6; i++)
        {
            var c = i % 2 == 0 ? Rgb(0xFFF0A0) : Rgb(0xFFB8E8);
            double x0 = pill.Left + pill.Width * (i + 0.5) / 6, y0 = NoStrands ? pill.Top - 6 : pill.Bottom + 24 + 9 * (i % 3), wide = 20 + 8 * (i % 2), a = i * 1.9;
            Bit[] fairy = [new(Form.Light, 0, 0, 8, 8, c), new(Form.Bar, -1.9, -1.3, 1.5, 4, Faint(Colors.White, 0.55), -38), new(Form.Bar, 1.9, -1.3, 1.5, 4, Faint(Colors.White, 0.55), 38), new(Form.Dot, 0, 0, 1.1, 1.3, Colors.White)];
            _movers.Add(new Mover(fairy, 12 + i * 1.3, i * 0.17, u =>
            {
                double t = u * Math.Tau;
                return new Pose(x0 + wide * Math.Sin(t + a) + 5 * Math.Sin(3 * t), y0 + (NoStrands ? 3 : 11) * Math.Sin(2 * t + a) + 3 * Math.Sin(5 * t), 0.75 + 0.25 * Math.Sin(4 * t), 12 * Math.Cos(t + a));
            }, 48));
        }
    }
}
