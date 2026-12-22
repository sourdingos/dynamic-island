#if DEBUG   // a look at the moving backgrounds: not in the release build
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; scenes": every moving background, open and folded, on a dark and a light island, and what a picture of it costs.</summary>
public partial class MainWindow
{
    private async Task OwnScenesAsync(string folder, Action<string, bool> check)
    {
        foreach (bool light in new[] { false, true })
        {
            var sheet = new WrapPanel { Width = 1300 };
            foreach (var kind in SeasonView.Scenes.Concat(SeasonView.Seasons))
            {
                SeasonView Of(double w, double h, bool compact)
                {
                    var v = new SeasonView { Kind = kind, Width = w, Height = h, Compact = compact, Light = light, Level = 0.7, Clip = new RectangleGeometry(new Rect(0, 0, w, h), compact ? h / 2 : 26, compact ? h / 2 : 26) };
                    v.Measure(new Size(w, h)); v.Arrange(new Rect(0, 0, w, h));
                    for (int i = 0; i < 260; i++) v.Step(0.04);
                    return v;
                }
                var under = new SolidColorBrush(light ? Color.FromRgb(0xF6, 0xF6, 0xF9) : Colors.Black);
                var ink = light ? Brushes.Black : Brushes.White;
                FrameworkElement Framed(SeasonView v, string words, double size) => new Grid
                {
                    Margin = new Thickness(6), Children =
                    {
                        new Border { Background = under, CornerRadius = new CornerRadius(v.Compact ? v.Height / 2 : 26) }, v,
                        new TextBlock { Text = words, Foreground = ink, FontSize = size, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    },
                };
                sheet.Children.Add(new StackPanel { Children = { Framed(Of(306, 200, false), kind, 15), Framed(Of(220, 36, true), "12:34", 13) } });
            }
            ShowOnSheet(sheet, new SolidColorBrush(Color.FromRgb(0x4A, 0x55, 0x70)), Path.Combine(folder, light ? "scenes-light.png" : "scenes.png"));
        }

        // what one picture costs the island's thread, at the open island's size and at the capsule's
        var slow = new List<string>();
        foreach (var kind in SeasonView.Scenes.Concat(SeasonView.Seasons))
        {
            double[] ms = new double[2];
            for (int c = 0; c < 2; c++)
            {
                var size = c == 0 ? new Size(620, 520) : new Size(220, 36);
                var v = new SeasonView { Kind = kind, Width = size.Width, Height = size.Height, Compact = c == 1 };
                v.Measure(size); v.Arrange(new Rect(size));
                for (int i = 0; i < 40; i++) { v.Step(0.033); v.Arrange(new Rect(size)); }
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < 120; i++) { v.Step(0.033); v.Arrange(new Rect(size)); }
                ms[c] = clock.Elapsed.TotalMilliseconds / 120;
            }
            Log.Write($"own: {kind}: {ms[0]:0.00} ms a picture open, {ms[1]:0.00} folded");
            if (ms[0] > 2.5 || ms[1] > 1.2) slow.Add(kind);
        }
        check($"no background takes long to draw ({string.Join(", ", slow)})", slow.Count == 0);
        await Task.Delay(50);
    }
}
#endif
