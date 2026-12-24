using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>
/// Own: a program's icon looked at closely, to fill a circle with it: where in its picture the icon itself is, whether it is a
/// solid square or disc (then it can be the whole circle), and its main colour (to put behind one that isn't). Pure sums over the pixels.
/// </summary>
public static class IconArt
{
    /// <param name="Box">the part of the picture that isn't empty</param>
    /// <param name="Solid">nothing of the circle inside that box is empty: cut to the circle, it fills it</param>
    /// <param name="Main">the colour it is seen as</param>
    public sealed record Shape(Int32Rect Box, bool Solid, Color Main);

    private static readonly ConditionalWeakTable<BitmapSource, Shape> Known = [];

    public static Shape Of(BitmapSource picture) => Known.GetValue(picture, p =>
    {
        var bgra = p.Format == PixelFormats.Bgra32 ? p : new FormatConvertedBitmap(p, PixelFormats.Bgra32, null, 0);
        var px = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        return Read(px, bgra.PixelWidth, bgra.PixelHeight);
    });

    public static Shape Read(byte[] bgra, int w, int h)
    {
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (bgra[(y * w + x) * 4 + 3] >= 24) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        if (x1 < 0) return new(new Int32Rect(0, 0, w, h), false, Colors.Gray);
        int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
        bool solid = false;
        if (Math.Min(bw, bh) >= 0.86 * Math.Max(bw, bh))
        {
            int inside = 0, there = 0;
            for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++)
                {
                    // a hair inside the rim, which is soft in every round icon
                    double dx = (x + 0.5) / bw * 2 - 1, dy = (y + 0.5) / bh * 2 - 1;
                    if (dx * dx + dy * dy > 0.88) continue;
                    inside++;
                    if (bgra[((y + y0) * w + x + x0) * 4 + 3] >= 200) there++;
                }
            solid = inside > 0 && there >= 0.985 * inside;
        }
        // the main colour from what is there: an empty pixel is black in the bytes
        var seen = new byte[bgra.Length];
        int n = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
            if (bgra[i + 3] >= 128) { seen[n] = bgra[i]; seen[n + 1] = bgra[i + 1]; seen[n + 2] = bgra[i + 2]; seen[n + 3] = 255; n += 4; }
        return new(new Int32Rect(x0, y0, bw, bh), solid, n == 0 ? Colors.Gray : ColorTools.Dominant(seen[..n], n / 4, 1));
    }

    /// <summary>A circle's colour after its icon: the icon's own where it covers the circle anyway, else a deep one of the same hue (a pale one under a dark icon), or the icon would be lost on it.</summary>
    public static Color Behind(Shape icon)
    {
        if (icon.Solid) return icon.Main;
        var (h, s, v) = ColorTools.ToHsv(icon.Main);
        return v >= 0.4 ? ColorTools.FromHsv(h, s * 0.75, 0.26) : ColorTools.FromHsv(h, s * 0.22, 0.95);
    }

    /// <summary>One colour can be told from the other lying under it.</summary>
    public static bool Reads(Color ink, Color plate) => WallpaperLayout.Contrast(WallpaperLayout.Luminance(ink), WallpaperLayout.Luminance(plate)) >= 1.25;

    /// <summary>White or near-black, whichever reads on this colour.</summary>
    public static Color InkOn(Color plate) => WallpaperLayout.Contrast(1, WallpaperLayout.Luminance(plate)) >= 2.6 ? Colors.White : Color.FromRgb(0x1C, 0x1C, 0x1E);
}
