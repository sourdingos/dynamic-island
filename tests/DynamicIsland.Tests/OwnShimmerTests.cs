using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>The folded island's idle shimmer from ready pictures looks as the original's did, drawn as a blurred rectangle under masks.</summary>
public class OwnShimmerTests
{
    private static readonly Color[] Aurora = [Color.FromRgb(0x5B, 0x8C, 0xFF), Color.FromRgb(0xA0, 0x66, 0xFF), Color.FromRgb(0x3D, 0xE1, 0xFF)];

    private static byte[] Drawn(UIElement what, int w, int h, double scale, string? save = null)
    {
        var on = new Canvas { Width = w, Height = h, Background = Brushes.Black, Children = { what } };
        on.Measure(new Size(w, h));
        on.Arrange(new Rect(0, 0, w, h));
        on.UpdateLayout();
        int pw = (int)(w * scale), ph = (int)(h * scale);
        var bmp = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(on);
        if (save != null)
        {
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bmp) } };
            using var f = System.IO.File.Create(save);
            png.Save(f);
        }
        var dots = new byte[pw * ph * 4];
        bmp.CopyPixels(dots, pw * 4, 0);
        return dots;
    }

    private static Geometry Pill(double w, double h) { var g = new RectangleGeometry(new Rect(0, 0, w, h), Math.Min(w, h) / 2, Math.Min(w, h) / 2).GetFlattenedPathGeometry(); g.Freeze(); return g; }

    /// <summary>As Atoll 2.5.0 had it (MainWindow.xaml, SetupAura and ShapeChanged).</summary>
    private static Canvas Before(double w, double h, double slid, double strength)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(0.5, 0.5), SpreadMethod = GradientSpreadMethod.Repeat, RelativeTransform = new TranslateTransform(slid, 0) };
        for (int i = 0; i <= Aurora.Length; i++) brush.GradientStops.Add(new GradientStop(Aurora[i % Aurora.Length], (double)i / Aurora.Length));
        LinearGradientBrush Mask(params (Color Color, double At)[] stops) => new([.. stops.Select(s => new GradientStop(s.Color, s.At))], new Point(0.5, 0), new Point(0.5, 1));
        var g = Pill(w, h);
        var fill = new Rectangle
        {
            Width = w, Height = h + 12, Fill = brush, Opacity = strength, Effect = new BlurEffect { Radius = 14, RenderingBias = RenderingBias.Performance },
            OpacityMask = Mask((Colors.Transparent, 0), (Colors.Transparent, 0.5), (Color.FromArgb(0x70, 0, 0, 0), 0.85), (Color.FromArgb(0xB0, 0, 0, 0), 1)),
        };
        var line = new Path { Data = g, Clip = g, Stroke = brush, StrokeThickness = 2, Opacity = 0.55, OpacityMask = Mask((Colors.Transparent, 0.45), (Colors.Black, 1)) };
        return new Canvas { Children = { new Canvas { Clip = g, Children = { fill } }, line } };
    }

    private static Canvas Now(double w, double h, double slid, double strength)
    {
        var slide = new TranslateTransform(slid, 0);
        var light = Shimmer.Light(Aurora, new Size(w, h), slide);
        light.Opacity = strength;
        var g = Pill(w, h);
        return new Canvas { Children = { new Path { Data = g, Fill = light }, new Path { Data = g, Stroke = Shimmer.Edge(Aurora, slide), StrokeThickness = 1, RenderTransform = new ScaleTransform((w - 1) / w, (h - 1) / h, w / 2, h / 2) } } };
    }

    [Theory]
    [InlineData(200, 36, 0, 0.9, 1)]
    [InlineData(200, 36, 0.31, 0.45, 1)]
    [InlineData(200, 36, 0.12, 0.9, 2)]
    [InlineData(340, 36, 0.45, 0.7, 1.5)]
    [InlineData(46, 200, 0.2, 0.9, 1)]
    public void It_looks_as_before(double w, double h, double slid, double strength, double scale)
    {
        Exception? wrong = null;
        var t = new Thread(() =>
        {
            try
            {
                int pw = (int)(w * scale), ph = (int)(h * scale);
                string? pics = Environment.GetEnvironmentVariable("SHIMMER_PICS");
                byte[] was = Drawn(Before(w, h, slid, strength), (int)w, (int)h, scale, pics == null ? null : $"{pics}\\{w}x{h}x{scale}-was.png"),
                       now = Drawn(Now(w, h, slid, strength), (int)w, (int)h, scale, pics == null ? null : $"{pics}\\{w}x{h}x{scale}-now.png");
                Assert.Contains(was, b => b is > 40 and < 255);   // there is something to compare
                double sum = 0;
                int most = 0;
                for (int i = 0; i < was.Length; i++) { int d = Math.Abs(was[i] - now[i]); sum += d; most = Math.Max(most, d); }
                double mean = sum / was.Length;
                Assert.True(mean < 3 && most < 40, $"differs by {mean:0.0} on the average, {most} at the most");
                Console.WriteLine($"shimmer {w}x{h}: differs by {mean:0.00} on the average, {most} at the most (of 255)");
            }
            catch (Exception e) { wrong = e; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (wrong != null) throw new InvalidOperationException(wrong.Message, wrong);
    }
}
