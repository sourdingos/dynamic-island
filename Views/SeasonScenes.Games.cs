using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Views;

/// <summary>
/// Own: moving backgrounds in the mood of games, every thing in them made up here: an arena of magic and gold, a dungeon with
/// torches, a table with a map and dice, the cellar of a family of rats, a wood where the mushrooms shine. What stands still is
/// drawn once into pictures that hang on the island's edges and corners (<see cref="Piece"/>); only what moves is drawn with every step.
/// </summary>
public sealed partial class SeasonView
{
    // ---------------------------------------------------------------- what stands still

    private readonly Dictionary<(string Name, bool Folded), (BitmapSource Picture, Size Size)> _pieces = [];
    private (string Kind, double Scale) _piecesOf;
    private bool _ahead, _madeAhead;

    /// <summary>The largest the island opens to: a wall is made so large once, and the island shows the middle of it. Folded (a notice counts as that) it is lower.</summary>
    private const double StageW = 900;
    private double StageH => Compact ? FoldedHigh : 720;
    private const double FoldedHigh = 230;

    /// <summary>
    /// A part of a scene that stands still, as a picture made once. Its size is its own and not the island's: with another page, or
    /// while the island opens, it only hangs elsewhere (in a corner, from the middle of the upper or the lower edge). Nothing in it is
    /// made anew, stretched or laid out another way: that was the background's jump.
    /// </summary>
    private void Piece(DrawingContext dc, string name, double w, double h, double x, double y, Action<DrawingContext> draw)
    {
        double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (_piecesOf != (_kind, k)) { _pieces.Clear(); _piecesOf = (_kind, k); }
        if (!_pieces.TryGetValue((name, Compact), out var p))
        {
            if (_ahead && _madeAhead) return;   // one at a time
            _madeAhead = true;
            var v = new DrawingVisual();
            using (var on = v.RenderOpen()) draw(on);
            var made = new RenderTargetBitmap((int)Math.Ceiling(w * k), (int)Math.Ceiling(h * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
            made.Render(v);
            made.Freeze();
            _pieces[(name, Compact)] = p = (made, new Size(made.PixelWidth / k, made.PixelHeight / k));
        }
        // on whole points of the screen: between them it would blur
        dc.DrawImage(p.Picture, new Rect(Math.Round(x * k) / k, Math.Round(y * k) / k, p.Size.Width, p.Size.Height));
    }

    /// <summary>One more still part of the open scene is made while nobody waits for it. False: they are all there.</summary>
    public bool MakeAhead()
    {
        if (!GameScenes.Contains(_kind)) return false;
        (_ahead, _madeAhead, Compact) = (true, false, false);
        using (var dc = new DrawingVisual().RenderOpen()) DrawScene(dc, 640, 400);
        _ahead = false;
        return _madeAhead;
    }

    /// <summary>The middle of the stage on the middle of the island.</summary>
    private static double Mid(double w) => (w - StageW) / 2;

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
        double floor = Compact ? h * 0.92 : h - 44;
        dc.DrawRectangle(Sky(Color.FromArgb(0xB0, 0x0A, 0x1C, 0x40), Color.FromArgb(0xE0, 0x04, 0x0C, 0x1A)), null, new Rect(0, 0, w, h));
        // spires: low ones far away all along, high ones towards the edges
        void Spire(DrawingContext on, Random rnd, double x, double foot, double tall, bool far)
        {
            double half = tall * (0.075 + 0.05 * rnd.NextDouble());
            on.DrawGeometry(Tone(far ? C(0x12, 0x2C, 0x52) : C(0x0A, 0x1A, 0x34), 0.9), null, Corners(new(x, foot - tall), new(x + half, foot - tall * 0.62), new(x + half * 0.8, foot + 4), new(x - half * 0.8, foot + 4), new(x - half, foot - tall * 0.55)));
            // its lit side
            on.DrawGeometry(Tone(far ? C(0x2C, 0x5A, 0x8C) : C(0x1C, 0x3C, 0x66), 0.55), null, Corners(new(x, foot - tall), new(x + half, foot - tall * 0.62), new(x + half * 0.8, foot + 4), new(x + half * 0.15, foot + 4)));
        }
        double high = Compact ? 22 : 190, wing = Compact ? 84 : 250;
        Piece(dc, "far", StageW, high + 4, Mid(w), floor - high, on =>
        {
            var rnd = new Random(5);
            for (double x = 8; x < StageW; x += (Compact ? 17 : 44) * (0.6 + 0.8 * rnd.NextDouble())) Spire(on, rnd, x, high, high * (0.22 + 0.18 * rnd.NextDouble()), true);
        });
        foreach (bool right in new[] { false, true })
            Piece(dc, right ? "right" : "left", wing, high + 4, right ? w - wing : 0, floor - high, on =>
            {
                var rnd = new Random(right ? 8 : 3);
                foreach (bool far in new[] { true, false })
                    for (int i = 0; i < 6; i++)
                    {
                        double u = (i + 0.7 * rnd.NextDouble()) / 6;
                        Spire(on, rnd, right ? wing * (1 - u) : wing * u, high, high * (1 - 0.72 * u) * (0.62 + 0.38 * rnd.NextDouble()) * (far ? 1 : 0.62), far);
                    }
            });
        dc.DrawRectangle(Sky(Color.FromArgb(0xE8, 0x08, 0x16, 0x2C), Color.FromArgb(0xF0, 0x04, 0x0A, 0x16)), null, new Rect(0, floor, w, Math.Max(0, h - floor + 1)));
        dc.DrawRectangle(Tone(ArenaGold, 0.55), null, new Rect(0, floor - 0.5, w, 1));
        // gold in the upper corners: angles one in another, and a stone
        if (!Compact)
            foreach (bool right in new[] { false, true })
                Piece(dc, right ? "gold right" : "gold left", 100, 110, right ? w - 100 : 0, 0, on =>
                {
                    double X(double x) => right ? 100 - x : x;
                    for (int i = 0; i < 3; i++)
                    {
                        double o = 15 + i * 5, len = 74 - i * 20;
                        on.DrawGeometry(null, Line(ArenaGold, 0.42 - 0.10 * i, 1.1), Outlined(c => { c.BeginFigure(new Point(X(o), 24 + o + len * 0.6), false, false); c.LineTo(new Point(X(o), 6 + o), true, false); c.LineTo(new Point(X(o + 7), o - 1), true, false); c.LineTo(new Point(X(o + len), o - 1), true, false); }));
                    }
                    on.DrawGeometry(Tone(ArenaBlue, 0.7), Line(ArenaGold, 0.8, 1), Corners(new(X(21), 13), new(X(25), 19), new(X(21), 25), new(X(17), 19)));
                });
        double glow = 0.7 + 0.3 * Math.Sin(_t * 1.1);
        // the circle on the floor, its signs going round
        var mid = new Point(w / 2, floor + (Compact ? 0 : (h - floor) * 0.42));
        double rx = Compact ? w * 0.34 : Math.Min(w * 0.36, 200), ry = Compact ? 4.5 : rx * 0.13;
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
        // stones hanging in the air, each so far from its edge and over the floor
        (double X, double Up, double Size)[] stones = Compact ? [(w * 0.10, h * 0.50, 4.2), (w * 0.90, h * 0.50, 4.2)]
            : [(44, 112, 13), (w - 44, 140, 11), (108, 58, 7.5), (w - 102, 64, 8), (w - 28, 204, 6)];
        for (int i = 0; i < stones.Length; i++)
        {
            var (x, up, s) = stones[i];
            var at = new Point(x, floor - up + (Compact ? 1.4 : 5) * Math.Sin(_t * 0.9 + i * 1.9));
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
            var at = new Point(mid.X + rx * (0.3 + 0.75 * m.X) * Math.Cos(a), mid.Y - age * (Compact ? h * 0.9 : 236));
            double shine = Math.Sin(age * Math.PI) * (0.6 + 0.4 * Math.Sin(_t * 5 * m.Pace + m.Phase));
            dc.DrawEllipse(Tone(m.Hue > 0.6 ? ArenaGold : ArenaBlue, shine), null, at, 0.7 + m.Size * 0.9, 0.9 + m.Size * 1.2);
        }
    }

    // ---------------------------------------------------------------- a dungeon

    private static readonly Brush MiddleShade = Shade();
    private static Brush Shade()
    {
        var g = new LinearGradientBrush([new GradientStop(Color.FromArgb(0x06, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0x96, 0, 0, 0), 0.5), new GradientStop(Color.FromArgb(0x06, 0, 0, 0), 1)], 0);
        g.Freeze();
        return g;
    }

    private static readonly Color Fire = C(0xFF, 0x7A, 0x22), FireHeart = C(0xFF, 0xD8, 0x7A);

    private void DrawDungeon(DrawingContext dc, double w, double h)
    {
        double stone = Compact ? 9 : 26;
        Piece(dc, "wall", StageW, StageH, Mid(w), 0, on =>
        {
            on.DrawRectangle(Tone(C(0x0C, 0x0A, 0x0A), 1), null, new Rect(0, 0, StageW, StageH));
            var rnd = new Random(9);
            // a wall of blocks, no two of a size
            for (double y = Compact ? 0 : -8; y < StageH; y += stone)
                for (double x = -rnd.NextDouble() * stone * 2; x < StageW;)
                {
                    double wide = stone * (1.3 + rnd.NextDouble() * 1.5), light = 0.62 + 0.38 * rnd.NextDouble();
                    var c = Color.FromRgb((byte)(0x3A * light), (byte)(0x32 * light), (byte)(0x2E * light));
                    on.DrawRoundedRectangle(Tone(c, 1), null, new Rect(x + 0.8, y + 0.8, wide - 1.6, stone - 1.6), Compact ? 1.4 : 3.2, Compact ? 1.4 : 3.2);
                    on.DrawLine(Line(Color.FromRgb((byte)(0x74 * light), (byte)(0x66 * light), (byte)(0x5C * light)), 0.55, Compact ? 0.6 : 1), new Point(x + 3, y + 1.6), new Point(x + wide - 4, y + 1.6));
                    if (!Compact && rnd.NextDouble() < 0.16)
                    {
                        // a crack
                        double cx = x + wide * (0.3 + 0.4 * rnd.NextDouble()), cy = y;
                        on.DrawGeometry(null, Line(Colors.Black, 0.55, 1), Outlined(g => { g.BeginFigure(new Point(cx, cy + 3), false, false); g.LineTo(new Point(cx + 3, cy + stone * 0.4), true, true); g.LineTo(new Point(cx - 1, cy + stone * 0.6), true, true); g.LineTo(new Point(cx + 4, cy + stone * 0.85), true, true); }));
                    }
                    x += wide;
                }
        });
        dc.DrawRectangle(MiddleShade, null, new Rect(0, 0, w, h));   // darker towards the middle, where the words are
        const double gw = 60, gh = 88;   // a way down, barred
        double gx = w / 2 - gw / 2;
        if (!Compact)
        {
            Piece(dc, "moss", StageW, 16, Mid(w), h - 15, on =>
            {
                var rnd = new Random(31);
                for (int i = 0; i < 38; i++) { double x = rnd.NextDouble() * StageW; on.DrawEllipse(Tone(C(0x3A, 0x4C, 0x26), 0.30), null, new Point(x, 15 - rnd.NextDouble() * 5), 6 + rnd.NextDouble() * 14, 3 + rnd.NextDouble() * 5); }
            });
            Piece(dc, "gate", gw + 12, gh + 6, gx - 6, h - gh - 4, on =>
            {
                double low = gh + 6;
                var arch = Outlined(g => { g.BeginFigure(new Point(6, low), true, true); g.LineTo(new Point(6, 4 + gw / 2), true, false); g.ArcTo(new Point(6 + gw, 4 + gw / 2), new Size(gw / 2, gw / 2), 0, false, SweepDirection.Clockwise, true, false); g.LineTo(new Point(6 + gw, low), true, false); });
                on.DrawGeometry(Tone(C(0x04, 0x03, 0x04), 1), Line(C(0x4A, 0x40, 0x3A), 0.9, 5), arch);
                on.DrawGeometry(null, Line(C(0x20, 0x1B, 0x19), 1, 1.4), arch);
            });
        }
        double Flicker(int i) => 0.76 + 0.13 * Math.Sin(_t * 9.1 + i * 2.7) + 0.08 * Math.Sin(_t * 17.3 + i) + 0.05 * Math.Sin(_t * 31);
        if (!Compact)
        {
            // someone is behind the bars: two eyes now and then
            double watch = Frac(_t / 13);
            dc.DrawEllipse(SoftLight(C(0xC8, 0x1E, 0x14), 0.30 + 0.08 * Math.Sin(_t * 1.3)), null, new Point(w / 2, h + 4), gw * 0.7, gh * 0.55);
            if (watch is > 0.3 and < 0.62 && Frac(_t * 0.31) > 0.05)
                foreach (int side in new[] { -1, 1 }) dc.DrawEllipse(Tone(C(0xFF, 0x4A, 0x32), 0.95), null, new Point(w / 2 + side * 5.5 + 3 * Math.Sin(_t * 0.5), h - gh * 0.44), 1.9, 1.2);
            Piece(dc, "bars", gw, gh, gx, h - gh, on =>
            {
                for (int i = 0; i < 5; i++) on.DrawLine(Line(C(0x5C, 0x54, 0x50), 0.85, 2.2), new Point(gw * (i + 0.5) / 5, gw * (0.5 - 0.5 * Math.Sqrt(Math.Max(0, 1 - Math.Pow((i + 0.5) / 2.5 - 1, 2))))), new Point(gw * (i + 0.5) / 5, gh));
            });
        }
        double torch = Compact ? h * 0.60 : Math.Min(h * 0.46, 132);
        // a torch on each side
        foreach (int side in new[] { 0, 1 })
        {
            var at = new Point(side == 0 ? (Compact ? 13 : 24) : w - (Compact ? 13 : 24), torch);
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
            var at = new Point(from + way * age + (Compact ? 3 : 10) * Math.Sin(_t * 1.7 * m.Pace + m.Phase), torch - (Compact ? 2 : 8) - age * (Compact ? h * 0.6 : torch - 16) + (m.Hue > 0.7 ? age * age * (Compact ? h * 0.5 : 180) : 0));
            double shine = (1 - age) * (0.6 + 0.4 * Math.Sin(_t * 10 * m.Pace + m.Phase));
            dc.DrawEllipse(Tone(age < 0.4 ? C(0xFF, 0xD0, 0x70) : C(0xFF, 0x70, 0x30), shine), null, at, 0.6 + 0.8 * m.Size, 0.6 + 0.8 * m.Size);
        }
        // mist over the floor
        for (int i = 0; i < 3; i++)
            dc.DrawEllipse(SoftLight(C(0xB4, 0xA8, 0xA0), 0.10), null, new Point(w * (0.2 + 0.3 * i + 0.09 * Math.Sin(_t * 0.17 + i * 2)), h), w * 0.28, Compact ? 8 : 26);
    }

    // ---------------------------------------------------------------- a table with a map

    private static readonly Color MapInk = C(0xD8, 0xB0, 0x78);

    /// <summary>The way on the map, from the village over the hills to the cross: so far from the middle and from the lower edge.</summary>
    private static Point MapWay(double u, double w, double h) => new(w / 2 - 256 + 448 * u, h - 76 - 49 * Math.Sin(u * Math.PI * 1.15) + 17 * Math.Sin(u * 13));

    private void DrawTabletop(DrawingContext dc, double w, double h)
    {
        // planks, and on them an old map, all of it dark: words lie over it
        double plank = Compact ? 12 : 44, inset = Compact ? 5 : 16;
        Piece(dc, "planks", StageW, StageH, Mid(w), 0, on =>
        {
            on.DrawRectangle(Tone(C(0x1E, 0x11, 0x0A), 1), null, new Rect(0, 0, StageW, StageH));
            var rnd = new Random(12);
            for (double y = plank * 0.6; y < StageH; y += plank)
            {
                on.DrawLine(Line(Colors.Black, 0.5, 1.6), new Point(0, y), new Point(StageW, y));
                on.DrawLine(Line(C(0x6A, 0x46, 0x2A), 0.35, 0.8), new Point(0, y + 1.4), new Point(StageW, y + 1.4));
                for (int i = 0; i < 10; i++) { double x = rnd.NextDouble() * StageW; on.DrawLine(Line(C(0x5A, 0x3A, 0x22), 0.3, 0.8), new Point(x, y + plank * (0.3 + 0.5 * rnd.NextDouble())), new Point(x + 30 + 60 * rnd.NextDouble(), y + plank * (0.3 + 0.5 * rnd.NextDouble()))); }
            }
        });
        if (w > inset * 2 && h > inset * 2)
            dc.DrawRectangle(Sky(C(0x3E, 0x2B, 0x19), C(0x33, 0x22, 0x13)), Line(C(0x7A, 0x58, 0x36), 0.6, 1), new Rect(inset, inset, w - inset * 2, h - inset * 2));
        // its edges are worn: bites out of each, the planks showing through
        double bite = Compact ? 2.4 : 7, step = Compact ? 9 : 22;
        foreach (var (name, down, x, y) in new[] { ("worn above", false, Mid(w), inset - bite), ("worn below", false, Mid(w), h - inset - bite), ("worn left", true, inset - bite, 0.0), ("worn right", true, w - inset - bite, 0.0) })
            Piece(dc, name, down ? bite * 2 : StageW, down ? StageH : bite * 2, x, y, on =>
            {
                var rnd = new Random(name.Length * 7 + name[^1]);
                bool inward = name is "worn above" or "worn left";
                on.DrawGeometry(Tone(C(0x1E, 0x11, 0x0A), 1), null, Outlined(g =>
                {
                    double length = down ? StageH : StageW, from = inward ? 0 : bite * 2;
                    Point At(double along, double deep) => down ? new(deep, along) : new(along, deep);
                    g.BeginFigure(At(0, from), true, true);
                    for (double a = 0; a <= length; a += step * (0.7 + 0.6 * rnd.NextDouble())) g.LineTo(At(a, bite + (inward ? 1 : -1) * bite * (0.9 * rnd.NextDouble() - 0.1)), true, true);
                    g.LineTo(At(length, from), true, true);
                }));
            });
        if (Compact)
            Piece(dc, "hills", StageW, 10, Mid(w), h * 0.42 - 8, on =>
            {
                var rnd = new Random(12);
                for (double x = 12; x < StageW; x += 25) { double t = 4 + 3 * rnd.NextDouble(), at = x; on.DrawGeometry(null, Line(MapInk, 0.28, 0.8), Outlined(g => { g.BeginFigure(new Point(at - t, 8), false, false); g.LineTo(new Point(at, 8 - t), true, true); g.LineTo(new Point(at + t, 8), true, true); })); }
            });
        else
        {
            // a coast with its water lines, and the winds' rose in the sea
            Piece(dc, "coast", 340, 190, w - 340, 0, on =>
            {
                for (int i = 0; i < 4; i++)
                    on.DrawGeometry(null, Line(MapInk, 0.34 - 0.08 * i, i == 0 ? 1.4 : 0.8), Outlined(g =>
                    {
                        for (double u = 0; u <= 1.001; u += 0.02)
                        {
                            var p = new Point(96 + 256 * u + i * 4.5, 30 - i * 4.5 + 114 * u * u + 7.6 * Math.Sin(u * 17));
                            if (u == 0) g.BeginFigure(p, false, false); else g.LineTo(p, true, true);
                        }
                    }));
                var rose = new Point(282, 114);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4, far = i % 2 == 0 ? 21 : 12;
                    Point Q(double b, double r) => new(rose.X + Math.Cos(b) * r, rose.Y + Math.Sin(b) * r);
                    on.DrawGeometry(Tone(MapInk, i % 2 == 0 ? 0.30 : 0.16), Line(MapInk, 0.36, 0.7), Corners(Q(a, far), Q(a + 0.4, 5), rose, Q(a - 0.4, 5)));
                }
                on.DrawEllipse(null, Line(MapInk, 0.3, 0.8), rose, 15, 15);
            });
            // hills, firs, a village: along the way of the party
            Piece(dc, "land", 640, 210, w / 2 - 320, h - 210, on =>
            {
                var rnd = new Random(12);
                var ink = Line(MapInk, 0.34, 1.1);
                foreach (var (x, y, s) in new[] { (256.0, 58.0, 13.0), (282, 52, 17), (314, 58, 12), (339, 64, 9), (512, 28, 11), (538, 33, 8) })
                {
                    on.DrawGeometry(null, ink, Outlined(g => { g.BeginFigure(new Point(x - s, y), false, false); g.LineTo(new Point(x, y - s * 1.2), true, true); g.LineTo(new Point(x + s, y), true, true); }));
                    on.DrawLine(Line(MapInk, 0.2, 0.9), new Point(x + s * 0.15, y - s * 0.8), new Point(x + s * 0.45, y - s * 0.1));
                }
                for (int i = 0; i < 11; i++)
                {
                    double x = 128 + 7.7 * i + 12 * rnd.NextDouble(), y = 58 + 27 * rnd.NextDouble(), s = 5 + 3 * rnd.NextDouble();
                    on.DrawGeometry(Tone(MapInk, 0.16), Line(MapInk, 0.3, 0.8), Corners(new(x, y - s * 1.7), new(x + s * 0.6, y), new(x - s * 0.6, y)));
                }
                foreach (var (dx, dy) in new[] { (0.0, 0.0), (15, 5), (-13, 7) })
                {
                    var p = new Point(64 + dx, 121 + dy);
                    on.DrawRectangle(null, ink, new Rect(p.X - 4, p.Y, 8, 6));
                    on.DrawGeometry(Tone(MapInk, 0.2), ink, Corners(new(p.X - 5.5, p.Y), new(p.X, p.Y - 5), new(p.X + 5.5, p.Y)));
                }
            });
        }
        // a candle somewhere on the left
        double flame = 0.8 + 0.12 * Math.Sin(_t * 7.3) + 0.08 * Math.Sin(_t * 12.9);
        dc.DrawEllipse(SoftLight(C(0xFF, 0xB4, 0x5A), 0.30 * flame), null, new Point(Compact ? 6 : 0, Compact ? h * 0.5 : 46), Compact ? 70 : 230, Compact ? 40 : 190);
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
        Dice(new Point(32, h - 182), 13, CharacterView.DieSea, 0.7);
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
        double floor = Compact ? h - 4 : h - 22;
        double holeX = Compact ? w - 24 : w - 84, holeR = Compact ? 7 : 24;
        dc.DrawRectangle(Sky(C(0x1C, 0x13, 0x14), C(0x2A, 0x1A, 0x14)), null, new Rect(0, 0, w, h));
        // brick showing here and there through old plaster
        Piece(dc, "bricks", StageW, StageH, Mid(w), 0, on =>
        {
            var rnd = new Random(21);
            double bh = Compact ? 6 : 13, bw = bh * 2.3;
            for (int k = 0; k < 26; k++)
            {
                double px = rnd.NextDouble() * StageW, py = rnd.NextDouble() * StageH;
                for (int i = 0; i < 9; i++)
                {
                    int row = (int)Math.Round(py / bh) + i / 3;
                    double x = Math.Round(px / bw) * bw + (i % 3) * bw + (row % 2 == 0 ? 0 : bw / 2) - bw, y = row * bh;
                    if (rnd.NextDouble() < 0.25) continue;
                    on.DrawRoundedRectangle(Tone(rnd.NextDouble() < 0.5 ? C(0x5A, 0x30, 0x24) : C(0x4A, 0x28, 0x20), 0.55), null, new Rect(x + 0.7, y + 0.7, bw - 1.4, bh - 1.4), 1.2, 1.2);
                }
            }
        });
        dc.DrawRectangle(Sky(C(0x3A, 0x26, 0x18), C(0x22, 0x15, 0x0E)), null, new Rect(0, floor, w, h - floor + 1));
        dc.DrawRectangle(Tone(C(0x7A, 0x54, 0x36), 0.7), null, new Rect(0, floor - 0.5, w, 1.2));
        if (!Compact)
        {
            Piece(dc, "boards", StageW, 24, Mid(w), floor, on => { for (double x = 30; x < StageW; x += 74) on.DrawLine(Line(Colors.Black, 0.4, 1), new Point(x, 0), new Point(x - 9, 24)); });
            // a shelf with jars and a cheese
            Piece(dc, "shelf", 124, 34, 14, Math.Min(h * 0.36, 138) - 26, on =>
            {
                on.DrawRectangle(Tone(C(0x5A, 0x3C, 0x26), 0.85), null, new Rect(0, 26, 104, 4.5));
                foreach (var (x, tall, c) in new[] { (8.0, 17.0, C(0x7C, 0xA8, 0x6A)), (25, 13, C(0xC2, 0x5A, 0x4A)), (41, 20, C(0x6A, 0x8C, 0xB4)) })
                {
                    on.DrawRoundedRectangle(Tone(c, 0.42), Line(Colors.White, 0.16, 0.8), new Rect(x, 26 - tall, 12, tall), 3, 3);
                    on.DrawRectangle(Tone(C(0xB4, 0x92, 0x6A), 0.6), null, new Rect(x + 1.5, 26 - tall - 3, 9, 3.4));
                }
                Cheese(on, new Point(86, 26), 11);
            });
            Piece(dc, "cheese", 40, 20, w / 2 - 110, floor - 17, on => Cheese(on, new Point(20, 18), 15));
        }
        // home: a door where the light is on, crumbs before it
        double before = Compact ? 4 : 74, room = holeR * 2 + before + 8, above = holeR * 1.7 + 6;
        Piece(dc, "home", room, above + 12, holeX - holeR - before, floor - above, on =>
        {
            double x = before + holeR;
            var hole = Outlined(g => { g.BeginFigure(new Point(x - holeR, above), true, true); g.LineTo(new Point(x - holeR, above - holeR * 0.7), true, false); g.ArcTo(new Point(x + holeR, above - holeR * 0.7), new Size(holeR, holeR), 0, false, SweepDirection.Clockwise, true, false); g.LineTo(new Point(x + holeR, above), true, false); });
            if (Compact) { on.DrawGeometry(Tone(C(0xFF, 0xC4, 0x6A), 0.95), null, hole); return; }
            on.DrawGeometry(Tone(C(0x16, 0x0D, 0x0A), 1), Line(C(0x6A, 0x46, 0x2C), 1, 4), hole);
            on.DrawGeometry(Tone(C(0xFF, 0xC4, 0x6A), 0.92), null, hole);
            on.DrawRectangle(Tone(C(0xB4, 0x6A, 0x32), 0.7), null, new Rect(x - holeR + 6, above - holeR * 0.95, 9, 9));   // a picture on the wall inside
            on.DrawRectangle(Tone(C(0x8A, 0x4A, 0x26), 0.9), null, new Rect(x + 2, above - 11, 13, 2.4));
            on.DrawLine(Line(C(0x8A, 0x4A, 0x26), 0.9, 1.8), new Point(x + 5, above - 9), new Point(x + 5, above));
            on.DrawLine(Line(C(0x8A, 0x4A, 0x26), 0.9, 1.8), new Point(x + 12, above - 9), new Point(x + 12, above));
            var rnd = new Random(6);
            for (int i = 0; i < 7; i++) on.DrawEllipse(Tone(C(0xFF, 0xD0, 0x5A), 0.8), null, new Point(before - 8 - rnd.NextDouble() * 60, above + 3 + rnd.NextDouble() * 6), 1.3, 1);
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
        : [(20, 34, 0), (46, 22, 1), (66, 13, 2), (84, 9, 0), (w - 26, 38, 1), (w - 58, 25, 0), (w - 82, 15, 2), (w - 100, 9, 1), (w / 2 - 77, 7, 2), (w / 2 + 70, 8, 0)];

    private void DrawFairyWood(DrawingContext dc, double w, double h)
    {
        var grown = Mushrooms(w);
        dc.DrawRectangle(Sky(C(0x0A, 0x1A, 0x26), C(0x0E, 0x2A, 0x26)), null, new Rect(0, 0, w, h));
        dc.DrawEllipse(SoftLight(C(0x7C, 0xE8, 0xD0), 0.30), null, new Point(w * 0.52, h - 20), w * 0.42, Compact ? h * 0.6 : 230);
        // old trunks with their roots, the far ones paler; those near stand at the sides
        void Trunk(DrawingContext on, Random rnd, double x, double half, Color c, double bough)
        {
            double low = StageH + 2, lean = (rnd.NextDouble() - 0.5) * half * 2;
            on.DrawGeometry(Tone(c, 0.95), null, Outlined(g =>
            {
                g.BeginFigure(new Point(x - half + lean, -2), true, true);
                g.QuadraticBezierTo(new Point(x - half * 0.8, StageH * 0.7), new Point(x - half * 2.6, low), true, true);
                g.LineTo(new Point(x + half * 2.4, low), true, true);
                g.QuadraticBezierTo(new Point(x + half * 0.8, StageH * 0.7), new Point(x + half + lean, -2), true, true);
            }));
            if (Compact) return;
            // a bough here and there, whatever part of the trunk is seen
            for (double up = 110 + 90 * rnd.NextDouble(); up < StageH; up += 150 + 120 * rnd.NextDouble())
            {
                double by = StageH - up, dir = bough == 0 ? (rnd.NextDouble() < 0.5 ? 1 : -1) : bough;
                on.DrawGeometry(null, Line(c, 0.95, half * 0.5), Outlined(g => { g.BeginFigure(new Point(x + lean * 0.4, by + 16), false, false); g.QuadraticBezierTo(new Point(x + dir * 34, by + 10), new Point(x + dir * 66, by - 10), true, true); }));
            }
        }
        Piece(dc, "far trunks", StageW, StageH, Mid(w), h - StageH, on =>
        {
            var rnd = new Random(17);
            for (double x = 20; x < StageW; x += (Compact ? 36 : 82) * (0.7 + 0.6 * rnd.NextDouble())) Trunk(on, rnd, x, (Compact ? 1.6 : 6.3) * (0.7 + 0.7 * rnd.NextDouble()), C(0x14, 0x34, 0x36), 0);
        });
        double wing = Compact ? 60 : 210;
        foreach (bool right in new[] { false, true })
            Piece(dc, right ? "right trunks" : "left trunks", wing, StageH, right ? w - wing : 0, h - StageH, on =>
            {
                var rnd = new Random(right ? 23 : 19);
                foreach (double u in new[] { 0.10, 0.46 }) Trunk(on, rnd, wing * (right ? 1 - u : u), (Compact ? 3 : 12) * (0.75 + 0.5 * rnd.NextDouble()), C(0x07, 0x14, 0x18), right ? -1 : 1);
            });
        // ferns along the ground, the mushrooms, vines from above
        Piece(dc, "ground", StageW, 30, Mid(w), h - 29, on =>
        {
            var rnd = new Random(29);
            for (int i = 0; i < (Compact ? 44 : 50); i++)
            {
                double x = rnd.NextDouble() * StageW, tall = (Compact ? 5 : 17) * (0.5 + 0.7 * rnd.NextDouble()), lean = (rnd.NextDouble() - 0.5) * tall * 1.4;
                on.DrawGeometry(null, Line(C(0x1E, 0x5A, 0x4A), 0.8, Compact ? 0.8 : 1.4), Outlined(g => { g.BeginFigure(new Point(x, 30), false, false); g.QuadraticBezierTo(new Point(x, 29 - tall * 0.7), new Point(x + lean, 29 - tall), true, true); }));
            }
        });
        double patch = Compact ? 40 : 130, tallest = Compact ? 18 : 62;
        foreach (bool right in new[] { false, true })
            Piece(dc, right ? "right mushrooms" : "left mushrooms", patch, tallest, right ? w - patch : 0, h - tallest + 1, on =>
            {
                foreach (var (x, s, c) in Mushrooms(patch * 4)) if (right ? x > patch * 3 : x < patch) Mushroom(on, right ? x - patch * 3 : x, tallest, s, Caps[c], right ? -0.06 : 0.06);
            });
        if (!Compact)
        {
            Piece(dc, "small mushrooms", 180, 16, w / 2 - 90, h - 15, on => { Mushroom(on, 13, 16, 7, Caps[2], 0.06); Mushroom(on, 160, 16, 8, Caps[0], -0.06); });
            foreach (bool right in new[] { false, true })
                Piece(dc, right ? "right vines" : "left vines", 132, 84, right ? w - 132 : 0, 0, on =>
                {
                    var rnd = new Random(right ? 41 : 37);
                    for (int i = 0; i < 5; i++)
                    {
                        double x = 10 + 24 * i + 8 * rnd.NextDouble(), len = 26 + 48 * rnd.NextDouble() * (1 - i / 6.0);
                        if (right) x = 132 - x;
                        on.DrawGeometry(null, Line(C(0x1C, 0x4C, 0x3C), 0.9, 1.3), Outlined(g => { g.BeginFigure(new Point(x, -1), false, false); g.QuadraticBezierTo(new Point(x + 5, len * 0.5), new Point(x - 1, len), true, true); }));
                        for (double y = 8; y < len; y += 7) on.DrawEllipse(Tone(C(0x2E, 0x7A, 0x58), 0.9), null, new Point(x + 3 * Math.Sin(y / len * Math.PI) + (y % 2 < 1 ? 2.4 : -2.4), y), 2.6, 1.5);
                    }
                });
        }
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
