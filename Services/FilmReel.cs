#if DEBUG   // the film about this build: not in the release build
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>
/// Where the frames of a film go: each is drawn over a still backdrop and handed to ffmpeg (FILM_FFMPEG: where it is), or, without
/// one, kept as it is in a .raw file. FILM_HALF=1: half the size, for a quick look.
/// </summary>
internal sealed class FilmReel : IDisposable
{
    public const int Fps = 30;
    public static readonly double K = Environment.GetEnvironmentVariable("FILM_HALF") == "1" ? 0.5 : 1;
    public static readonly int W = (int)(1920 * K), H = (int)(1080 * K);

    private readonly RenderTargetBitmap _drawn = new(W, H, 96, 96, PixelFormats.Pbgra32);
    private readonly byte[] _over = new byte[W * H * 4], _frame = new byte[W * H * 4], _back = Backdrop();
    private readonly Stream _to;
    private readonly Process? _ffmpeg;

    public int Frames { get; private set; }

    public FilmReel(string file)
    {
        var painter = typeof(RenderTargetBitmap).Assembly.GetType("System.Windows.Media.Imaging.BitmapVisualManager")!;
        _draw = painter.GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(Visual), typeof(Matrix), typeof(Rect)])!
            .CreateDelegate<Action<Visual, Matrix, Rect>>(Activator.CreateInstance(painter, _drawn));
        if (Environment.GetEnvironmentVariable("FILM_FFMPEG") is { Length: > 0 } exe)
        {
            _ffmpeg = Process.Start(new ProcessStartInfo(exe,
                $"-y -loglevel error -f rawvideo -pix_fmt bgr0 -s {W}x{H} -r {Fps} -i - -vf scale=out_color_matrix=bt709:out_range=tv,format=yuv420p " +
                $"-c:v libx264 -crf 12 -preset fast -g {Fps} -colorspace bt709 -color_primaries bt709 -color_trc bt709 \"{file}.mp4\"")
                { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
            _to = _ffmpeg.StandardInput.BaseStream;
        }
        else _to = File.Create(file + ".raw");
    }

    // a visual drawn by itself, moved and enlarged. (Through a VisualBrush what is animated in it, a transform for one, stood still.)
    private readonly Action<Visual, Matrix, Rect> _draw;

    /// <summary>One more thing on this frame, over the ones before.</summary>
    public void Draw(Visual what, Matrix where) => _draw(what, where, Rect.Empty);

    /// <summary>The frame is ready: over the backdrop, and away.</summary>
    public void Done()
    {
        _drawn.CopyPixels(_over, W * 4, 0);
        _drawn.Clear();
        Parallel.For(0, H, y =>
        {
            for (int i = y * W * 4, end = i + W * 4; i < end; i += 4)
            {
                int left = 255 - _over[i + 3];
                for (int c = i; c < i + 3; c++) _frame[c] = left == 0 ? _over[c] : (byte)Math.Min(255, _over[c] + (_back[c] * left + 127) / 255);
            }
        });
        _to.Write(_frame);
        Frames++;
    }

    /// <summary>The frame before this one, as a picture.</summary>
    public BitmapSource Last()
    {
        var b = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, _frame, W * 4);
        b.Freeze();
        return b;
    }

    public void Dispose()
    {
        _to.Dispose();
        _ffmpeg?.WaitForExit();
    }

    /// <summary>A dusk of blue, violet and rose: soft lights over a slope into the dark where the words stand. A little noise keeps the slopes from showing steps.</summary>
    private static byte[] Backdrop()
    {
        (double X, double Y, double R, double Strength, int Color)[] lights =
        [
            (180, 60, 760, 0.62, 0x4FB4F0), (1790, 120, 820, 0.66, 0xF287B4), (980, 420, 760, 0.42, 0x8C6CF0),
            (330, 1010, 640, 0.40, 0x2B4FA8), (1640, 1040, 700, 0.42, 0x7A3E9C),
        ];
        (double At, int Color)[] slope = [(0, 0x6C84E6), (0.45, 0x5A4FC0), (1, 0x231A50)];
        var pixels = new byte[W * H * 4];
        Parallel.For(0, H, y =>
        {
            var noise = new Random(y * 7919);
            double py = (y + 0.5) / K, at = py / 1080;
            var (from, to) = at < slope[1].At ? (slope[0], slope[1]) : (slope[1], slope[2]);
            double part = (at - from.At) / (to.At - from.At);
            part = part * part * (3 - 2 * part);
            Span<double> c = stackalloc double[3];
            for (int x = 0; x < W; x++)
            {
                double px = (x + 0.5) / K;
                for (int i = 0; i < 3; i++) c[i] = Part(from.Color, i) + (Part(to.Color, i) - Part(from.Color, i)) * part;
                foreach (var l in lights)
                {
                    double d = ((px - l.X) * (px - l.X) + (py - l.Y) * (py - l.Y)) / (l.R * l.R), s = l.Strength * Math.Exp(-2.2 * d);
                    for (int i = 0; i < 3; i++) c[i] += (Part(l.Color, i) - c[i]) * s;
                }
                double grain = noise.NextDouble() + noise.NextDouble() - 1;
                for (int i = 0; i < 3; i++) pixels[(y * W + x) * 4 + i] = (byte)Math.Clamp(Math.Round(c[i] + grain), 0, 255);
            }
        });
        return pixels;
        static int Part(int rgb, int i) => rgb >> (i * 8) & 255;
    }
}
#endif
