using System.Windows.Media;

namespace DynamicIsland.Services;

/// <summary>
/// The plates under the island's content (tiles, rows, Home's blocks) by the user's two sliders, each from -100 to 100
/// with the theme's own look at 0. <paramref name="Light"/>: darker or lighter. <paramref name="Clear"/>: below 0 a plate gets
/// denser, down to one that hides what is under it (a photo, a moving scene, glass) and keeps its lightness; above 0 it thins
/// out, up to 100, where it isn't there at all. <paramref name="Tone"/>: a colour of their own, and how much of it they take
/// (<paramref name="Tint"/>, 0…100: at the end nothing is left of the theme's white).
/// </summary>
public readonly record struct TileLook(int Light = 0, int Clear = 0, Color? Tone = null, int Tint = 0)
{
    /// <summary>Past this white text on a plate gets hard to read.</summary>
    private const double Lightest = 0.42;

    private double Lighter => Math.Clamp(Light, -100, 100) / 100.0;
    private double Denser => Math.Clamp(-Clear, 0, 100) / 100.0;

    /// <summary>How much is left of what a plate has besides (its rim, a colour of its own), 1…0.</summary>
    public double Left => 1 - Math.Clamp(Clear, 0, 100) / 100.0;

    private double Toned => Tone == null ? 0 : Math.Clamp(Tint, 0, 100) / 100.0;

    /// <summary>A plate's colour, where the theme lays white of this strength (0…1) over the island.</summary>
    public Color Plate(Color island, bool dark, double white)
    {
        var plain = Plain(island, dark, white);
        double t = Toned;
        if (t == 0) return plain;
        var own = Own(dark, white);
        // between the two as they are seen: each counts for as much of it as there is
        double a = plain.A * (1 - t), b = own.A * t, sum = a + b;
        if (sum <= 0) return Color.FromArgb(0, own.R, own.G, own.B);
        byte At(byte x, byte y) => (byte)Math.Round((x * a + y * b) / sum);
        return Color.FromArgb((byte)Math.Round(sum), At(plain.R, own.R), At(plain.G, own.G), At(plain.B, own.B));
    }

    /// <summary>A plate all of its own colour, such that the island's text reads on it; its top a little lighter, as the theme's.</summary>
    private Color Own(bool dark, double white)
    {
        var c = dark ? ColorTools.DarkForWhiteText(Tone!.Value) : ColorTools.PaleForDarkText(Tone!.Value);
        double up = white * 0.35 + 0.35 * Math.Max(0, Lighter), down = 1 - (dark ? 0.75 : 0.28) * Math.Max(0, -Lighter);
        byte At(byte v) => (byte)Math.Round((v + (255 - v) * up) * down);
        return Color.FromArgb(Byte((0.8 + 0.2 * Math.Max(Denser, dark ? 0 : white)) * Left), At(c.R), At(c.G), At(c.B));
    }

    private Color Plain(Color island, bool dark, double white)
    {
        double solid = white + (1 - white) * Denser;
        if (!dark)
        {
            // white already: lighter only makes it solid, darker turns it grey
            solid += (1 - solid) * Math.Max(0, Lighter);
            byte v = Byte(1 - 0.28 * Math.Max(0, -Lighter));
            return Color.FromArgb(Byte(solid * Left), v, v, v);
        }
        // a dense plate is as light as the clear one was, its lower end a little lighter: flat colour looks darker than a shine
        double light = white + (0.10 - 0.45 * white) * Denser;
        light = Math.Min(Lightest, light * (Lighter > 0 ? 1 + 2.5 * Lighter : 1 + Lighter));
        solid = Math.Max(solid, light);
        double k = solid > 0 ? light / solid : 0;
        return Color.FromArgb(Byte(solid * Left), Mix(island.R, k), Mix(island.G, k), Mix(island.B, k));
    }

    /// <summary>A small button or chip on a plate, of the theme's own colour: it stays when the plate goes, or there would be nothing to press.</summary>
    public Color Chip(Color own, bool dark) => Color.FromArgb(Byte(own.A / 255.0 * (dark
        ? Lighter > 0 ? 1 + 1.2 * Lighter : 1 + 0.5 * Lighter
        : Lighter > 0 ? 1 - 0.4 * Lighter : 1 - 1.2 * Lighter)), own.R, own.G, own.B);

    /// <summary>The quieter text comes nearer to the main one as the plates come nearer to it: grey on grey is hard to read.</summary>
    public Color Quiet(Color own, bool dark)
    {
        double k = 0.65 * Math.Max(0, dark ? Lighter : -Lighter);
        byte to = dark ? (byte)0xFF : (byte)0x1C;
        byte At(byte v) => (byte)Math.Round(v + (to - v) * k);
        return Color.FromRgb(At(own.R), At(own.G), At(own.B));
    }

    /// <summary>The rim goes with the plate.</summary>
    public Color Rim(Color own) => Color.FromArgb(Byte(own.A / 255.0 * Left), own.R, own.G, own.B);

    private static byte Mix(byte from, double white) => (byte)Math.Round(from + (255 - from) * white);
    private static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
}
