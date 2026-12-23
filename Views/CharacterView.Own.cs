using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: three more characters, drawn like the others in code around the centre of a 30 × 22 box: a rat with a long tail, a
/// hamster that keeps chewing, and a twenty-sided die. The die is a real one: twenty faces turned in space, leaning to where
/// the cursor is; whatever makes the others hop has it rolled.
/// </summary>
public sealed partial class CharacterView
{
    private static readonly Brush RatFur = Rgb(0x74, 0x6F, 0x7E), RatLight = Rgb(0xA5, 0x9E, 0xAC), RatPink = Rgb(0xF2, 0x9C, 0xA6), RatTail = Rgb(0xE0, 0x8A, 0x96),
        Cheese = Rgb(0xFF, 0xCE, 0x4A), CheeseHole = Rgb(0xE0, 0xA0, 0x24);
    private static readonly Pen RatTailPen = FrozenPen(RatTail, 1.7), RatWhisker = FrozenPen(Rgb(0xD8, 0xD4, 0xDE), 0.55);

    private void DrawRat(DrawingContext dc, double cx, double y, CharacterMood mood)
    {
        // the tail goes behind and never quite stops
        double swing = Math.Sin(_t * (mood == CharacterMood.Music ? 7 : mood == CharacterMood.Sleep ? 0.8 : 2.1)) * (mood == CharacterMood.Music ? 1.4 + _beat * 2.4 : 1.1);
        var tail = new StreamGeometry();
        using (var c = tail.Open())
        {
            c.BeginFigure(new Point(cx + 5.5, y + 7), false, false);
            c.BezierTo(new Point(cx + 12.5, y + 9.2), new Point(cx + 14 + swing * 0.4, y + 3.5), new Point(cx + 11.4 + swing, y + 0.2), true, true);
            c.BezierTo(new Point(cx + 10 + swing, y - 1.8), new Point(cx + 12.4 + swing * 1.3, y - 4), new Point(cx + 13.4 + swing * 0.9, y - 5.6), true, true);
        }
        dc.DrawGeometry(null, RatTailPen, tail);
        double twitch = Math.Sin(_t * 1.7 + 0.6) > 0.95 ? 0.9 : 0;
        foreach (var side in new[] { -1, 1 })
        {
            var ear = new Point(cx + side * 6.7, y - 6 - (side < 0 ? twitch : 0));
            dc.DrawEllipse(RatFur, null, ear, 3.4, 3.5);
            dc.DrawEllipse(RatPink, null, new Point(ear.X + side * 0.2, ear.Y + 0.4), 2, 2.1);
        }
        // a head that runs out into a snout
        var head = new StreamGeometry();
        using (var c = head.Open())
        {
            c.BeginFigure(new Point(cx, y - 7.4), true, true);
            c.BezierTo(new Point(cx + 7.4, y - 7.4), new Point(cx + 9.6, y - 1.4), new Point(cx + 7.4, y + 2.2), true, true);
            c.BezierTo(new Point(cx + 6, y + 4.6), new Point(cx + 3.6, y + 8.4), new Point(cx, y + 8.4), true, true);
            c.BezierTo(new Point(cx - 3.6, y + 8.4), new Point(cx - 6, y + 4.6), new Point(cx - 7.4, y + 2.2), true, true);
            c.BezierTo(new Point(cx - 9.6, y - 1.4), new Point(cx - 7.4, y - 7.4), new Point(cx, y - 7.4), true, true);
        }
        dc.DrawGeometry(RatFur, null, head);
        dc.DrawEllipse(RatLight, null, new Point(cx, y + 4.7), 3.7, 3.2);
        DarkEyes(dc, cx, y - 1.2, 3.9, 1.95, 2.3, mood);
        // it sniffs: the nose goes up and down in short spells
        double sniff = mood == CharacterMood.Sleep ? 0 : Math.Sin(_t * 0.9) > 0.2 ? Math.Sin(_t * 15) * 0.35 : 0;
        foreach (var side in new[] { -1, 1 })
            for (int i = 0; i < 2; i++)
                dc.DrawLine(RatWhisker, new Point(cx + side * 2.8, y + 4 + i * 1.1), new Point(cx + side * 9.4, y + 2.6 + i * 2.6 + sniff * (i == 0 ? 1 : -1)));
        // two long teeth, further out when it is glad
        double teeth = mood is CharacterMood.Happy ? 2.6 : mood == CharacterMood.Music ? 1.7 + _beat : 1.7;
        dc.DrawRoundedRectangle(Paper, InkHair, new Rect(cx - 1.35, y + 5.6, 1.3, teeth), 0.35, 0.35);
        dc.DrawRoundedRectangle(Paper, InkHair, new Rect(cx + 0.05, y + 5.6, 1.3, teeth), 0.35, 0.35);
        dc.DrawEllipse(RatPink, null, new Point(cx, y + 3.2 + sniff), 1.55, 1.15);
        if (mood == CharacterMood.Happy)
        {
            // something worth being glad about
            dc.DrawGeometry(Cheese, null, Poly(cx - 13.4, y + 8.6, cx - 5.6, y + 8.6, cx - 6.4, y + 4.4));
            dc.DrawEllipse(CheeseHole, null, new Point(cx - 8.6, y + 7.4), 0.8, 0.7);
            dc.DrawEllipse(CheeseHole, null, new Point(cx - 6.9, y + 6.3), 0.55, 0.5);
        }
    }

