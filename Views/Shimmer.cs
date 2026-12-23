using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Views;

/// <summary>
/// Own: the light that seeps into the folded island from its lower edge, as two small ready pictures: a band of colours that
/// repeats itself and slides along. It was drawn as a blurred rectangle under two masks, blurred anew for each of its frames and
/// for each of what moves over it: more work than all the rest of the folded island together. It looks the same.
/// </summary>
public static class Shimmer
{
    private const int Side = 64;             // points each way: of such a size the graphics card repeats it by itself
    private const double Soft = 14 / 3.0;    // how far the colours run into one another (DIP): what a blur of radius 14 does
    private const double Below = 12;         // the light comes from so far below the island

    /// <summary>The light inside the island: strongest at its foot, nothing from its middle up.</summary>
    public static ImageBrush Light(Color[] colours, Size island, Transform slide)
    {
        var at = Room(island.Height);
        return Brush(Picture(colours, Soft / (island.Width / 2), Soft / (at.Height * island.Height),
            y => y is < 0.5 or > 1 ? 0 : y < 0.85 ? 0.44 * (y - 0.5) / 0.35 : 0.44 + 0.25 * (y - 0.85) / 0.15), at, slide);
    }

    /// <summary>The line along the inside of its edge.</summary>
    public static ImageBrush Edge(Color[] colours, Transform slide) =>
        Brush(Picture(colours, 0, 0, y => 0.55 * Math.Clamp((y - 0.45) / 0.55, 0, 1)), new Rect(0, 0, 0.5, 1), slide);

    /// <summary>One turn of the colours takes half the island's width; the light's own height goes with the island's.</summary>
    public static Rect Room(double height) => new(0, 0, 0.5, 1 + Below / Math.Max(1, height));

    // (every other row of them upside down: at its upper end it meets itself, not its foot)
    private static ImageBrush Brush(ImageSource picture, Rect room, Transform slide) =>
        new(picture) { Stretch = Stretch.Fill, TileMode = TileMode.FlipY, Viewport = room, RelativeTransform = slide };

    /// <summary>The colours from left to right and round to the first again, so strong from the top down; each way softened by its own spread (a part of the picture).</summary>
    private static BitmapSource Picture(Color[] colours, double softX, double softY, Func<double, double> strength)
    {
        double Part(Func<Color, byte> of, double u)
        {
            double at = (u - Math.Floor(u)) * colours.Length;
            int i = (int)at % colours.Length;
            return of(colours[i]) + (of(colours[(i + 1) % colours.Length]) - of(colours[i])) * (at - Math.Floor(at));
        }
        var dots = new byte[Side * Side * 4];
        for (int x = 0; x < Side; x++)
        {
            double u = (x + 0.5) / Side;
            double r = Softened(v => Part(c => c.R, v), u, softX), g = Softened(v => Part(c => c.G, v), u, softX), b = Softened(v => Part(c => c.B, v), u, softX);
            for (int y = 0; y < Side; y++)
            {
                double a = Softened(strength, (y + 0.5) / Side, softY);
                int i = (y * Side + x) * 4;
                (dots[i], dots[i + 1], dots[i + 2], dots[i + 3]) = ((byte)(b * a + 0.5), (byte)(g * a + 0.5), (byte)(r * a + 0.5), (byte)(255 * a + 0.5));
            }
        }
        var picture = BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Pbgra32, null, dots, Side * 4);
        picture.Freeze();
        return picture;
    }

    private static double Softened(Func<double, double> of, double at, double spread)
    {
        if (spread <= 0) return of(at);
        double sum = 0, all = 0;
        for (int i = -12; i <= 12; i++)
        {
            double far = i / 4.0, w = Math.Exp(-far * far / 2);
            sum += w * of(at + far * spread);
            all += w;
        }
        return sum / all;
    }
}
