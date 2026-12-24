using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Views;

/// <summary>
/// Own: moving backgrounds that have nothing to do with a season: the northern lights, space, rain on a window, the deep sea, sparks
/// over a fire, a neon horizon, a lava lamp, falling signs, clouds, a night wood, colours flowing by themselves or with the
/// music, waves that swell with the sound. Drawn in code like the seasons, for a dark island (paler on a light one), a few
/// dozen shapes a frame with brushes made once.
/// </summary>
public sealed partial class SeasonView
{
    /// <summary>Those in the mood of games (SeasonScenes.Games.cs).</summary>
    public static readonly string[] GameScenes = ["arena", "dungeon", "tabletop", "cellar", "fairywood"];
    /// <summary>The moving backgrounds beside the seasons, as they are offered.</summary>
    public static readonly string[] Scenes = ["flow", "waves", "aurora", "space", "rain", "deep", "embers", "synth", "lava", "forest", "clouds", "signs", .. GameScenes];

    /// <summary>The scenes made of colour alone: theirs can be chosen (<see cref="Palette"/>).</summary>
    public static bool Tinted(string kind) => kind is "flow" or "waves";

    public static readonly Color[] OwnPalette = [Color.FromRgb(0x6A, 0x5C, 0xFF), Color.FromRgb(0xFF, 0x5C, 0xA8), Color.FromRgb(0x2E, 0xC4, 0xFF)];

    /// <summary>The three colours of "flow" and "waves"; from one song's to the next's it goes over in a second or two.</summary>
    public Color[] Palette
    {
        get => _palette;
        set { if (_palette.SequenceEqual(value)) return; _palette = value; if (_t < 0.1 || Still) _shown = [.. value]; }
    }
    private Color[] _palette = OwnPalette, _shown = [.. OwnPalette];

    /// <summary>It is drawn once and stands (light graphics).</summary>
    public bool Still { get; set; }

    private void EaseColours(double dt)
    {
        double k = Math.Min(1, dt * 2.2);
        for (int i = 0; i < _shown.Length; i++) if (_shown[i] != _palette[i])
            _shown[i] = Math.Abs(_shown[i].R - _palette[i].R) + Math.Abs(_shown[i].G - _palette[i].G) + Math.Abs(_shown[i].B - _palette[i].B) < 14 ? _palette[i] : Between(_shown[i], _palette[i], k);
    }

    /// <summary>How loud it is now, 0…1.</summary>
    public double Level { get; set; }

    /// <summary>How fast it goes, 1 being usual.</summary>
    public double Pace { get; set; } = 1;

    /// <summary>Everything in it drifts: ten pictures a second in the folded pill, twenty in the open island are as smooth as thirty.</summary>
    public bool Slow => _kind is "flow" or "aurora" or "space" or "deep" or "synth" or "lava" or "forest" or "clouds" or "arena" or "tabletop" or "fairywood" && Pace <= 1.3;

    private double _level;   // …eased: a wave doesn't jump

    private readonly record struct Mote(double X, double Y, double Size, double Pace, double Phase, double Hue);
    private Mote[] _motes = [];

    private void ResetScene()
    {
        int n = _kind switch { "space" => 70, "rain" => 44, "deep" => 22, "embers" => 40, "signs" => 46, "forest" => 14, "clouds" => 7, "aurora" => 16, "arena" => 34, "dungeon" => 26, "tabletop" or "cellar" => 1, "fairywood" => 30, _ => 0 };
        var rnd = new Random(23);
        _motes = Enumerable.Range(0, n).Select(_ => new Mote(rnd.NextDouble(), rnd.NextDouble(), rnd.NextDouble(), 0.5 + rnd.NextDouble(), rnd.NextDouble() * Math.Tau, rnd.NextDouble())).ToArray();
    }

    // ---------------------------------------------------------------- brushes made once

    private static readonly Dictionary<(Color, int), SolidColorBrush> Tones = [];
    private static readonly Dictionary<(Color, int, double), Pen> Lines = [];

    /// <summary>What is kept made is thrown away once there is this much of it: with every song's colours there are more.</summary>
    private static void Bound<K, V>(Dictionary<K, V> made) where K : notnull { if (made.Count > 500) made.Clear(); }

    /// <summary>This colour, so strong (0…1, in steps of a 32nd: a brush for each is kept).</summary>
    private static Brush Tone(Color c, double strength)
    {
        int a = (int)Math.Round(Math.Clamp(strength, 0, 1) * 32);
        if (Tones.TryGetValue((c, a), out var b)) return b;
        Bound(Tones);
        b = new SolidColorBrush(Color.FromArgb((byte)(a * 255 / 32), c.R, c.G, c.B));
        b.Freeze();
        return Tones[(c, a)] = b;
    }

    private static Pen Line(Color c, double strength, double thick)
    {
        int a = (int)Math.Round(Math.Clamp(strength, 0, 1) * 32);
        if (Lines.TryGetValue((c, a, thick), out var p)) return p;
        Bound(Lines);
        p = P(Tone(c, a / 32.0), thick);
        return Lines[(c, a, thick)] = p;
    }

    /// <summary>A soft light, its strength in steps too.</summary>
    private static Brush SoftLight(Color c, double strength) => Glow(c, (byte)(Math.Round(Math.Clamp(strength, 0, 1) * 24) / 24 * 255));

    private static double Frac(double v) => v - Math.Floor(v);
    private static double Wave(double v) => 0.5 + 0.5 * Math.Sin(v);