    private static readonly Pen InkHair = FrozenPen(Frozen(new SolidColorBrush(Color.FromArgb(0x70, 0x1B, 0x1B, 0x1F))), 0.35);

    private static readonly Brush HamFur = Rgb(0xEC, 0xA6, 0x58), HamDeep = Rgb(0xC9, 0x7F, 0x38), HamCream = Rgb(0xFF, 0xF1, 0xDC), HamPaw = Rgb(0xF7, 0xC4, 0xA4),
        Seed = Rgb(0x3E, 0x36, 0x34), SeedStripe = Rgb(0xE8, 0xE0, 0xD6);

    private void DrawHamster(DrawingContext dc, double cx, double y, CharacterMood mood)
    {
        // it chews in spells, one cheek after the other; the music goes into both
        bool chews = mood is CharacterMood.Idle or CharacterMood.Happy or CharacterMood.Typing && Math.Sin(_t * 0.7 + 0.4) > -0.25;
        double chew = chews ? Math.Sin(_t * 13) : 0, puff = mood == CharacterMood.Music ? _beat * 1.3 : mood == CharacterMood.Sleep ? Math.Sin(_t * 1.2) * 0.35 : 0;
        foreach (var side in new[] { -1, 1 })
        {
            dc.DrawEllipse(HamFur, null, new Point(cx + side * 6.6, y - 6.2), 2.7, 2.8);
            dc.DrawEllipse(HamPaw, null, new Point(cx + side * 6.6, y - 5.8), 1.45, 1.6);
        }
        dc.DrawEllipse(HamFur, null, new Point(cx, y + 0.8), 10, 8.2);
        // a darker stripe from the brow back, a pale muzzle and cheeks that stand out past the head
        dc.PushClip(new EllipseGeometry(new Point(cx, y + 0.8), 10, 8.2));
        dc.DrawGeometry(HamDeep, null, Poly(cx - 1.9, y - 8, cx + 1.9, y - 8, cx + 0.7, y - 3.4, cx - 0.7, y - 3.4));
        dc.Pop();
        foreach (var side in new[] { -1, 1 })
            dc.DrawEllipse(HamCream, null, new Point(cx + side * 5.7, y + 4), 4.7 + puff + Math.Max(0, side * chew) * 0.55, 4 + puff * 0.7 + Math.Max(0, side * chew) * 0.3);
        dc.DrawEllipse(HamCream, null, new Point(cx, y + 4.4), 4, 3.7);
        DarkEyes(dc, cx, y - 1.2, 4.4, 2, 2.35, mood);
        Blush(dc, cx - 7.4, y + 3.2, 1.5);
        Blush(dc, cx + 7.4, y + 3.2, 1.5);
        dc.DrawEllipse(RatPink, null, new Point(cx, y + 1.9), 1.05, 0.75);
        if (mood == CharacterMood.Sleep) { Mouth(dc, cx, y + 4, mood, 1, Ink); return; }
        // a sunflower seed in both paws, nibbled at from the top
        double lift = chew * 0.25;
        dc.PushTransform(new TranslateTransform(0, lift));
        dc.DrawGeometry(Seed, null, SeedShape(cx, y + 6.1));
        dc.DrawLine(FrozenPen(SeedStripe, 0.45), new Point(cx, y + 4.4), new Point(cx, y + 8));
        dc.Pop();
        dc.DrawEllipse(HamPaw, null, new Point(cx - 2.3, y + 7 + lift), 1.5, 1.15);
        dc.DrawEllipse(HamPaw, null, new Point(cx + 2.3, y + 7 + lift), 1.5, 1.15);
    }

