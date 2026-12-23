using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>Colours taken from pictures (album covers, photos) — pure maths, unit-tested.</summary>
public static class ColorTools
{
    /// <summary>
    /// The colour a picture "feels like": an average of its pixels where vivid, mid-bright ones count most and
    /// near-black, near-white and grey ones hardly at all (so a dark cover with a red title reads red, not black).
    /// Pixels are BGRA, 4 bytes each.
    /// </summary>
    public static Color Dominant(byte[] bgra, int width, int height)
    {
        double r = 0, g = 0, b = 0, total = 0;
        for (int i = 0; i + 3 < bgra.Length && i < width * height * 4; i += 4)
        {
            double pb = bgra[i] / 255.0, pg = bgra[i + 1] / 255.0, pr = bgra[i + 2] / 255.0;
            double max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb));
            double sat = max <= 0 ? 0 : (max - min) / max;
            double light = (max + min) / 2;
            double weight = 0.05 + sat * sat * (1 - Math.Abs(light - 0.5) * 1.6);
            if (weight <= 0) weight = 0.01;
            r += pr * weight; g += pg * weight; b += pb * weight; total += weight;
        }
        if (total <= 0) return Color.FromRgb(0x40, 0x40, 0x48);
        return Color.FromRgb((byte)(r / total * 255), (byte)(g / total * 255), (byte)(b / total * 255));
    }

    /// <summary>The dominant colour of a bitmap (sampled down to 24×24 first).</summary>
    public static Color Dominant(BitmapSource bmp)
    {
        var small = new TransformedBitmap(bmp, new ScaleTransform(24.0 / Math.Max(1, bmp.PixelWidth), 24.0 / Math.Max(1, bmp.PixelHeight)));
        var conv = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);
        return Dominant(px, w, h);
    }

    /// <summary>
    /// A colour of the same hue dark enough for white text on it to reach 4.5:1 (keeps it as bright as allowed,
    /// so the glass still glows with the cover's colour).
    /// </summary>
    public static Color DarkForWhiteText(Color c)
    {
        for (double k = 1; k > 0.05; k -= 0.04)
        {
            var d = Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
            if (WallpaperLayout.Contrast(1, WallpaperLayout.Luminance(d)) >= 4.5) return d;
        }
        return Color.FromRgb((byte)(c.R * 0.05), (byte)(c.G * 0.05), (byte)(c.B * 0.05));
    }

    /// <summary>(own) A colour of the same hue pale enough for the light theme's near-black text on it.</summary>
    public static Color PaleForDarkText(Color c)
    {
        var text = Color.FromRgb(0x1C, 0x1C, 0x1E);
        for (double k = 0; k < 1; k += 0.05)
        {
            var d = Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));
            if (WallpaperLayout.Contrast(WallpaperLayout.Luminance(d), WallpaperLayout.Luminance(text)) >= 7) return d;
        }
        return Colors.White;
    }

    /// <summary>(own) A colour and two relatives of it, a little to each side round the circle of colours: they flow into one another and stay one colour.</summary>
    public static Color[] Kin(Color c)
    {
        var (h, s, v) = ToHsv(c);
        return [c, FromHsv(h + 38, s * 0.92, Math.Min(1, v * 1.05)), FromHsv(h - 42, Math.Min(1, s * 1.05), v * 0.92)];
    }

    /// <summary>(own) Seven colours round the circle.</summary>
    public static readonly Color[] Rainbow = [.. Enumerable.Range(0, 7).Select(i => FromHsv(i * 360.0 / 7, 0.72, 1))];

    /// <summary>Hue 0…360, saturation and value 0…1.</summary>
    public static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        double h = d == 0 ? 0 : max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((h * 60 + 360) % 360, max == 0 ? 0 : d / max, max);
    }

    public static Color FromHsv(double h, double s, double v)
    {
        byte Channel(double n) { double k = ((n + h / 60) % 6 + 6) % 6; return (byte)Math.Round(255 * (v - v * s * Math.Clamp(Math.Min(k, 4 - k), 0, 1))); }
        return Color.FromRgb(Channel(5), Channel(3), Channel(1));
    }
}

/// <summary>Which audio session belongs to a media player (pure matching, unit-tested).</summary>
public static class AudioMatch
{
    /// <summary>
    /// How well a process (its exe name, and its package family if it is a Store app) fits the player's media
    /// id (AUMID). 0 = not this one. A Store app's AUMID starts with its package family ("Family!App"); a
    /// desktop app's names the exe; browsers that report a hash instead are matched by their exe names.
    /// </summary>
    public static int Score(string aumid, string processName, string? packageFamily)
    {
        if (string.IsNullOrWhiteSpace(aumid) || string.IsNullOrWhiteSpace(processName)) return 0;
        var id = aumid.ToLowerInvariant();
        var proc = processName.ToLowerInvariant();
        if (proc.EndsWith(".exe")) proc = proc[..^4];
        int bang = id.IndexOf('!');
        if (packageFamily is { Length: > 0 } fam && bang > 0 && id[..bang] == fam.ToLowerInvariant()) return 100;
        var exe = id.Replace(".exe", "");
        if (exe == proc || exe.EndsWith("\\" + proc) || exe.EndsWith("/" + proc)) return 90;
        // a hash (Firefox and its forks name their media sessions after their install path's hash)
        if (exe.Length >= 12 && exe.All(Uri.IsHexDigit)) return proc is "firefox" or "librewolf" or "waterfox" or "zen" or "floorp" ? 40 : 0;
        // the Yandex Music app reports "ru.yandex.desktop.music" from "Яндекс Музыка.exe"
        if (id.Contains("yandex") && id.Contains("music") && (proc.Contains("яндекс") || proc.Replace(" ", "").Contains("yandexmusic"))) return 80;
        // words any player could have would match the wrong app ("desktop" GitHub Desktop, "music" YouTube Music Desktop)
        var tokens = exe.Split(['.', '_', '!', ' ', '-', '\\', '/'], StringSplitOptions.RemoveEmptyEntries)
                        .Where(t => t.Length >= 4 && t is not ("microsoft" or "app" or "desktop" or "music" or "player" or "media") && !t.All(Uri.IsHexDigit));
        return tokens.Any(t => proc.Contains(t) || t.Contains(proc)) ? 60 : 0;
    }
}
