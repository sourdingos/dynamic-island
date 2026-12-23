using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Views;

/// <summary>
/// Own: moving backgrounds in the mood of games, every thing in them made up here: an arena of magic and gold, a dungeon with
/// torches, a table with a map and dice, the cellar of a family of rats, a wood where the mushrooms shine. What stands still is
/// drawn once into a picture (<see cref="Standing"/>); only what moves is drawn with every step.
/// </summary>
public sealed partial class SeasonView
{
    // ---------------------------------------------------------------- what stands still

    private readonly (BitmapSource? Picture, Size For)[] _standing = new (BitmapSource?, Size)[2];   // of the open island, of the pill
    private string _standingOf = "";
    private Size _sizeSeen;
    private long _sizeSince;

    /// <summary>
    /// The part of a scene that doesn't move, as a picture made once for the island's size. While the island is on its way to
    /// another size the last picture stands at the bottom of it as it is: made anew for every frame it would hold the island up.
    /// </summary>
    private void Standing(DrawingContext dc, double w, double h, Action<DrawingContext> draw)
    {
        if (_standingOf != _kind) { _standing[0] = _standing[1] = default; _standingOf = _kind; }
        var size = new Size(Math.Ceiling(w), Math.Ceiling(h));
        long now = Environment.TickCount64;
        if (size != _sizeSeen) (_sizeSeen, _sizeSince) = (size, now);
        ref var had = ref _standing[Compact ? 1 : 0];
        bool there = now - _sizeSince > 130 || Still;
        if (had.Picture == null && !there) { draw(dc); return; }
        if (had.Picture == null || had.For != size && there)
        {
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var v = new DrawingVisual();
            using (var on = v.RenderOpen()) draw(on);
            var made = new RenderTargetBitmap(Math.Max(1, (int)(size.Width * k)), Math.Max(1, (int)(size.Height * k)), 96 * k, 96 * k, PixelFormats.Pbgra32);
            made.Render(v);
            made.Freeze();
            had = (made, size);
        }
        var (pw, ph) = (had.For.Width, had.For.Height);
        bool near = Math.Abs(w - pw) < pw * 0.15 && Math.Abs(h - ph) < ph * 0.15;
        dc.DrawImage(had.Picture, near ? new Rect(0, 0, w, h) : new Rect((w - pw) / 2, h - ph, pw, ph));
    }