    private static Geometry SeedShape(double x, double y)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y - 2.8), true, true);
            c.QuadraticBezierTo(new Point(x + 2.5, y + 0.4), new Point(x, y + 2.4), true, true);
            c.QuadraticBezierTo(new Point(x - 2.5, y + 0.4), new Point(x, y - 2.8), true, true);
        }
        g.Freeze();
        return g;
    }

    // ------------------------------------------------------------------ the die

    /// <summary>Its corners on a unit ball and its faces by their corners, turned so that one face looks at us, a corner up.</summary>
    private static readonly (Vector3D[] Corners, int[][] Faces) Die = MakeDie();
    internal static readonly Brush[] DieRuby = Ramp(Color.FromRgb(0x4E, 0x0D, 0x22), Color.FromRgb(0xB4, 0x1E, 0x3C), Color.FromRgb(0xF2, 0x5B, 0x6C)),
        DieGold = Ramp(Color.FromRgb(0x6E, 0x3E, 0x06), Color.FromRgb(0xE0, 0x9A, 0x1E), Color.FromRgb(0xFF, 0xE0, 0x7A)),
        DieGrey = Ramp(Color.FromRgb(0x22, 0x20, 0x26), Color.FromRgb(0x56, 0x50, 0x5C), Color.FromRgb(0x92, 0x8A, 0x98)),
        DieSea = Ramp(Color.FromRgb(0x06, 0x22, 0x3C), Color.FromRgb(0x1C, 0x6C, 0x9E), Color.FromRgb(0x7C, 0xD0, 0xEE)),
        DieMoss = Ramp(Color.FromRgb(0x0E, 0x2A, 0x16), Color.FromRgb(0x3C, 0x82, 0x44), Color.FromRgb(0xA6, 0xDC, 0x8A));
    private static readonly Pen DieEdge = FrozenPen(Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xE8, 0xE0))), 0.4);
    private static readonly Brush DieInk = Rgb(0xFF, 0xF3, 0xDC), DieInkDark = Rgb(0x55, 0x2A, 0x02);
    private static readonly Typeface DieFace = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private int _rolled = 20;
    private double _rollAt = double.NegativeInfinity;
    private const double RollTime = 1.0;

    /// <summary>What the die shows.</summary>
    internal int Rolled => _rolled;

    /// <summary>It is thrown: it tumbles for a second and stops at another number.</summary>
    private void RollDie()
    {
        if (_kind != "d20") return;
        int was = _rolled;
        while (_rolled == was) _rolled = _rng.Next(1, 21);
        _rollAt = _real;
    }

    private static Brush[] Ramp(Color dark, Color mid, Color light) => [.. Enumerable.Range(0, 9).Select(i =>
    {
        double t = i / 4.0;
        Color a = t < 1 ? dark : mid, b = t < 1 ? mid : light;
        t = t < 1 ? t : t - 1;
        return Rgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    })];

    private static (Vector3D[], int[][]) MakeDie()
    {
        double f = (1 + Math.Sqrt(5)) / 2;
        var v = new List<Vector3D>();
        foreach (double a in new[] { -1.0, 1 })
            foreach (double b in new[] { -f, f }) { v.Add(new(0, a, b)); v.Add(new(a, b, 0)); v.Add(new(b, 0, a)); }
        for (int i = 0; i < v.Count; i++) { var one = v[i]; one.Normalize(); v[i] = one; }
        double edge = Enumerable.Range(1, 11).Min(i => (v[0] - v[i]).Length) * 1.01;
        var faces = new List<int[]>();
        for (int i = 0; i < 12; i++)
            for (int j = i + 1; j < 12; j++)
                for (int k = j + 1; k < 12; k++)
                    if ((v[i] - v[j]).Length < edge && (v[j] - v[k]).Length < edge && (v[i] - v[k]).Length < edge)
                        faces.Add(Vector3D.DotProduct(Vector3D.CrossProduct(v[j] - v[i], v[k] - v[i]), v[i]) > 0 ? [i, j, k] : [i, k, j]);
        // the first face turned to us: its middle along z, one of its corners up (y goes down on the screen)
        var z = v[faces[0][0]] + v[faces[0][1]] + v[faces[0][2]];
        z.Normalize();
        var up = v[faces[0][0]] - z * Vector3D.DotProduct(v[faces[0][0]], z);
        up.Normalize();
        var y = -up;
        var x = Vector3D.CrossProduct(y, z);
        return ([.. v.Select(p => new Vector3D(Vector3D.DotProduct(p, x), Vector3D.DotProduct(p, y), Vector3D.DotProduct(p, z)))], [.. faces]);
    }

    private void DrawDie(DrawingContext dc, double cx, double y, CharacterMood mood)
    {
        double since = _real - _rollAt, roll = since < RollTime ? 1 - since / RollTime : 0;
        double left = roll * roll * roll;   // it slows down as it comes to rest
        double yaw = _measuring ? 0 : _lookX * 0.42 + Math.Sin(_t * 0.9) * 0.05, pitch = _measuring ? 0 : _lookY * -0.36, turn = 0;
        if (mood == CharacterMood.Think) yaw += _t * 1.6;
        if (mood == CharacterMood.Music) { turn = Math.Sin(_t * 7) * (0.07 + _beat * 0.16); yaw += Math.Sin(_t * 3.5) * (0.1 + _beat * 0.25); }
        if (mood == CharacterMood.Sleep) { yaw = 0.25; pitch = 0.2; turn = 0.35 + Math.Sin(_t * 0.8) * 0.04; }
        yaw += left * 11; pitch += left * 8; turn += left * 4;
        y -= roll > 0 ? Math.Abs(Math.Sin(since / RollTime * Math.PI * 2.5)) * 3.4 * roll : 0;

        // twenty: gold; one: it has turned grey with shame
        var shades = roll > 0 || since > 6 ? DieRuby : _rolled == 20 ? DieGold : _rolled == 1 ? DieGrey : DieRuby;
        var (mid, cornerUp) = TurnedDie(dc, new Point(cx, y), 9.4, yaw, pitch, turn, shades, mood == CharacterMood.Sleep ? 0.7 : 1);
        if (_measuring) return;

        // the number, on the face that looks at us most, leaning with it
        int shown = roll > 0.12 ? 1 + (int)(_real * 17) % 20 : _rolled;
        var text = new FormattedText(shown.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, DieFace, 7.4, shades == DieGold ? DieInkDark : DieInk, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.PushTransform(new RotateTransform(roll > 0 ? turn * 57.3 : Math.Clamp(turn, -0.5, 0.5) * 57.3, mid.X, mid.Y));
        // its feet to the nearest side: a corner of the face is always up or down, whichever way it stands
        dc.DrawText(text, new Point(mid.X - text.Width / 2, mid.Y - text.Height / 2 + (cornerUp ? 0.7 : -0.7)));
        dc.Pop();
        if (roll > 0 || since > 3 || _rolled != 20) return;
        // a natural twenty is worth a few sparks
        for (int i = 0; i < 5; i++)
        {
            double a = i * Math.Tau / 5 + 0.5, far = 9 + since * 2.2, s = Math.Max(0, 1.3 - since * 0.42) * (0.7 + 0.3 * Math.Sin(_t * 12 + i * 2));
            var p = new Point(cx + Math.Cos(a) * far * 1.2, y + Math.Sin(a) * far * 0.85);
            dc.DrawGeometry(Yellow, null, Poly(p.X, p.Y - s * 1.6, p.X + s * 0.45, p.Y - s * 0.45, p.X + s * 1.6, p.Y, p.X + s * 0.45, p.Y + s * 0.45, p.X, p.Y + s * 1.6, p.X - s * 0.45, p.Y + s * 0.45, p.X - s * 1.6, p.Y, p.X - s * 0.45, p.Y - s * 0.45));
        }
    }

    /// <summary>
    /// A die so large (r: from its middle to its corners) turned in space: round its height, towards us, and in the picture.
    /// Gives back the middle of the face that looks at us most, and whether that one stands on a side with a corner up.
    /// </summary>
    internal static (Point Mid, bool CornerUp) TurnedDie(DrawingContext dc, Point middle, double r, double yaw, double pitch, double turn, Brush[] shades, double bright = 1)
    {
        double cyaw = Math.Cos(yaw), syaw = Math.Sin(yaw), cp = Math.Cos(pitch), sp = Math.Sin(pitch), ct = Math.Cos(turn), st = Math.Sin(turn);
        var at = new Point[12];
        var space = new Vector3D[12];
        for (int i = 0; i < 12; i++)
        {
            var p = Die.Corners[i];
            (p.X, p.Z) = (p.X * cyaw + p.Z * syaw, p.Z * cyaw - p.X * syaw);
            (p.Y, p.Z) = (p.Y * cp - p.Z * sp, p.Z * cp + p.Y * sp);
            (p.X, p.Y) = (p.X * ct - p.Y * st, p.Y * ct + p.X * st);
            space[i] = p;
            double near = 1 + p.Z * 0.24;   // looked at from close by: the face in front is the big one
            at[i] = new Point(middle.X + p.X * r * near, middle.Y + p.Y * r * near);
        }
        int front = 0;
        double most = -2;
        for (int k = 0; k < Die.Faces.Length; k++)
        {
            var f = Die.Faces[k];
            // turned to us or away: by the way round its corners come on the screen
            double way = (at[f[1]].X - at[f[0]].X) * (at[f[2]].Y - at[f[0]].Y) - (at[f[1]].Y - at[f[0]].Y) * (at[f[2]].X - at[f[0]].X);
            if (way <= 0.01) continue;
            var n = space[f[0]] + space[f[1]] + space[f[2]];
            n.Normalize();
            if (n.Z > most) { most = n.Z; front = k; }
            // light from above, a little from the left, and a little more on what looks at us
            double light = 0.42 + 0.34 * (-0.42 * n.X - 0.78 * n.Y + 0.46 * n.Z) + 0.26 * Math.Pow(Math.Max(0, n.Z), 3);
            dc.DrawGeometry(shades[(int)Math.Clamp(Math.Round(light * bright * 8), 0, 8)], DieEdge, Poly(at[f[0]].X, at[f[0]].Y, at[f[1]].X, at[f[1]].Y, at[f[2]].X, at[f[2]].Y));
        }
        var face = Die.Faces[front];
        var mid = new Point((at[face[0]].X + at[face[1]].X + at[face[2]].X) / 3, (at[face[0]].Y + at[face[1]].Y + at[face[2]].Y) / 3);
        return (mid, Enumerable.Range(0, 3).Min(i => at[face[i]].Y - mid.Y) < -Enumerable.Range(0, 3).Max(i => at[face[i]].Y - mid.Y));
    }

#if DEBUG
    /// <summary>Tests: these characters in every mood and with every emotion, large, on one dark sheet; the bottom row as big as in the capsule.</summary>
    internal static System.Windows.Media.Imaging.BitmapSource MoodSheet(string[] kinds)
    {
        const double cell = 34, zoom = 4;
        var looks = new List<(string, Action<CharacterView>)>
        {
            ("idle", _ => { }), ("left", c => { c._lookX = -1; c._lookY = 0.4; }), ("right", c => { c._lookX = 1; c._lookY = -0.8; }), ("music", c => { c.Mood = CharacterMood.Music; c._beat = 0.8; }), ("happy", c => c._happy = 1),
            ("think", c => c.Mood = CharacterMood.Think), ("sleep", c => c.Mood = CharacterMood.Sleep), ("blink", c => c._blink = 0.9), ("hat", c => c.Hat = true),
        };
        foreach (var e in Enum.GetValues<Emotion>()) if (e != Emotion.None) looks.Add((e.ToString(), c => { c._emote = e; c._emoteLeft = EmoteTime - 0.8; }));
        if (kinds.Contains("d20")) { looks.Add(("rolling", c => c._rollAt = c._real - 0.35)); looks.Add(("20", c => { c._rolled = 20; c._rollAt = c._real - 1.6; })); looks.Add(("1", c => { c._rolled = 1; c._rollAt = c._real - 1.6; })); looks.Add(("17", c => { c._rolled = 17; c._rollAt = c._real - 9; })); }
        var v = new DrawingVisual();
        double w = looks.Count * cell, h = kinds.Length * cell + 30;
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x0A, 0x0A, 0x0E)), null, new Rect(0, 0, w, h));
            for (int k = 0; k < kinds.Length; k++)
                for (int i = 0; i < looks.Count; i++)
                    foreach (bool small in new[] { false, true })
                    {
                        var ch = new CharacterView { Kind = kinds[k], Margin = new Thickness(2, 10, 2, 2), _t = 2.2, _real = 20 };
                        looks[i].Item2(ch);
                        var box = new System.Windows.Controls.Grid { Children = { ch } };
                        box.Measure(new Size(34, 34)); box.Arrange(new Rect(0, 0, 34, 34));
                        double z = small ? 1.25 : zoom;
                        var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(34 * z), (int)(34 * z), 96 * z, 96 * z, PixelFormats.Pbgra32);
                        b.Render(box);
                        if (small) { if (k * looks.Count + i < w / 9) dc.DrawImage(b, new Rect((k * looks.Count + i) * 9.5, kinds.Length * cell + 4, 34 * 1.25 / zoom, 34 * 1.25 / zoom)); }
                        else dc.DrawImage(b, new Rect(i * cell, k * cell, 34, 34));
                    }
        }
        var sheet = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(w * zoom), (int)(h * zoom), 96 * zoom, 96 * zoom, PixelFormats.Pbgra32);
        sheet.Render(v);
        return sheet;
    }
#endif
}