    private static Color Between(Color a, Color b, double k) => Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));

    /// <summary>A sky or a depth: a colour from the top down, over the island's own.</summary>
    private static readonly Dictionary<(Color, Color), Brush> Skies = [];
    private static Brush Sky(Color top, Color bottom)
    {
        if (Skies.TryGetValue((top, bottom), out var b)) return b;
        Bound(Skies);
        var g = new LinearGradientBrush(top, bottom, 90);
        g.Freeze();
        return Skies[(top, bottom)] = g;
    }

    private void DrawScene(DrawingContext dc, double w, double h)
    {
        if (_motes.Length == 0) ResetScene();
        if (Light) dc.PushOpacity(0.5);   // a dark picture under dark letters: half of it
        switch (_kind)
        {
            case "flow": DrawFlow(dc, w, h); break;
            case "waves": DrawWaves(dc, w, h); break;
            case "aurora": DrawAurora(dc, w, h); break;
            case "space": DrawSpace(dc, w, h); break;
            case "rain": DrawRain(dc, w, h); break;
            case "deep": DrawDeep(dc, w, h); break;
            case "embers": DrawEmbers(dc, w, h); break;
            case "synth": DrawSynth(dc, w, h); break;
            case "lava": DrawLava(dc, w, h); break;
            case "forest": DrawForest(dc, w, h); break;
            case "clouds": DrawClouds(dc, w, h); break;
            case "signs": DrawSigns(dc, w, h); break;
            case "arena": DrawArena(dc, w, h); break;
            case "dungeon": DrawDungeon(dc, w, h); break;
            case "tabletop": DrawTabletop(dc, w, h); break;
            case "cellar": DrawCellar(dc, w, h); break;
            case "fairywood": DrawFairyWood(dc, w, h); break;
        }
        if (Light) dc.Pop();
    }

    // ---------------------------------------------------------------- colours flowing into one another

    private void DrawFlow(DrawingContext dc, double w, double h)
    {
        double reach = Math.Max(h * 0.9, Math.Min(w * 0.55, 330));
        var spots = new Spot[5];
        for (int i = 0; i < spots.Length; i++)
        {
            double a = _t * (0.16 + 0.05 * i) * (i % 2 == 0 ? 1 : -1) + i * 1.7;
            spots[i] = new(_shown[i % _shown.Length], Compact ? 0.72 : 0.46, w * (0.5 + 0.46 * Math.Sin(a)), h * (0.5 + 0.5 * Math.Cos(a * 1.3 + i)), reach * (0.8 + 0.2 * Math.Sin(a * 0.7)), reach * (Compact ? 1.1 : 0.7));
        }
        DrawSpots(dc, w, h, Compact ? 5 : 9, spots);
    }

    // ---------------------------------------------------------------- waves that swell with the sound

    private void DrawWaves(DrawingContext dc, double w, double h)
    {
        double swell = 0.16 + 0.84 * _level, room = Compact ? h * 0.42 : Math.Min(h * 0.22, 90);
        for (int layer = 0; layer < 3; layer++)
        {
            var c = _shown[layer % _shown.Length];
            double y0 = h - room * (0.30 + 0.16 * (2 - layer)), amp = room * (0.12 + 0.55 * swell) * (1 - 0.18 * layer), len = Math.Max(120, w * (0.50 - 0.09 * layer)), go = _t * (1.1 + 0.5 * layer);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(0, h + 2), true, true);
                for (double x = 0; x <= w + 4; x += 4)
                    ctx.LineTo(new Point(x, y0 - amp * (0.7 * Math.Sin(x / len * Math.Tau + go + layer * 2.1) + 0.3 * Math.Sin(x / len * Math.Tau * 1.8 - go * 1.4 + layer))), true, true);
                ctx.LineTo(new Point(w + 4, h + 2), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(Tone(c, Compact ? 0.42 : 0.30), Line(Between(c, Colors.White, 0.35), 0.75, 1.1), g);
        }
    }

    // ---------------------------------------------------------------- the northern lights

    private static readonly Color[] Lights = [C(0x4C, 0xFF, 0xA8), C(0x4C, 0xD2, 0xFF), C(0xB4, 0x7C, 0xFF)];

    private void DrawAurora(DrawingContext dc, double w, double h)
    {
        dc.DrawRectangle(Sky(Color.FromArgb(0x60, 0x06, 0x1A, 0x2E), Color.FromArgb(0x90, 0x04, 0x10, 0x1C)), null, new Rect(0, 0, w, h));
        foreach (var s in _motes)
            dc.DrawEllipse(Tone(Colors.White, 0.2 + 0.6 * Wave(_t * s.Pace + s.Phase)), null, new Point(s.X * w, s.Y * h * 0.7), 0.7, 0.7);
        double tall = Compact ? h * 1.25 : Math.Min(h * 0.62, 300), across = Math.Max(w, 200), grain = Compact ? 3 : 4.5;
        var (pw, ph) = Small(w, h, grain);
        double dx = w / (pw - 1), dy = h / (ph - 1);
        for (int i = 2; i >= 1; i--)
        {
            // a curtain hangs in folds: rays side by side, their foot on a waving line, their light running along it;
            // green at the foot, turning to the curtain's colour above it, and gone at the top
            var (above, foot0) = (Lights[i], Lights[0]);
            for (int x = 0; x < pw; x++)
            {
                double u = x * dx / across, foot = h * (Compact ? 0.90 : i == 2 ? 0.52 : 0.72) + tall * (0.13 * Math.Sin(u * 5.2 + _t * (0.30 + 0.06 * i) + i * 2) + 0.05 * Math.Sin(u * 13 - _t * 0.45 + i));
                double glow = Wave(u * 6 - _t * 0.35 + i * 2.2) * (0.62 + 0.38 * Math.Sin(u * 41 + _t * 1.1 + i)) * (0.78 + 0.22 * Math.Sin(u * 97 - _t * 0.8)) * (0.88 + 0.12 * Math.Sin(u * 233 + _t * 0.6));
                double up = tall * (0.55 + 0.45 * Wave(u * 9 + _t * 0.5 + i)), strength = 0.16 + 0.80 * Math.Max(0, glow);
                for (int y = Math.Max(0, (int)((foot - up) / dy)); y < ph; y++)
                {
                    double v = (y * dy - (foot - up)) / up;
                    if (v <= 0) continue;
                    double a = v < 1 ? strength * v * v * (0.55 + 0.45 * v) : strength * Math.Exp((1 - v) * up / (tall * 0.035));
                    if (a < 0.008) { if (v > 1) break; continue; }
                    double k = Math.Clamp((v - 0.25) / 0.65, 0, 1);
                    Add(y * pw + x, above.R + (foot0.R - above.R) * k, above.G + (foot0.G - above.G) * k, above.B + (foot0.B - above.B) * k, a);
                }
            }
        }
        DrawSmall(dc, w, h);
    }

    // ---------------------------------------------------------------- soft light, worked out point by point

    /// <summary>A soft spot of light: its colour, how strong its middle is, where it is and how far it reaches.</summary>
    private readonly record struct Spot(Color Color, double Strength, double X, double Y, double Rx, double Ry);

    // Light flowing into light is worked out in a picture many times smaller and stretched over the island: smooth by itself, and
    // far less to draw than the same in ellipses as large as the island, one see-through over another

    /// <summary>
    /// The small picture of one look, the folded or the open one. What is written into it reaches the screen a frame later than what is drawn
    /// with it: a new one for each size on the island's way was seen empty every time, and the scene flickered. So it stays the same one
    /// whatever size the island has, and the first two times after a while a copy that is there at once is drawn over it.
    /// </summary>
    private sealed class SmallPicture
    {
        public WriteableBitmap? Bits;
        public int[] Points = [];
        public int Drawn, InRow;   // in which picture of the scene last, and in how many before that without a break
    }
    private readonly SmallPicture[] _smalls = [new(), new()];
    private SmallPicture _small = new();

    /// <summary>
    /// How large the open island usually is: the small picture has points for that, whatever size the island is at the moment.
    /// None (a preview, which never changes its size): as many as it needs.
    /// </summary>
    public Size Usual { get; set; }

    /// <summary>The small picture, empty, for an island of this size: so many points across and down.</summary>
    private (int W, int H) Small(double w, double h, double grain)
    {
        _small = _smalls[Compact ? 0 : 1];
        var usual = Usual.Width == 0 ? default : !Compact ? Usual : h > w ? new Size(40, 260) : new Size(260, 40);
        int Of(double size, double least) => size <= least ? (int)Math.Ceiling(least / grain) + 1 : least == 0 ? Math.Max(2, (int)Math.Ceiling(size / grain) + 1) : (int)Math.Ceiling(size / grain / 16) * 16 + 1;   // larger than usual: in steps
        int pw = Of(w, usual.Width), ph = Of(h, usual.Height);
        if (_small.Bits == null || _small.Bits.PixelWidth != pw || _small.Bits.PixelHeight != ph)
            (_small.Bits, _small.Points, _small.InRow, _small.Drawn) = (new WriteableBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32, null), new int[pw * ph], 0, 0);
        else Array.Clear(_small.Points);
        return (pw, ph);
    }

    /// <summary>Light of this colour, so strong (0…1), over what the point has already.</summary>
    private void Add(int point, double r, double g, double b, double a)
    {
        int was = _small.Points[point];
        a = Math.Clamp(a, 0, 1);
        double left = 1 - a;
        _small.Points[point] = (int)(255 * a + (was >>> 24) * left + 0.5) << 24 | (int)(r * a + (was >> 16 & 255) * left + 0.5) << 16 | (int)(g * a + (was >> 8 & 255) * left + 0.5) << 8 | (int)(b * a + (was & 255) * left + 0.5);
    }

    private void DrawSmall(DrawingContext dc, double w, double h)
    {
        var bits = _small.Bits!;
        int pw = bits.PixelWidth, ph = bits.PixelHeight;
        bits.WritePixels(new Int32Rect(0, 0, pw, ph), _small.Points, pw * 4, 0);
        // the middles of its outer points on the island's edges
        double dx = w / (pw - 1), dy = h / (ph - 1);
        var at = new Rect(-dx / 2, -dy / 2, w + dx, h + dy);
        _small.InRow = _small.Drawn == _pictures - 1 ? _small.InRow + 1 : 1;
        _small.Drawn = _pictures;
        if (_small.InRow > 2) { dc.DrawImage(bits, at); return; }
        dc.PushOpacity(0.01);   // on its way to the screen
        dc.DrawImage(bits, at);
        dc.Pop();
        var now = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Pbgra32, null, _small.Points, pw * 4);
        now.Freeze();
        dc.DrawImage(now, at);
    }

    private void DrawSpots(DrawingContext dc, double w, double h, double grain, params Spot[] spots)
    {
        var (pw, ph) = Small(w, h, grain);
        double dx = w / (pw - 1), dy = h / (ph - 1);
        foreach (var s in spots)
            for (int y = 0; y < ph; y++)
            {
                double v = (y * dy - s.Y) / s.Ry, vv = v * v;
                if (vv >= 1) continue;
                for (int x = 0; x < pw; x++)
                {
                    double u = (x * dx - s.X) / s.Rx, d = 1 - vv - u * u;
                    if (d > 0) Add(y * pw + x, s.Color.R, s.Color.G, s.Color.B, s.Strength * d * d);
                }
            }
        DrawSmall(dc, w, h);
    }

    // ---------------------------------------------------------------- space

    private static readonly Brush Planet = Planets(C(0xFF, 0xC8, 0x96), C(0xB4, 0x5A, 0x6E));
    private static Brush Planets(Color lit, Color dark)
    {
        var g = new RadialGradientBrush([new GradientStop(lit, 0), new GradientStop(dark, 0.7), new GradientStop(Color.FromRgb((byte)(dark.R / 3), (byte)(dark.G / 3), (byte)(dark.B / 3)), 1)]) { GradientOrigin = new Point(0.3, 0.28), Center = new Point(0.4, 0.38), RadiusX = 0.75, RadiusY = 0.75 };
        g.Freeze();
        return g;
    }

    private void DrawSpace(DrawingContext dc, double w, double h)
    {
        // far clouds of light, drifting
        Spot Cloud(Color c, double x, double y, double a) => new(c, a, w * (x + 0.06 * Math.Sin(_t * 0.07 + x * 9)), h * (y + 0.08 * Math.Cos(_t * 0.06 + y * 7)), Math.Max(w * 0.46, 120), Math.Max(h * 0.55, 40));
        DrawSpots(dc, w, h, Compact ? 7 : 16, Cloud(C(0x6A, 0x3C, 0xFF), 0.2, 0.3, 0.34), Cloud(C(0x1E, 0x7C, 0xFF), 0.75, 0.75, 0.30), Cloud(C(0xFF, 0x3C, 0x9C), 0.55, 0.15, 0.19));
        foreach (var s in _motes)
        {
            // three depths: the near ones larger, quicker and brighter
            int depth = s.Size < 0.55 ? 0 : s.Size < 0.86 ? 1 : 2;
            double x = Frac(s.X - _t * (0.0016 + 0.0028 * depth) * s.Pace) * (w + 8) - 4;
            double r = 0.55 + 0.4 * depth;
            dc.DrawEllipse(Tone(s.Hue > 0.8 ? C(0xFF, 0xDC, 0xB4) : s.Hue < 0.2 ? C(0xB4, 0xD2, 0xFF) : Colors.White, (0.35 + 0.22 * depth) * (0.6 + 0.4 * Wave(_t * s.Pace * 1.7 + s.Phase))), null, new Point(x, s.Y * h), r, r);
        }
        if (!Compact)
        {
            double d = Math.Clamp(h * 0.055, 12, 19);   // a far one: words lie over it
            var at = new Point(w - d * 2.3, h * 0.27);
            dc.PushTransform(new RotateTransform(-18, at.X, at.Y));
            dc.DrawEllipse(null, Line(C(0xFF, 0xDC, 0xB4), 0.35, 1.6), at, d * 1.75, d * 0.42);
            dc.DrawEllipse(Planet, null, at, d, d);
            // the ring's near half, over the planet
            var near = new StreamGeometry();
            using (var c = near.Open()) { c.BeginFigure(new Point(at.X - d * 1.75, at.Y), false, false); c.ArcTo(new Point(at.X + d * 1.75, at.Y), new Size(d * 1.75, d * 0.42), 0, false, SweepDirection.Counterclockwise, true, false); }
            near.Freeze();
            dc.DrawGeometry(null, Line(C(0xFF, 0xE6, 0xC8), 0.6, 1.6), near);
            dc.Pop();
        }
        // now and then one falls
        double every = 7, u = Frac(_t / every) * every / 0.9;
        if (u < 1)
        {
            var pick = _motes[(int)(_t / every) % _motes.Length];
            var from = new Point(w * (0.15 + 0.6 * pick.X), h * 0.5 * pick.Y);
            var way = new Vector(Math.Min(w * 0.22, 130), Math.Min(h * 0.35, 60));
            for (int i = 0; i < 7; i++)
            {
                double k = u - i * 0.045;
                if (k > 0) dc.DrawEllipse(Tone(Colors.White, (1 - u) * (1 - i / 7.0)), null, from + way * k, 1.4 - i * 0.14, 1.4 - i * 0.14);
            }
        }
    }

    // ---------------------------------------------------------------- rain on a window, the city's lights behind it

    private static readonly Color[] City = [C(0xFF, 0xB4, 0x5A), C(0xFF, 0x6E, 0x5A), C(0x5A, 0xA0, 0xFF), C(0xFF, 0xDC, 0x8C), C(0x7C, 0xFF, 0xC8), C(0xD2, 0x8C, 0xFF)];

    private void DrawRain(DrawingContext dc, double w, double h)
    {
        dc.DrawRectangle(Sky(Color.FromArgb(0x50, 0x1A, 0x28, 0x40), Color.FromArgb(0x80, 0x10, 0x18, 0x2A)), null, new Rect(0, 0, w, h));
        int lamps = Compact ? 7 : 14;
        for (int i = 0; i < lamps; i++)
        {
            var m = _motes[i];
            double r = (Compact ? 7 : 16) * (0.6 + m.Size), x = (i + 0.3 + 0.4 * m.X) / lamps * w, y = h * (Compact ? 0.55 : 0.62) + m.Y * h * 0.36;
            dc.DrawEllipse(SoftLight(City[i % City.Length], 0.30 + 0.12 * Wave(_t * 0.6 * m.Pace + m.Phase)), null, new Point(x, y), r, r);
        }
        // lightning far away, twice in a while
        double storm = Frac(_t / 17);
        if (storm < 0.006 || storm is > 0.012 and < 0.02) dc.DrawRectangle(Tone(C(0xC8, 0xDC, 0xFF), 0.16), null, new Rect(0, 0, w, h));
        int falling = Compact ? 16 : _motes.Length;
        for (int i = 0; i < falling; i++)
        {
            var m = _motes[i];
            double len = (Compact ? 6 : 13) * (0.6 + 0.7 * m.Size), y = Frac(m.Y + _t * (0.9 + 0.7 * m.Pace) * (Compact ? 1.4 : 260 / Math.Max(h, 200))) * (h + len * 2) - len, x = m.X * (w + 20) - 10 - y * 0.10;
            dc.DrawLine(Line(C(0xB4, 0xD2, 0xFF), 0.14 + 0.22 * m.Size, 1), new Point(x, y), new Point(x - len * 0.10, y + len));
        }
        if (Compact) return;
        // drops that stay on the glass, and then run down it
        for (int i = 0; i < 12; i++)
        {
            var m = _motes[^(i + 1)];
            double life = Frac(_t * 0.035 * m.Pace + m.Y), run = life > 0.7 ? Math.Pow((life - 0.7) / 0.3, 2) : 0;
            var at = new Point(m.X * w, h * (0.08 + 0.6 * m.Hue) + run * h * 0.5);
            double r = 1.6 + 1.8 * m.Size;
            if (run > 0) dc.DrawLine(Line(Colors.White, 0.10, 1.4), new Point(at.X, at.Y - run * h * 0.12), at);
            dc.DrawEllipse(Tone(C(0xC8, 0xDC, 0xFF), 0.30), null, at, r * 0.8, r);
            dc.DrawEllipse(Tone(Colors.White, 0.75), null, new Point(at.X - r * 0.25, at.Y - r * 0.35), r * 0.22, r * 0.22);
        }
    }

    // ---------------------------------------------------------------- the deep sea

    private static readonly Pen BubbleRim = P(B(0x90, 0xD2, 0xF0, 0xFF), 0.8);
    private static readonly Brush Ray = Sky(Color.FromArgb(0x48, 0x8C, 0xE6, 0xFF), Color.FromArgb(0, 0x8C, 0xE6, 0xFF));

    private void DrawDeep(DrawingContext dc, double w, double h)
    {
        dc.DrawRectangle(Sky(Color.FromArgb(0x90, 0x0C, 0x5A, 0x8C), Color.FromArgb(0xB0, 0x04, 0x1C, 0x3A)), null, new Rect(0, 0, w, h));
        // light from above, swaying
        for (int i = 0; i < (Compact ? 3 : 5); i++)
        {
            double x = w * (0.08 + 0.22 * i) + 16 * Math.Sin(_t * 0.3 + i), wide = 12 + 9 * (i % 3), lean = h * 0.35;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x, -2), true, true);
                c.LineTo(new Point(x + wide, -2), true, true);
                c.LineTo(new Point(x + wide * 2.6 + lean, h * 0.9), true, true);
                c.LineTo(new Point(x - wide * 0.4 + lean, h * 0.9), true, true);
            }
            g.Freeze();
            dc.PushOpacity(0.35 + 0.45 * Wave(_t * 0.5 + i * 1.9));
            dc.DrawGeometry(Ray, null, g);
            dc.Pop();
        }
        if (!Compact)
            for (int i = 0; i < 4; i++)
            {
                // little fish, some one way, some the other
                var m = _motes[i];
                bool left = i % 2 == 1;
                double u = Frac(m.X + _t * 0.012 * m.Pace), x = (left ? 1 - u : u) * (w + 80) - 40, y = h * (0.35 + 0.5 * m.Y) + 5 * Math.Sin(_t * 0.7 + m.Phase), s = 5 + 5 * m.Size, tail = Math.Sin(_t * 7 * m.Pace + m.Phase) * 0.35;
                var fish = new StreamGeometry();
                using (var c = fish.Open())
                {
                    double d = left ? -1 : 1;
                    c.BeginFigure(new Point(x + d * s, y), true, true);
                    c.QuadraticBezierTo(new Point(x + d * s * 0.2, y - s * 0.55), new Point(x - d * s * 0.7, y), true, true);
                    c.LineTo(new Point(x - d * s * 1.25, y - s * (0.4 + tail)), true, true);
                    c.LineTo(new Point(x - d * s * 1.25, y + s * (0.4 - tail)), true, true);
                    c.LineTo(new Point(x - d * s * 0.7, y), true, true);
                    c.QuadraticBezierTo(new Point(x + d * s * 0.2, y + s * 0.55), new Point(x + d * s, y), true, true);
                }
                fish.Freeze();
                dc.DrawGeometry(Tone(C(0x8C, 0xDC, 0xFF), 0.30), null, fish);
            }
        for (int i = 0; i < (Compact ? 9 : _motes.Length); i++)
        {
            var m = _motes[i];
            double up = Frac(m.Y + _t * 0.05 * m.Pace * (Compact ? 2.4 : 1)), r = (Compact ? 1.1 : 1.6) + (Compact ? 1.2 : 3) * m.Size;
            var at = new Point(m.X * w + 6 * Math.Sin(_t * 1.2 * m.Pace + m.Phase), h + 6 - up * (h + 12));
            dc.DrawEllipse(Tone(Colors.White, 0.06), BubbleRim, at, r, r);
            dc.DrawEllipse(Tone(Colors.White, 0.7), null, new Point(at.X - r * 0.35, at.Y - r * 0.35), r * 0.2, r * 0.2);
        }
    }

    // ---------------------------------------------------------------- sparks over a fire

    private void DrawEmbers(DrawingContext dc, double w, double h)
    {
        double flicker = 0.75 + 0.15 * Math.Sin(_t * 5.1) + 0.10 * Math.Sin(_t * 11.7);
        dc.DrawEllipse(SoftLight(C(0xFF, 0x5A, 0x14), 0.50 * flicker), null, new Point(w * 0.5, h * 1.08), w * 0.6, Math.Max(h * 0.42, 26));
        dc.DrawEllipse(SoftLight(C(0xFF, 0xB4, 0x3C), 0.38 * flicker), null, new Point(w * (0.5 + 0.03 * Math.Sin(_t * 2.3)), h * 1.04), w * 0.34, Math.Max(h * 0.22, 15));
        for (int i = 0; i < (Compact ? 16 : _motes.Length); i++)
        {
            var m = _motes[i];
            double age = Frac(m.Y + _t * 0.11 * m.Pace * (Compact ? 2 : 1)), rise = h * (Compact ? 1.0 : 0.85) * Math.Pow(age, 0.85);
            double x = w * (0.08 + 0.84 * m.X) + (8 + 14 * age) * Math.Sin(_t * 1.6 * m.Pace + m.Phase), r = (0.7 + 1.1 * m.Size) * (1 - 0.6 * age);
            var c = Between(C(0xFF, 0xE6, 0x9C), C(0xFF, 0x50, 0x1E), Math.Min(1, age * 1.4));
            double shine = (1 - age) * (0.65 + 0.35 * Math.Sin(_t * 9 * m.Pace + m.Phase));
            var at = new Point(x, h + 3 - rise);
            dc.DrawEllipse(SoftLight(C(0xFF, 0x8C, 0x32), 0.5 * shine), null, at, r * 4, r * 4);
            // (whole steps of colour: a brush for each is kept)
            dc.DrawEllipse(Tone(Color.FromRgb((byte)(c.R / 16 * 16 + 15), (byte)(c.G / 16 * 16), (byte)(c.B / 16 * 16)), shine), null, at, r, r);
        }
    }

    // ---------------------------------------------------------------- a neon horizon

    private static readonly Brush Sun = Sky(C(0xFF, 0xE0, 0x5A), C(0xFF, 0x3C, 0xA0));
    private static readonly Brush SunBand = B(0xFF, 0x3A, 0x0C, 0x50);
    private Geometry? _fan;
    private (double, double, double) _fanFor;

    private void DrawSynth(DrawingContext dc, double w, double h)
    {
        double horizon = Compact ? h * 0.42 : h - Math.Clamp(h * 0.26, 46, 120);
        dc.DrawRectangle(Sky(Color.FromArgb(0x30, 0x28, 0x0A, 0x50), Color.FromArgb(0xA0, 0x50, 0x0F, 0x64)), null, new Rect(0, 0, w, horizon));
        double r = Compact ? 13 : Math.Clamp(h * 0.09, 22, 40);   // open, it sits low between the lines of text
        var sun = new Point(w * (Compact ? 0.78 : 0.86), horizon - r * 0.46);
        dc.DrawEllipse(SoftLight(C(0xFF, 0x50, 0xA0), 0.5), null, sun, r * 2.6, r * 2.6);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, horizon)));
        dc.DrawEllipse(Sun, null, sun, r, r);
        for (int i = 0; i < 5; i++)
        {
            double y = sun.Y + r * (-0.16 + 0.15 * i), thick = r * (0.022 + 0.018 * i);
            dc.DrawRectangle(SunBand, null, new Rect(sun.X - r, y, r * 2, thick));
        }
        dc.Pop();
        // the floor, coming nearer
        dc.DrawRectangle(Sky(Color.FromArgb(0xC0, 0x1E, 0x06, 0x3C), Color.FromArgb(0xE0, 0x0A, 0x02, 0x18)), null, new Rect(0, horizon, w, h - horizon + 1));
        double deep = h - horizon, go = Frac(_t * 0.35);
        for (int i = 0; i < 9; i++)
        {
            double u = (i + go) / 9, y = horizon + deep * u * u;
            dc.DrawRectangle(Tone(C(0xFF, 0x3C, 0xC8), 0.25 + 0.65 * u), null, new Rect(0, y - 0.5, w, 1));
        }
        // the lines that run to the horizon stand still: one shape, made once for this size
        if (_fan == null || _fanFor != (w, h, horizon))
        {
            var fan = new StreamGeometry();
            using (var c = fan.Open())
                for (int i = -11; i <= 11; i++)
                {
                    c.BeginFigure(new Point(w * (0.5 + i * 0.028), horizon), false, false);
                    c.LineTo(new Point(w * (0.5 + i * 0.15), h + 2), true, false);
                }
            fan.Freeze();
            (_fan, _fanFor) = (fan, (w, h, horizon));
        }
        dc.DrawGeometry(null, Line(C(0x50, 0xC8, 0xFF), 0.45, 1), _fan);
        dc.DrawLine(Line(C(0xFF, 0x8C, 0xE6), 0.95, 1.2), new Point(0, horizon), new Point(w, horizon));
    }

    // ---------------------------------------------------------------- a lava lamp

    private static readonly Color[] Lava = [C(0xFF, 0x4C, 0x78), C(0xFF, 0x8C, 0x32), C(0xB4, 0x3C, 0xFF), C(0xFF, 0x5A, 0xB4), C(0xFF, 0xC8, 0x3C), C(0x78, 0x50, 0xFF)];

    /// <summary>Drops of warm wax that rise, sink, touch and flow together: at each point, how near they all are makes its colour and its edge.</summary>
    private void DrawLava(DrawingContext dc, double w, double h)
    {
        dc.DrawRectangle(Sky(Color.FromArgb(0x50, 0x3C, 0x0A, 0x3C), Color.FromArgb(0x80, 0x5A, 0x14, 0x1E)), null, new Rect(0, 0, w, h));
        int n = Lava.Length;
        // (plain numbers side by side: this is worked out for some twenty thousand points)
        Span<double> atX = stackalloc double[n], atY = stackalloc double[n], reach = stackalloc double[n], far = stackalloc double[n], red = stackalloc double[n], green = stackalloc double[n], blue = stackalloc double[n];
        for (int i = 0; i < n; i++)
        {
            double p = _t * (0.17 + 0.03 * i) + i * 2.4, r = (Compact ? h * 0.40 : Math.Min(w * 0.085, 48)) * (0.8 + 0.25 * Math.Sin(p * 1.7 + i));
            (atX[i], atY[i], reach[i]) = (w * (0.08 + 0.84 * (i + 0.5) / n) + r * 0.9 * Math.Sin(p * 0.8), h * (0.5 - 0.52 * Math.Sin(p)), r * r);
            (red[i], green[i], blue[i]) = (Lava[i].R, Lava[i].G, Lava[i].B);
        }
        var (pw, ph) = Small(w, h, Compact ? 2.2 : 4);
        double dx = w / (pw - 1), dy = h / (ph - 1);
        for (int y = 0; y < ph; y++)
        {
            for (int i = 0; i < n; i++) far[i] = (y * dy - atY[i]) * (y * dy - atY[i]) + 1;
            for (int x = 0; x < pw; x++)
            {
                double near = 0, all = 0, r = 0, g = 0, b = 0;
                for (int i = 0; i < n; i++)
                {
                    double ax = x * dx - atX[i], f = reach[i] / (ax * ax + far[i]), k = f * f;
                    near += f; all += k;
                    r += red[i] * k; g += green[i] * k; b += blue[i] * k;
                }
                if (near < 0.42) continue;
                // the drop itself from 1 on; round it a glow that fades out
                double edge = Math.Clamp((near - 0.76) / 0.46, 0, 1), a = 0.20 * Math.Clamp((near - 0.42) / 0.6, 0, 1) + 0.52 * edge * edge * (3 - 2 * edge), lit = near < 1 ? 0 : 0.34 * (1 - Math.Exp(-(near - 1) * 0.3));
                double R = r / all, G = g / all, B = b / all;
                Add(y * pw + x, R + (255 - R) * lit, G + (255 - G) * lit, B + (255 - B) * lit, a);
            }
        }
        DrawSmall(dc, w, h);
    }

    // ---------------------------------------------------------------- a wood at night

    private Geometry? _trees;
    private Size _treesFor;

    /// <summary>A row of firs along the bottom, for this size (made once).</summary>
    private Geometry Trees(double w, double h)
    {
        if (_trees != null && _treesFor == new Size(w, h)) return _trees;
        var rnd = new Random(4);
        var g = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var c = g.Open())
        {
            double step = Compact ? 9 : 26;
            for (double x = -step; x < w + step; x += step * (0.6 + rnd.NextDouble() * 0.6))
            {
                double tall = (Compact ? 13 : Math.Clamp(h * 0.17, 44, 90)) * (0.55 + 0.6 * rnd.NextDouble()), half = tall * 0.22;
                for (int tier = 0; tier < 4; tier++)
                {
                    double top = h - tall + tall * 0.20 * tier, low = top + tall * 0.42, wide = half * (0.42 + 0.22 * tier);
                    c.BeginFigure(new Point(x, top), true, true);
                    c.LineTo(new Point(x + wide, Math.Min(low, h + 2)), true, true);
                    c.LineTo(new Point(x - wide, Math.Min(low, h + 2)), true, true);
                }
            }
        }
        g.Freeze();
        _treesFor = new Size(w, h);
        return _trees = g;
    }

    private void DrawForest(DrawingContext dc, double w, double h)
    {
        dc.DrawRectangle(Sky(Color.FromArgb(0x70, 0x0C, 0x1E, 0x3C), Color.FromArgb(0x90, 0x0F, 0x32, 0x32)), null, new Rect(0, 0, w, h));
        if (!Compact)
        {
            var moon = new Point(w * 0.86, 70);
            dc.DrawEllipse(SoftLight(C(0xE6, 0xF0, 0xFF), 0.28), null, moon, 70, 70);
            dc.DrawEllipse(Tone(C(0xF0, 0xF4, 0xFF), 0.85), null, moon, 15, 15);
        }
        // mist between the trees
        for (int i = 0; i < 3; i++)
            dc.DrawEllipse(SoftLight(C(0x9C, 0xDC, 0xD2), 0.13), null, new Point(w * (0.2 + 0.3 * i + 0.08 * Math.Sin(_t * 0.12 + i * 2)), h * (Compact ? 0.9 : 0.88)), w * 0.3, h * (Compact ? 0.5 : 0.12));
        dc.DrawGeometry(Tone(C(0x06, 0x14, 0x14), 0.9), null, Trees(w, h));
        for (int i = 0; i < (Compact ? 6 : _motes.Length); i++)
        {
            var m = _motes[i];
            double a = _t * 0.35 * m.Pace + m.Phase;
            var at = new Point(w * m.X + (Compact ? 12 : 34) * Math.Sin(a) + 9 * Math.Sin(a * 2.7), h * (Compact ? 0.45 + 0.4 * m.Y : 0.62 + 0.32 * m.Y) + (Compact ? 4 : 16) * Math.Cos(a * 1.4));
            double shine = Math.Pow(Wave(_t * 1.3 * m.Pace + m.Phase), 2);
            dc.DrawEllipse(SoftLight(C(0xD2, 0xFF, 0x64), 0.75 * shine), null, at, Compact ? 5 : 9, Compact ? 5 : 9);
            dc.DrawEllipse(Tone(C(0xF5, 0xFF, 0xC8), shine), null, at, 1.1, 1.1);
        }
    }

    // ---------------------------------------------------------------- clouds at sunset

    private static readonly Geometry Cloud = MakeCloud();
    private static readonly Brush CloudFill = Sky(Color.FromArgb(0x66, 0xFF, 0xF0, 0xF5), Color.FromArgb(0x1C, 0xFF, 0xB4, 0xC8));

    /// <summary>A cloud a hundred wide: puffs over a flat base, one outline.</summary>
    private static Geometry MakeCloud()
    {
        Geometry g = new RectangleGeometry(new Rect(10, 26, 80, 14), 7, 7);
        foreach (var (x, y, r) in new[] { (26.0, 26.0, 12.0), (44, 18, 17), (64, 21, 14), (78, 28, 10) })
            g = Geometry.Combine(g, new EllipseGeometry(new Point(x, y), r, r), GeometryCombineMode.Union, null);
        g.Freeze();
        return g;
    }

    private void DrawClouds(DrawingContext dc, double w, double h)
    {
        dc.DrawRectangle(Sky(Color.FromArgb(0x70, 0x28, 0x46, 0x8C), Color.FromArgb(0x80, 0xC8, 0x5A, 0x78)), null, new Rect(0, 0, w, h));
        dc.DrawEllipse(SoftLight(C(0xFF, 0xC8, 0x82), 0.45), null, new Point(w * 0.8, h * 0.95), w * 0.35, Math.Max(h * 0.35, 24));
        for (int i = 0; i < (Compact ? 4 : _motes.Length); i++)
        {
            var m = _motes[i];
            double k = (Compact ? 0.42 : 1.1) * (0.6 + 0.9 * m.Size), wide = 100 * k, x = Frac(m.X + _t * 0.006 * m.Pace) * (w + wide) - wide, y = h * (Compact ? 0.1 + 0.5 * m.Y : 0.12 + 0.68 * m.Y);
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, x, y));
            dc.DrawGeometry(CloudFill, null, Cloud);
            dc.Pop();
        }
    }

    // ---------------------------------------------------------------- falling signs

    private static ImageSource[]? _signs;

    /// <summary>A few columns of signs, brightest at the lower end: pictures made once, moved after that.</summary>
    private static ImageSource[] Signs()
    {
        if (_signs != null) return _signs;
        const string all = "0123456789ABCDEFXYZЖЯФЦЭЮ<>+*=/#$";
        var rnd = new Random(8);
        var face = new Typeface("Consolas");
        return _signs = Enumerable.Range(0, 11).Select(_ =>
        {
            const int n = 15;
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
                for (int i = 0; i < n; i++)
                {
                    double k = (i + 1.0) / n;
                    var c = i == n - 1 ? C(0xDC, 0xFF, 0xE6) : C(0x46, 0xE6, 0x82);
                    var t = new FormattedText(all[rnd.Next(all.Length)].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 13, Tone(c, i == n - 1 ? 1 : 0.75 * k * k), 1.5);
                    dc.DrawText(t, new Point(7 - t.Width / 2, i * 15));
                }
            var bmp = new RenderTargetBitmap(21, (int)(n * 15 * 1.5), 144, 144, PixelFormats.Pbgra32);
            bmp.Render(v);
            bmp.Freeze();
            return (ImageSource)bmp;
        }).ToArray();
    }

    private void DrawSigns(DrawingContext dc, double w, double h)
    {
        var signs = Signs();
        double k = Compact ? 0.62 : 1, step = 15 * k, tall = 225 * k;
        int columns = Math.Min((int)(w / step) + 1, _motes.Length);
        dc.PushOpacity(0.72);
        for (int i = 0; i < columns; i++)
        {
            var m = _motes[i];
            double y = Frac(m.Y + _t * 0.10 * m.Pace * (Compact ? 1 : 1.2)) * (h + tall) - tall;
            dc.DrawImage(signs[(i * 4 + i / signs.Length) % signs.Length], new Rect(i * step, y, 14 * k, tall));
        }
        dc.Pop();
    }
}