    private static Geometry Outlined(Action<StreamGeometryContext> draw)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) draw(c);
        g.Freeze();
        return g;
    }

    private static Geometry Corners(params Point[] p) => Outlined(c => { c.BeginFigure(p[0], true, true); foreach (var q in p.Skip(1)) c.LineTo(q, true, true); });

    // ---------------------------------------------------------------- an arena of magic and gold

    private static readonly Color ArenaGold = C(0xE8, 0xBE, 0x62), ArenaBlue = C(0x54, 0xD8, 0xFF), ArenaNight = C(0x0C, 0x20, 0x3E);

    private void DrawArena(DrawingContext dc, double w, double h)
    {
        double floor = Compact ? h * 0.92 : h - Math.Clamp(h * 0.13, 26, 54);
        Standing(dc, w, h, on =>
        {
            on.DrawRectangle(Sky(Color.FromArgb(0xB0, 0x0A, 0x1C, 0x40), Color.FromArgb(0xE0, 0x04, 0x0C, 0x1A)), null, new Rect(0, 0, w, h));
            // spires far away, standing closer to the edges
            var rnd = new Random(5);
            int n = Compact ? 8 : 16;
            for (int layer = 0; layer < 2; layer++)
                for (int i = 0; i < n; i++)
                {
                    double u = (i + rnd.NextDouble() * 0.7) / n, aside = Math.Abs(u - 0.5) * 2, tall = (Compact ? h * 0.62 : Math.Min(h * 0.44, 190)) * (0.25 + 0.75 * aside) * (0.6 + 0.4 * rnd.NextDouble()) * (layer == 0 ? 1 : 0.62), half = tall * (0.075 + 0.05 * rnd.NextDouble());
                    double x = u * w;
                    var c = layer == 0 ? C(0x12, 0x2C, 0x52) : C(0x0A, 0x1A, 0x34);
                    on.DrawGeometry(Tone(c, 0.9), null, Corners(new(x, floor - tall), new(x + half, floor - tall * 0.62), new(x + half * 0.8, floor + 4), new(x - half * 0.8, floor + 4), new(x - half, floor - tall * 0.55)));
                    // its lit side
                    on.DrawGeometry(Tone(layer == 0 ? C(0x2C, 0x5A, 0x8C) : C(0x1C, 0x3C, 0x66), 0.55), null, Corners(new(x, floor - tall), new(x + half, floor - tall * 0.62), new(x + half * 0.8, floor + 4), new(x + half * 0.15, floor + 4)));
                }
            on.DrawRectangle(Sky(Color.FromArgb(0xE8, 0x08, 0x16, 0x2C), Color.FromArgb(0xF0, 0x04, 0x0A, 0x16)), null, new Rect(0, floor, w, h - floor + 1));
            on.DrawRectangle(Tone(ArenaGold, 0.55), null, new Rect(0, floor - 0.5, w, 1));
            if (Compact) return;
            // gold in the upper corners: angles one in another, and a stone
            foreach (int side in new[] { 0, 1 })
            {
                double X(double x) => side == 0 ? x : w - x;
                for (int i = 0; i < 3; i++)
                {
                    double o = 15 + i * 5, len = 74 - i * 20;
                    on.DrawGeometry(null, Line(ArenaGold, 0.42 - 0.10 * i, 1.1), Outlined(c => { c.BeginFigure(new Point(X(o), 24 + o + len * 0.6), false, false); c.LineTo(new Point(X(o), 6 + o), true, false); c.LineTo(new Point(X(o + 7), o - 1), true, false); c.LineTo(new Point(X(o + len), o - 1), true, false); }));
                }
                on.DrawGeometry(Tone(ArenaBlue, 0.7), Line(ArenaGold, 0.8, 1), Corners(new(X(21), 13), new(X(25), 19), new(X(21), 25), new(X(17), 19)));
            }
        });
        double glow = 0.7 + 0.3 * Math.Sin(_t * 1.1);
        // the circle on the floor, its signs going round
        var mid = new Point(w / 2, floor + (Compact ? 0 : (h - floor) * 0.42));
        double rx = Compact ? w * 0.34 : Math.Min(w * 0.36, 230), ry = Compact ? 4.5 : rx * 0.13;
        dc.DrawEllipse(SoftLight(ArenaBlue, (Compact ? 0.40 : 0.34) * glow), null, mid, rx * 1.15, Compact ? h * 0.5 : ry * 3.4);
        foreach (double k in Compact ? [1.0] : new[] { 1.0, 0.80, 0.46 })
            dc.DrawEllipse(null, Line(k == 0.80 ? ArenaGold : ArenaBlue, 0.65 * glow, k == 1 ? 1.4 : 0.9), mid, rx * k, ry * k);
        if (!Compact)
        {
            Point On(double a, double k) => new(mid.X + rx * k * Math.Cos(a), mid.Y + ry * k * Math.Sin(a));
            for (int i = 0; i < 18; i++)
            {
                double a = i * Math.Tau / 18 + _t * 0.12;
                var ink = Line(ArenaGold, (0.45 + 0.35 * Wave(_t * 1.6 + i * 1.7)) * glow, 1.1);
                // a sign: three strokes, no two of them alike
                dc.DrawLine(ink, On(a, 0.84), On(a + 0.035 * ((i * 5 % 3) - 1), 0.95));
                dc.DrawLine(ink, On(a + 0.05, 0.86 + 0.03 * (i * 7 % 3)), On(a + 0.09, 0.95 - 0.02 * (i % 3)));
                if (i % 2 == 0) dc.DrawLine(ink, On(a, 0.89), On(a + 0.08, 0.90));
            }
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.Tau / 8 - _t * 0.09, b = (i + 3) * Math.Tau / 8 - _t * 0.09;
                dc.DrawLine(Line(ArenaBlue, 0.34 * glow, 0.9), On(a, 0.46), On(b, 0.46));
            }
        }
        // stones hanging in the air
        int stones = Compact ? 2 : 5;
        for (int i = 0; i < stones; i++)
        {
            double u = Compact ? (i == 0 ? 0.10 : 0.90) : new[] { 0.07, 0.93, 0.17, 0.84, 0.955 }[i], s = Compact ? 4.2 : new[] { 13.0, 11, 7.5, 8, 6 }[i];
            var at = new Point(w * u, (Compact ? h * 0.42 : h * new[] { 0.60, 0.52, 0.74, 0.72, 0.36 }[i]) + (Compact ? 1.4 : 5) * Math.Sin(_t * 0.9 + i * 1.9));
            double turn = Math.Sin(_t * 0.6 + i) * 0.35;
            dc.DrawEllipse(SoftLight(ArenaBlue, 0.42 * glow), null, at, s * 2.4, s * 2.6);
            Point P2(double x, double y) => new(at.X + s * x, at.Y + s * y);
            dc.DrawGeometry(Tone(C(0x2A, 0x8C, 0xD8), 0.95), null, Corners(P2(0, -1.5), P2(0.62, -0.15), P2(0, 1.35), P2(-0.62, -0.15)));
            dc.DrawGeometry(Tone(C(0x9C, 0xEC, 0xFF), 0.9), null, Corners(P2(0, -1.5), P2(turn, -0.1), P2(-0.62, -0.15)));
            dc.DrawGeometry(Tone(C(0x5C, 0xC4, 0xF4), 0.9), null, Corners(P2(turn, -0.1), P2(0, 1.35), P2(-0.62, -0.15)));
        }
        // sparks going up from the circle, blue and gold
        for (int i = 0; i < (Compact ? 9 : _motes.Length); i++)
        {
            var m = _motes[i];
            double age = Frac(m.Y + _t * 0.09 * m.Pace * (Compact ? 1.8 : 1)), a = m.Phase + _t * 0.25;
            var at = new Point(mid.X + rx * (0.3 + 0.75 * m.X) * Math.Cos(a), mid.Y - age * h * (Compact ? 0.9 : 0.62));
            double shine = Math.Sin(age * Math.PI) * (0.6 + 0.4 * Math.Sin(_t * 5 * m.Pace + m.Phase));
            dc.DrawEllipse(Tone(m.Hue > 0.6 ? ArenaGold : ArenaBlue, shine), null, at, 0.7 + m.Size * 0.9, 0.9 + m.Size * 1.2);
        }
    }

    // ---------------------------------------------------------------- a dungeon

    private static readonly Color Fire = C(0xFF, 0x7A, 0x22), FireHeart = C(0xFF, 0xD8, 0x7A);

    private void DrawDungeon(DrawingContext dc, double w, double h)
    {
        double stone = Compact ? 9 : 26;
        Standing(dc, w, h, on =>
        {
            on.DrawRectangle(Tone(C(0x0C, 0x0A, 0x0A), 1), null, new Rect(0, 0, w, h));
            var rnd = new Random(9);
            // a wall of blocks, no two of a size, darker towards the middle, where the words are
            int row = 0;
            for (double y = Compact ? 0 : -8; y < h; y += stone, row++)
                for (double x = -rnd.NextDouble() * stone * 2; x < w;)
                {
                    double wide = stone * (1.3 + rnd.NextDouble() * 1.5), aside = Math.Abs((x + wide / 2) / w - 0.5) * 2, v = 0.62 + 0.38 * rnd.NextDouble();
                    double light = (0.42 + 0.58 * aside) * v;
                    var c = Color.FromRgb((byte)(0x3A * light), (byte)(0x32 * light), (byte)(0x2E * light));
                    on.DrawRoundedRectangle(Tone(c, 1), null, new Rect(x + 0.8, y + 0.8, wide - 1.6, stone - 1.6), Compact ? 1.4 : 3.2, Compact ? 1.4 : 3.2);
                    on.DrawLine(Line(Color.FromRgb((byte)(0x74 * light), (byte)(0x66 * light), (byte)(0x5C * light)), 0.55, Compact ? 0.6 : 1), new Point(x + 3, y + 1.6), new Point(x + wide - 4, y + 1.6));
                    if (!Compact && rnd.NextDouble() < 0.16)
                    {
                        // a crack
                        double cx = x + wide * (0.3 + 0.4 * rnd.NextDouble());
                        on.DrawGeometry(null, Line(Colors.Black, 0.55, 1), Outlined(g => { g.BeginFigure(new Point(cx, y + 3), false, false); g.LineTo(new Point(cx + 3, y + stone * 0.4), true, true); g.LineTo(new Point(cx - 1, y + stone * 0.6), true, true); g.LineTo(new Point(cx + 4, y + stone * 0.85), true, true); }));
                    }
                    x += wide;
                }
            if (Compact) return;
            // a way down, barred
            double gw = Math.Clamp(w * 0.10, 44, 66), gh = Math.Clamp(h * 0.24, 58, 96), gx = w * 0.5 - gw / 2;
            var arch = Outlined(g => { g.BeginFigure(new Point(gx, h + 2), true, true); g.LineTo(new Point(gx, h - gh + gw / 2), true, false); g.ArcTo(new Point(gx + gw, h - gh + gw / 2), new Size(gw / 2, gw / 2), 0, false, SweepDirection.Clockwise, true, false); g.LineTo(new Point(gx + gw, h + 2), true, false); });
            on.DrawGeometry(Tone(C(0x04, 0x03, 0x04), 1), Line(C(0x4A, 0x40, 0x3A), 0.9, 5), arch);
            on.DrawGeometry(null, Line(C(0x20, 0x1B, 0x19), 1, 1.4), arch);
            // moss at the foot of the wall
            for (int i = 0; i < 26; i++) { double x = rnd.NextDouble() * w; on.DrawEllipse(Tone(C(0x3A, 0x4C, 0x26), 0.30), null, new Point(x, h - rnd.NextDouble() * 5), 6 + rnd.NextDouble() * 14, 3 + rnd.NextDouble() * 5); }
        });
        double Flicker(int i) => 0.76 + 0.13 * Math.Sin(_t * 9.1 + i * 2.7) + 0.08 * Math.Sin(_t * 17.3 + i) + 0.05 * Math.Sin(_t * 31);
        if (!Compact)
        {
            // someone is behind the bars: two eyes now and then
            double gw = Math.Clamp(w * 0.10, 44, 66), gh = Math.Clamp(h * 0.24, 58, 96), gx = w * 0.5 - gw / 2, watch = Frac(_t / 13);
            dc.DrawEllipse(SoftLight(C(0xC8, 0x1E, 0x14), 0.30 + 0.08 * Math.Sin(_t * 1.3)), null, new Point(w / 2, h + 4), gw * 0.7, gh * 0.55);
            if (watch is > 0.3 and < 0.62 && Frac(_t * 0.31) > 0.05)
                foreach (int side in new[] { -1, 1 }) dc.DrawEllipse(Tone(C(0xFF, 0x4A, 0x32), 0.95), null, new Point(w / 2 + side * 5.5 + 3 * Math.Sin(_t * 0.5), h - gh * 0.44), 1.9, 1.2);
            for (int i = 0; i < 5; i++) dc.DrawLine(Line(C(0x5C, 0x54, 0x50), 0.85, 2.2), new Point(gx + gw * (i + 0.5) / 5, h - gh + gw * (0.5 - 0.5 * Math.Sqrt(Math.Max(0, 1 - Math.Pow((i + 0.5) / 2.5 - 1, 2))))), new Point(gx + gw * (i + 0.5) / 5, h));
        }
        // a torch on each side
        foreach (int side in new[] { 0, 1 })
        {
            var at = new Point(side == 0 ? (Compact ? 13 : 24) : w - (Compact ? 13 : 24), Compact ? h * 0.60 : h * 0.46);
            double f = Flicker(side), s = Compact ? 0.42 : 1;
            dc.DrawEllipse(SoftLight(Fire, 0.50 * f), null, at, 120 * s, (Compact ? 60 : 130) * s);
            dc.DrawEllipse(SoftLight(FireHeart, 0.34 * f), null, at, 52 * s, 56 * s);
            if (!Compact)
            {
                dc.DrawLine(Line(C(0x5A, 0x4A, 0x40), 1, 4), new Point(at.X, at.Y + 10), new Point(at.X, at.Y + 32));
                dc.DrawLine(Line(C(0x8A, 0x78, 0x68), 1, 2.4), new Point(at.X - 6, at.Y + 11), new Point(at.X + 6, at.Y + 11));
            }
            for (int tongue = 0; tongue < 3; tongue++)
            {
                double tall = (15 - tongue * 4) * s * (0.85 + 0.3 * Math.Sin(_t * (11 + tongue * 3) + side * 2 + tongue)), half = (6 - tongue * 1.6) * s, lean = Math.Sin(_t * (6 + tongue) + side) * 2.4 * s, foot = at.Y + 9 * s;
                dc.DrawGeometry(Tone(tongue switch { 0 => Fire, 1 => C(0xFF, 0xB0, 0x3C), _ => C(0xFF, 0xF0, 0xB4) }, 0.95), null, Outlined(g =>
                {
                    g.BeginFigure(new Point(at.X + lean, foot - tall * 1.35), true, true);
                    g.QuadraticBezierTo(new Point(at.X + half * 1.7, foot - tall * 0.4), new Point(at.X + half * 0.5, foot), true, false);
                    g.LineTo(new Point(at.X - half * 0.5, foot), true, false);
                    g.QuadraticBezierTo(new Point(at.X - half * 1.7, foot - tall * 0.4), new Point(at.X + lean, foot - tall * 1.35), true, false);
                }));
            }
        }
        // ash and sparks from the torches
        for (int i = 0; i < (Compact ? 10 : _motes.Length); i++)
        {
            var m = _motes[i];
            double age = Frac(m.Y + _t * 0.12 * m.Pace * (Compact ? 1.8 : 1)), from = i % 2 == 0 ? (Compact ? 13 : 24) : w - (Compact ? 13 : 24), way = (i % 2 == 0 ? 1 : -1) * (Compact ? 40 : 130) * m.X;
            var at = new Point(from + way * age + (Compact ? 3 : 10) * Math.Sin(_t * 1.7 * m.Pace + m.Phase), (Compact ? h * 0.55 : h * 0.44) - age * h * (Compact ? 0.6 : 0.42) + (m.Hue > 0.7 ? age * age * h * 0.5 : 0));
            double shine = (1 - age) * (0.6 + 0.4 * Math.Sin(_t * 10 * m.Pace + m.Phase));
            dc.DrawEllipse(Tone(age < 0.4 ? C(0xFF, 0xD0, 0x70) : C(0xFF, 0x70, 0x30), shine), null, at, 0.6 + 0.8 * m.Size, 0.6 + 0.8 * m.Size);
        }
        // mist over the floor
        for (int i = 0; i < 3; i++)
            dc.DrawEllipse(SoftLight(C(0xB4, 0xA8, 0xA0), 0.10), null, new Point(w * (0.2 + 0.3 * i + 0.09 * Math.Sin(_t * 0.17 + i * 2)), h), w * 0.28, Compact ? 8 : 26);
    }

    // ---------------------------------------------------------------- a table with a map

    private static readonly Color MapInk = C(0xD8, 0xB0, 0x78);

    /// <summary>The way on the map, in parts of the island: from the village over the hills to the cross.</summary>
    private static Point MapWay(double u, double w, double h) => new(w * (0.10 + 0.70 * u), h * (0.80 - 0.13 * Math.Sin(u * Math.PI * 1.15) + 0.045 * Math.Sin(u * 13)));

    private void DrawTabletop(DrawingContext dc, double w, double h)
    {
        Standing(dc, w, h, on =>
        {
            // planks, and on them an old map, all of it dark: words lie over it
            on.DrawRectangle(Sky(C(0x24, 0x15, 0x0C), C(0x17, 0x0D, 0x08)), null, new Rect(0, 0, w, h));
            var rnd = new Random(12);
            double plank = Compact ? 12 : 44;
            for (double y = plank * 0.6; y < h; y += plank)
            {
                on.DrawLine(Line(Colors.Black, 0.5, 1.6), new Point(0, y), new Point(w, y));
                on.DrawLine(Line(C(0x6A, 0x46, 0x2A), 0.35, 0.8), new Point(0, y + 1.4), new Point(w, y + 1.4));
                for (int i = 0; i < (Compact ? 3 : 7); i++) { double x = rnd.NextDouble() * w; on.DrawLine(Line(C(0x5A, 0x3A, 0x22), 0.3, 0.8), new Point(x, y + plank * (0.3 + 0.5 * rnd.NextDouble())), new Point(x + 30 + 60 * rnd.NextDouble(), y + plank * (0.3 + 0.5 * rnd.NextDouble()))); }
            }
            double inset = Compact ? 5 : 16;
            var sheet = Outlined(g =>
            {
                // its edges are worn
                double Wear() => (rnd.NextDouble() - 0.5) * (Compact ? 1.6 : 6);
                g.BeginFigure(new Point(inset, inset), true, true);
                for (double x = inset; x < w - inset; x += Compact ? 9 : 22) g.LineTo(new Point(x, inset + Wear()), true, true);
                for (double y = inset; y < h - inset; y += Compact ? 9 : 22) g.LineTo(new Point(w - inset + Wear(), y), true, true);
                for (double x = w - inset; x > inset; x -= Compact ? 9 : 22) g.LineTo(new Point(x, h - inset + Wear()), true, true);
                for (double y = h - inset; y > inset; y -= Compact ? 9 : 22) g.LineTo(new Point(inset + Wear(), y), true, true);
            });
            on.DrawGeometry(Sky(Color.FromArgb(0xFF, 0x3E, 0x2B, 0x19), Color.FromArgb(0xFF, 0x33, 0x22, 0x13)), Line(C(0x7A, 0x58, 0x36), 0.6, 1), sheet);
            if (Compact)
            {
                for (int i = 0; i < 9; i++) { double x = w * (0.08 + 0.1 * i), t = 4 + 3 * rnd.NextDouble(); on.DrawGeometry(null, Line(MapInk, 0.28, 0.8), Outlined(g => { g.BeginFigure(new Point(x - t, h * 0.42), false, false); g.LineTo(new Point(x, h * 0.42 - t), true, true); g.LineTo(new Point(x + t, h * 0.42), true, true); })); }
                return;
            }
            var ink = Line(MapInk, 0.34, 1.1);
            // a coast with its water lines
            for (int i = 0; i < 4; i++)
                on.DrawGeometry(null, Line(MapInk, 0.34 - 0.08 * i, i == 0 ? 1.4 : 0.8), Outlined(g =>
                {
                    for (double u = 0; u <= 1.001; u += 0.02)
                    {
                        var p = new Point(w * (0.62 + 0.40 * u) + i * 4.5, 30 - i * 4.5 + h * (0.30 * u * u + 0.02 * Math.Sin(u * 17)));
                        if (u == 0) g.BeginFigure(p, false, false); else g.LineTo(p, true, true);
                    }
                }));
            // hills, firs, a village
            foreach (var (x, y, s) in new[] { (0.40, 0.60, 13.0), (0.44, 0.585, 17), (0.49, 0.60, 12), (0.53, 0.615, 9), (0.80, 0.52, 11), (0.84, 0.535, 8) })
            {
                on.DrawGeometry(null, ink, Outlined(g => { g.BeginFigure(new Point(w * x - s, h * y), false, false); g.LineTo(new Point(w * x, h * y - s * 1.2), true, true); g.LineTo(new Point(w * x + s, h * y), true, true); }));
                on.DrawLine(Line(MapInk, 0.2, 0.9), new Point(w * x + s * 0.15, h * y - s * 0.8), new Point(w * x + s * 0.45, h * y - s * 0.1));
            }
            for (int i = 0; i < 11; i++)
            {
                double x = w * (0.20 + 0.012 * i + 0.02 * rnd.NextDouble()), y = h * (0.60 + 0.07 * rnd.NextDouble()), s = 5 + 3 * rnd.NextDouble();
                on.DrawGeometry(Tone(MapInk, 0.16), Line(MapInk, 0.3, 0.8), Corners(new(x, y - s * 1.7), new(x + s * 0.6, y), new(x - s * 0.6, y)));
            }
            foreach (var (dx, dy) in new[] { (0.0, 0.0), (15, 5), (-13, 7) })
            {
                var p = new Point(w * 0.10 + dx, h * 0.80 - 13 + dy);
                on.DrawRectangle(null, ink, new Rect(p.X - 4, p.Y, 8, 6));
                on.DrawGeometry(Tone(MapInk, 0.2), ink, Corners(new(p.X - 5.5, p.Y), new(p.X, p.Y - 5), new(p.X + 5.5, p.Y)));
            }
            // the winds' rose
            var rose = new Point(w - 58, h * 0.30);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4, far = i % 2 == 0 ? 21 : 12;
                Point Q(double b, double r) => new(rose.X + Math.Cos(b) * r, rose.Y + Math.Sin(b) * r);
                on.DrawGeometry(Tone(MapInk, i % 2 == 0 ? 0.30 : 0.16), Line(MapInk, 0.36, 0.7), Corners(Q(a, far), Q(a + 0.4, 5), rose, Q(a - 0.4, 5)));
            }
            on.DrawEllipse(null, Line(MapInk, 0.3, 0.8), rose, 15, 15);
        });
        // a candle somewhere on the left
        double flame = 0.8 + 0.12 * Math.Sin(_t * 7.3) + 0.08 * Math.Sin(_t * 12.9);
        dc.DrawEllipse(SoftLight(C(0xFF, 0xB4, 0x5A), 0.30 * flame), null, new Point(Compact ? 6 : 0, Compact ? h * 0.5 : h * 0.12), Compact ? 70 : 230, Compact ? 40 : 190);
        // the party goes its way, a dash after a dash
        double gone = Compact ? 1 : Math.Clamp(Frac(_t / 46) * 1.18, 0, 1);
        int dashes = Compact ? 16 : 46;
        if (!Compact)
        {
            for (int i = 0; i < dashes; i++)
            {
                double u = i / (double)dashes;
                if (u > gone) break;
                var a = MapWay(u, w, h); var b = MapWay(u + 0.5 / dashes, w, h);
                dc.DrawLine(Line(C(0xE8, 0x5A, 0x46), 0.62, 1.7), a, b);
            }
            var end = MapWay(1, w, h);
            double pulse = gone >= 1 ? 1 : 0.55;
            foreach (int s in new[] { -1, 1 }) dc.DrawLine(Line(C(0xE8, 0x5A, 0x46), pulse, 2.6), new Point(end.X - 5, end.Y - 5 * s), new Point(end.X + 5, end.Y + 5 * s));
            var now = MapWay(gone, w, h);
            dc.DrawEllipse(SoftLight(C(0xFF, 0xD0, 0x80), 0.6), null, now, 9, 9);
            dc.DrawEllipse(Tone(C(0xFF, 0xE6, 0xB4), 1), null, now, 2.2, 2.2);
        }
        // dice, turning over from one side to another
        void Dice(Point at, double r, Brush[] of, double seed)
        {
            double u = _t * 0.16 + seed, step = Math.Floor(u), go = Math.Clamp((u - step) / 0.22, 0, 1), ease = step + go * go * (3 - 2 * go), hop = Math.Sin(go * Math.PI) * r * 0.55;
            dc.DrawEllipse(Tone(Colors.Black, 0.35), null, new Point(at.X + 1, at.Y + r * 0.95), r * 0.9, r * 0.22);
            CharacterView.TurnedDie(dc, new Point(at.X, at.Y - hop), r, ease * 1.26, ease * 0.94, ease * 0.4, of, Compact ? 0.7 : 0.86);
        }
        // between the capsule's parts, not under them
        if (Compact) { Dice(new Point(w * 0.76, h * 0.55), 6, CharacterView.DieRuby, 0); Dice(new Point(w * 0.27, h * 0.58), 5, CharacterView.DieSea, 0.45); return; }
        Dice(new Point(w - 44, h - 42), 19, CharacterView.DieRuby, 0);
        Dice(new Point(w - 86, h - 30), 11, CharacterView.DieGold, 0.35);
        Dice(new Point(32, h * 0.52), 13, CharacterView.DieSea, 0.7);
    }

    // ---------------------------------------------------------------- a family of rats at home

    private static readonly Color RatDark = C(0x4C, 0x46, 0x52), RatSkin = C(0xE2, 0x92, 0x9C);

    /// <summary>A rat from the side, looking right (or left), its feet on this point; size: its height at the shoulders.</summary>
    private void Rat(DrawingContext dc, double x, double y, double s, double step, bool left, Color fur, int hat = 0, bool sits = false)
    {
        dc.PushTransform(new MatrixTransform(left ? -s : s, 0, 0, s, x, y));
        double run = Math.Sin(step), bob = sits ? 0 : Math.Abs(Math.Sin(step)) * 0.05;
        // the tail, in a wave behind
        dc.DrawGeometry(null, Line(RatSkin, 1, 0.13), Outlined(g =>
        {
            g.BeginFigure(new Point(-0.95, -0.35), false, false);
            g.BezierTo(new Point(-1.5, -0.1 + 0.16 * run), new Point(-1.8, -0.75 - 0.2 * run), new Point(-2.45, -0.42 + 0.22 * run), true, true);
        }));
        var body = Tone(fur, 1);
        if (!sits)
            foreach (var (fx, phase) in new[] { (-0.62, 0.0), (-0.42, 2.1), (0.52, 1.1), (0.72, 3.2) })
                dc.DrawLine(Line(RatSkin, 1, 0.13), new Point(fx, -0.28), new Point(fx + 0.24 * Math.Sin(step + phase), -0.02 - 0.1 * Math.Max(0, Math.Cos(step + phase))));
        dc.PushTransform(new TranslateTransform(0, -bob));
        dc.DrawGeometry(body, null, Outlined(g =>
        {
            // back, brow, snout, belly
            g.BeginFigure(new Point(-1.05, -0.3), true, true);
            g.BezierTo(new Point(-1.1, -1.05), new Point(-0.3, sits ? -1.35 : -1.12), new Point(0.35, sits ? -1.2 : -0.98), true, true);
            g.BezierTo(new Point(0.75, sits ? -1.3 : -1.12), new Point(1.1, sits ? -1.05 : -0.85), new Point(1.55, sits ? -0.72 : -0.5), true, true);
            g.BezierTo(new Point(1.45, -0.34), new Point(1.0, -0.3), new Point(0.7, -0.24), true, true);
            g.BezierTo(new Point(0.2, -0.06), new Point(-0.7, -0.04), new Point(-1.05, -0.3), true, true);
        }));
        double hy = sits ? -0.2 : 0;
        dc.DrawEllipse(Tone(RatSkin, 0.9), Line(fur, 1, 0.12), new Point(0.62, -1.08 + hy), 0.25, 0.28);
        bool blink = Frac(_t * 0.23 + s) > 0.965;
        if (!blink) { dc.DrawEllipse(Tone(C(0x0C, 0x0A, 0x10), 1), null, new Point(1.02, -0.78 + hy), 0.105, 0.115); dc.DrawEllipse(Brushes.White, null, new Point(1.05, -0.82 + hy), 0.036, 0.036); }
        dc.DrawEllipse(Tone(RatSkin, 1), null, new Point(1.55, -0.52 + hy), 0.085, 0.075);
        dc.DrawLine(Line(Colors.White, 0.35, 0.03), new Point(1.4, -0.48 + hy), new Point(1.85, -0.38 + hy));
        dc.DrawLine(Line(Colors.White, 0.35, 0.03), new Point(1.4, -0.50 + hy), new Point(1.9, -0.55 + hy));
        if (hat == 1)
        {
            // father's hat
            dc.DrawRoundedRectangle(Tone(C(0x1A, 0x16, 0x1E), 1), null, new Rect(0.30, -1.85 + hy, 0.52, 0.55), 0.06, 0.06);
            dc.DrawRectangle(Tone(C(0xC2, 0x3A, 0x3A), 1), null, new Rect(0.30, -1.45 + hy, 0.52, 0.12));
            dc.DrawRoundedRectangle(Tone(C(0x1A, 0x16, 0x1E), 1), null, new Rect(0.12, -1.35 + hy, 0.88, 0.10), 0.05, 0.05);
        }
        else if (hat == 2)
        {
            // mother's bow
            var pink = Tone(C(0xFF, 0x7A, 0xA8), 1);
            dc.DrawGeometry(pink, null, Corners(new(0.42, -1.28 + hy), new(0.08, -1.5 + hy), new(0.08, -1.08 + hy)));
            dc.DrawGeometry(pink, null, Corners(new(0.42, -1.28 + hy), new(0.76, -1.5 + hy), new(0.76, -1.08 + hy)));
            dc.DrawEllipse(Tone(C(0xD8, 0x4A, 0x80), 1), null, new Point(0.42, -1.28 + hy), 0.1, 0.1);
        }
        dc.Pop();
        dc.Pop();
    }

    private void DrawCellar(DrawingContext dc, double w, double h)
    {
        double floor = Compact ? h - 4 : h - Math.Clamp(h * 0.075, 16, 26);
        double holeX = Compact ? w - 24 : w - 84, holeR = Compact ? 7 : 24;
        Geometry hole = Outlined(g => { g.BeginFigure(new Point(holeX - holeR, floor), true, true); g.LineTo(new Point(holeX - holeR, floor - holeR * 0.7), true, false); g.ArcTo(new Point(holeX + holeR, floor - holeR * 0.7), new Size(holeR, holeR), 0, false, SweepDirection.Clockwise, true, false); g.LineTo(new Point(holeX + holeR, floor), true, false); });
        Standing(dc, w, h, on =>
        {
            on.DrawRectangle(Sky(C(0x1C, 0x13, 0x14), C(0x2A, 0x1A, 0x14)), null, new Rect(0, 0, w, h));
            var rnd = new Random(21);
            // brick showing here and there through old plaster
            double bh = Compact ? 6 : 13, bw = bh * 2.3;
            for (int k = 0; k < (Compact ? 5 : 9); k++)
            {
                double px = rnd.NextDouble() * w, py = rnd.NextDouble() * floor * 0.9;
                for (int i = 0; i < 9; i++)
                {
                    int row = (int)Math.Round(py / bh) + i / 3;
                    double x = Math.Round(px / bw) * bw + (i % 3) * bw + (row % 2 == 0 ? 0 : bw / 2) - bw, y = row * bh;
                    if (rnd.NextDouble() < 0.25 || y + bh > floor) continue;
                    on.DrawRoundedRectangle(Tone(rnd.NextDouble() < 0.5 ? C(0x5A, 0x30, 0x24) : C(0x4A, 0x28, 0x20), 0.55), null, new Rect(x + 0.7, y + 0.7, bw - 1.4, bh - 1.4), 1.2, 1.2);
                }
            }
            on.DrawRectangle(Sky(C(0x3A, 0x26, 0x18), C(0x22, 0x15, 0x0E)), null, new Rect(0, floor, w, h - floor + 1));
            on.DrawRectangle(Tone(C(0x7A, 0x54, 0x36), 0.7), null, new Rect(0, floor - 0.5, w, 1.2));
            if (Compact) { on.DrawGeometry(Tone(C(0xFF, 0xC4, 0x6A), 0.95), null, hole); return; }
            for (double x = 30; x < w; x += 74) on.DrawLine(Line(Colors.Black, 0.4, 1), new Point(x, floor), new Point(x - 9, h));
            // a shelf with jars and a cheese
            double sy = h * 0.36, sx = 14, sw = Math.Min(w * 0.17, 104);
            on.DrawRectangle(Tone(C(0x5A, 0x3C, 0x26), 0.85), null, new Rect(sx, sy, sw, 4.5));
            foreach (var (x, tall, c) in new[] { (8.0, 17.0, C(0x7C, 0xA8, 0x6A)), (25, 13, C(0xC2, 0x5A, 0x4A)), (41, 20, C(0x6A, 0x8C, 0xB4)) })
            {
                on.DrawRoundedRectangle(Tone(c, 0.42), Line(Colors.White, 0.16, 0.8), new Rect(sx + x, sy - tall, 12, tall), 3, 3);
                on.DrawRectangle(Tone(C(0xB4, 0x92, 0x6A), 0.6), null, new Rect(sx + x + 1.5, sy - tall - 3, 9, 3.4));
            }
            if (sw > 88) Cheese(on, new Point(sx + sw - 18, sy), 11);
            // home: a door where the light is on, crumbs before it
            on.DrawGeometry(Tone(C(0x16, 0x0D, 0x0A), 1), Line(C(0x6A, 0x46, 0x2C), 1, 4), hole);
            on.DrawGeometry(Tone(C(0xFF, 0xC4, 0x6A), 0.92), null, hole);
            on.DrawRectangle(Tone(C(0xB4, 0x6A, 0x32), 0.7), null, new Rect(holeX - holeR + 6, floor - holeR * 0.95, 9, 9));   // a picture on the wall inside
            on.DrawRectangle(Tone(C(0x8A, 0x4A, 0x26), 0.9), null, new Rect(holeX + 2, floor - 11, 13, 2.4));
            on.DrawLine(Line(C(0x8A, 0x4A, 0x26), 0.9, 1.8), new Point(holeX + 5, floor - 9), new Point(holeX + 5, floor));
            on.DrawLine(Line(C(0x8A, 0x4A, 0x26), 0.9, 1.8), new Point(holeX + 12, floor - 9), new Point(holeX + 12, floor));
            for (int i = 0; i < 7; i++) on.DrawEllipse(Tone(C(0xFF, 0xD0, 0x5A), 0.8), null, new Point(holeX - holeR - 8 - rnd.NextDouble() * 60, floor + 3 + rnd.NextDouble() * 6), 1.3, 1);
            Cheese(on, new Point(w * 0.36, floor + 1), 15);
        });
        double warm = 0.85 + 0.08 * Math.Sin(_t * 2.1) + 0.05 * Math.Sin(_t * 5.3);
        dc.DrawEllipse(SoftLight(C(0xFF, 0xB0, 0x50), 0.42 * warm), null, new Point(holeX, floor - holeR * 0.6), Compact ? 34 : 120, Compact ? 22 : 84);
        // the family goes out for a walk: father, mother, and three who can't walk straight; one looks out of the door meanwhile
        const double round = 26;
        double u = Frac(_t / round), scale = Compact ? 5.2 : 15;
        bool back = u > 0.5;
        double go = back ? (u - 0.5) * 2 : u * 2;
        if (go < 0.86)
        {
            double head = back ? w + 40 + scale * 12 - go / 0.86 * (w + 80 + scale * 24) : -40 + go / 0.86 * (w + 80 + scale * 24);
            int way = back ? -1 : 1;
            double gap = scale * (Compact ? 3.9 : 4.1);
            for (int i = 0; i < 5; i++)
            {
                double s = scale * (i == 0 ? 1.08 : i == 1 ? 1 : 0.58), x = head - way * (i < 2 ? i * gap : 2 * gap + (i - 2) * gap * 0.62);
                if (x < -scale * 4 || x > w + scale * 4) continue;
                double step = _t * (i < 2 ? 10 : 15) + i * 1.3, y = floor + (Compact ? 0.5 : 5) - (i >= 2 ? Math.Max(0, Math.Sin(_t * 3.1 + i * 2)) * s * 0.25 : 0);
                Rat(dc, x, y, s, step, back, i % 2 == 0 ? RatDark : C(0x6E, 0x62, 0x66), i == 0 ? 1 : i == 1 ? 2 : 0);
            }
        }
        if (!Compact) Rat(dc, holeX - 4, floor, 11, 0, left: go is > 0.86 or < 0.2 ? Frac(_t * 0.11) > 0.5 : back, C(0x5C, 0x52, 0x5A), sits: true);
    }

    private static void Cheese(DrawingContext dc, Point foot, double s)
    {
        dc.DrawGeometry(Tone(C(0xFF, 0xCE, 0x4A), 0.95), null, Corners(new(foot.X - s, foot.Y), new(foot.X + s, foot.Y), new(foot.X + s * 0.8, foot.Y - s * 0.95)));
        dc.DrawGeometry(Tone(C(0xE0, 0x9E, 0x26), 0.9), null, Corners(new(foot.X - s, foot.Y), new(foot.X + s, foot.Y), new(foot.X + s * 0.95, foot.Y - s * 0.28), new(foot.X - s * 0.62, foot.Y - s * 0.2)));
        foreach (var (x, y, r) in new[] { (0.35, -0.42, 0.13), (0.62, -0.66, 0.09), (-0.05, -0.26, 0.09) })
            dc.DrawEllipse(Tone(C(0xC8, 0x86, 0x1C), 0.95), null, new Point(foot.X + s * x, foot.Y + s * y), s * r, s * r * 0.9);
    }

    // ---------------------------------------------------------------- a wood out of a tale

    private static readonly Color[] Caps = [C(0x5A, 0xE0, 0xFF), C(0xB4, 0x7C, 0xFF), C(0x6A, 0xFF, 0xC0)];

    private static void Mushroom(DrawingContext dc, double x, double foot, double s, Color c, double lean = 0)
    {
        dc.PushTransform(new MatrixTransform(1, 0, lean, 1, x, foot));
        dc.DrawGeometry(Tone(Between(c, Colors.White, 0.72), 0.85), null, Outlined(g => { g.BeginFigure(new Point(-s * 0.16, 0), true, true); g.QuadraticBezierTo(new Point(-s * 0.05, -s * 0.5), new Point(-s * 0.13, -s * 0.95), true, true); g.LineTo(new Point(s * 0.13, -s * 0.95), true, true); g.QuadraticBezierTo(new Point(s * 0.05, -s * 0.5), new Point(s * 0.16, 0), true, true); }));
        var cap = Outlined(g => { g.BeginFigure(new Point(-s * 0.62, -s * 0.86), true, true); g.BezierTo(new Point(-s * 0.55, -s * 1.55), new Point(s * 0.55, -s * 1.55), new Point(s * 0.62, -s * 0.86), true, true); g.QuadraticBezierTo(new Point(0, -s * 0.72), new Point(-s * 0.62, -s * 0.86), true, true); });
        dc.DrawGeometry(Sky(Between(c, Colors.White, 0.25), Between(c, C(0x10, 0x18, 0x30), 0.45)), null, cap);
        foreach (var (u, v, r) in new[] { (-0.26, -1.12, 0.075), (0.10, -1.24, 0.09), (0.34, -1.02, 0.06) }) dc.DrawEllipse(Tone(Colors.White, 0.75), null, new Point(s * u, s * v), s * r, s * r * 0.8);
        dc.Pop();
    }

    /// <summary>Where the mushrooms stand, how large, of which colour: thick at the ends, none under the words.</summary>
    private (double X, double S, int C)[] Mushrooms(double w) => Compact
        ? [(7, 9, 0), (15, 6, 1), (w - 9, 10, 1), (w - 19, 6.5, 2), (w - 27, 4.5, 0)]
        : [(20, 34, 0), (46, 22, 1), (66, 13, 2), (84, 9, 0), (w - 26, 38, 1), (w - 58, 25, 0), (w - 82, 15, 2), (w - 100, 9, 1), (w * 0.38, 7, 2), (w * 0.61, 8, 0)];

    private void DrawFairyWood(DrawingContext dc, double w, double h)
    {
        var grown = Mushrooms(w);
        Standing(dc, w, h, on =>
        {
            on.DrawRectangle(Sky(C(0x0A, 0x1A, 0x26), C(0x0E, 0x2A, 0x26)), null, new Rect(0, 0, w, h));
            on.DrawEllipse(SoftLight(C(0x7C, 0xE8, 0xD0), 0.30), null, new Point(w * 0.52, h * 0.95), w * 0.42, h * 0.6);
            var rnd = new Random(17);
            // old trunks, the far ones paler, with their roots
            for (int layer = 0; layer < 2; layer++)
            {
                var c = layer == 0 ? C(0x14, 0x34, 0x36) : C(0x07, 0x14, 0x18);
                int n = Compact ? 7 : 8;
                for (int i = 0; i < n; i++)
                {
                    double u = (i + 0.2 + 0.6 * rnd.NextDouble()) / n;
                    if (layer == 1) { if (Math.Abs(u - 0.5) < 0.30) continue; }
                    double x = u * w, half = (Compact ? 2.2 : 9) * (0.7 + 0.7 * rnd.NextDouble()) * (layer == 0 ? 0.7 : 1.35), lean = (rnd.NextDouble() - 0.5) * half * 2;
                    on.DrawGeometry(Tone(c, 0.95), null, Outlined(g =>
                    {
                        g.BeginFigure(new Point(x - half + lean, -2), true, true);
                        g.QuadraticBezierTo(new Point(x - half * 0.8, h * 0.6), new Point(x - half * 2.6, h + 2), true, true);
                        g.LineTo(new Point(x + half * 2.4, h + 2), true, true);
                        g.QuadraticBezierTo(new Point(x + half * 0.8, h * 0.6), new Point(x + half + lean, -2), true, true);
                    }));
                    if (Compact) continue;
                    // a bough
                    double by = h * (0.12 + 0.2 * rnd.NextDouble()), dir = u < 0.5 ? 1 : -1;
                    on.DrawGeometry(null, Line(c, 0.95, half * 0.5), Outlined(g => { g.BeginFigure(new Point(x + lean * 0.7, by + 16), false, false); g.QuadraticBezierTo(new Point(x + dir * 34, by + 10), new Point(x + dir * 66, by - 10), true, true); }));
                }
            }
            // ferns and the ground
            for (int i = 0; i < (Compact ? 12 : 34); i++)
            {
                double x = rnd.NextDouble() * w, tall = (Compact ? 5 : 17) * (0.5 + 0.7 * rnd.NextDouble()), lean = (rnd.NextDouble() - 0.5) * tall * 1.4;
                on.DrawGeometry(null, Line(C(0x1E, 0x5A, 0x4A), 0.8, Compact ? 0.8 : 1.4), Outlined(g => { g.BeginFigure(new Point(x, h + 1), false, false); g.QuadraticBezierTo(new Point(x, h - tall * 0.7), new Point(x + lean, h - tall), true, true); }));
            }
            foreach (var (x, s, c) in grown) Mushroom(on, x, h + 1, s, Caps[c], (x < w / 2 ? 1 : -1) * 0.06);
            if (Compact) return;
            // vines from above
            for (int i = 0; i < 9; i++)
            {
                double x = i < 5 ? 10 + 24 * i + 8 * rnd.NextDouble() : w - 10 - 24 * (i - 5) - 8 * rnd.NextDouble(), len = 26 + 48 * rnd.NextDouble() * (1 - i % 5 / 6.0);
                on.DrawGeometry(null, Line(C(0x1C, 0x4C, 0x3C), 0.9, 1.3), Outlined(g => { g.BeginFigure(new Point(x, -1), false, false); g.QuadraticBezierTo(new Point(x + 5, len * 0.5), new Point(x - 1, len), true, true); }));
                for (double y = 8; y < len; y += 7) on.DrawEllipse(Tone(C(0x2E, 0x7A, 0x58), 0.9), null, new Point(x + 3 * Math.Sin(y / len * Math.PI) + (y % 2 < 1 ? 2.4 : -2.4), y), 2.6, 1.5);
            }
        });
        // their light, each breathing by itself
        for (int i = 0; i < grown.Length; i++)
        {
            var (x, s, c) = grown[i];
            dc.DrawEllipse(SoftLight(Caps[c], (Compact ? 0.42 : 0.36) * (0.6 + 0.4 * Math.Sin(_t * (0.8 + 0.13 * i) + i * 1.7))), null, new Point(x, h - s), s * 2.1, s * 1.8);
        }
        if (!Compact)
            for (int i = 0; i < 3; i++)
            {
                // moonlight between the trunks
                double x = w * (0.34 + 0.16 * i) + 9 * Math.Sin(_t * 0.21 + i), wide = 20 + 9 * i;
                dc.PushOpacity(0.26 + 0.16 * Math.Sin(_t * 0.37 + i * 2));
                dc.DrawGeometry(Ray, null, Corners(new(x, -2), new(x + wide, -2), new(x + wide * 1.7 - h * 0.22, h * 0.9), new(x - wide * 0.5 - h * 0.22, h * 0.9)));
                dc.Pop();
            }
        // spores going up
        for (int i = 6; i < (Compact ? 14 : _motes.Length); i++)
        {
            var m = _motes[i];
            double age = Frac(m.Y + _t * 0.035 * m.Pace * (Compact ? 2 : 1));
            dc.DrawEllipse(Tone(Caps[i % 3], 0.75 * Math.Sin(age * Math.PI)), null, new Point(w * m.X + (Compact ? 3 : 10) * Math.Sin(_t * 0.8 * m.Pace + m.Phase), h * (1 - 0.9 * age)), 0.6 + 0.7 * m.Size, 0.6 + 0.7 * m.Size);
        }
        // fairies: a light, two wings that can't be followed, a trail
        for (int i = 0; i < (Compact ? 2 : 4); i++)
        {
            var m = _motes[i];
            Point At(double t) => new(w * (0.5 + 0.43 * Math.Sin(t * 0.31 * m.Pace + m.Phase) + 0.05 * Math.Sin(t * 1.7 + i)), h * (Compact ? 0.5 + 0.30 * Math.Sin(t * 0.9 + m.Phase * 2) : 0.55 + 0.26 * Math.Sin(t * 0.47 * m.Pace + m.Phase * 2) + 0.06 * Math.Sin(t * 1.9 + i)));
            var c = i % 2 == 0 ? C(0xFF, 0xF0, 0xA8) : C(0xFF, 0xB4, 0xE4);
            for (int k = 7; k >= 1; k--) dc.DrawEllipse(Tone(c, 0.5 * (1 - k / 8.0)), null, At(_t - k * 0.09), 0.9, 0.9);
            var at = At(_t);
            double r = Compact ? 5 : 10, flap = 0.5 + 0.5 * Math.Abs(Math.Sin(_t * 19 + i)), s = Compact ? 0.55 : 1;
            dc.DrawEllipse(SoftLight(c, 0.8), null, at, r, r);
            foreach (int side in new[] { -1, 1 })
            {
                dc.PushTransform(new RotateTransform(side * (28 + 26 * flap), at.X, at.Y));
                dc.DrawEllipse(Tone(Colors.White, 0.45), null, new Point(at.X + side * 2.6 * s, at.Y - 2.2 * s), 1.3 * s, 3.1 * s);
                dc.Pop();
            }
            dc.DrawEllipse(Brushes.White, null, at, 1.3 * s, 1.5 * s);
        }
    }
}
