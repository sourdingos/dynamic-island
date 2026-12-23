#if DEBUG   // a look at the looks in the mood of games: not in the release build
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; gamescenes": the five backgrounds, open and folded, in two moments each, and what a picture of them costs. "gamedecors": what hangs round the pill to go with them.</summary>
public partial class MainWindow
{
    private async Task OwnGameScenesAsync(string folder, Action<string, bool> check)
    {
        foreach (var kind in SeasonView.GameScenes)
        {
            var sheet = new StackPanel();
            foreach (var (w, h, at) in new[] { (620.0, 380.0, 6.0), (620.0, 380.0, 19.0), (250.0, 36.0, 6.0), (250.0, 36.0, 9.0) })
            {
                var v = new SeasonView { Kind = kind, Compact = h < 60, Width = w, Height = h };
                v.Measure(new Size(w, h)); v.Arrange(new Rect(0, 0, w, h));
                for (double t = 0; t < at; t += 0.1) v.Step(0.1);
                var clock = Stopwatch.StartNew();
                var isle = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(h < 60 ? 18 : 30), Background = Brushes.Black, Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Left, Child = v };
                v.Clip = new RectangleGeometry(new Rect(0, 0, w, h), h < 60 ? 18 : 30, h < 60 ? 18 : 30);
                sheet.Children.Add(isle);
            }
            ShowOnSheet(sheet, new SolidColorBrush(Color.FromRgb(0x46, 0x5A, 0x78)), Path.Combine(folder, $"game-{kind}.png"));
        }
        // what a picture of each costs once it stands
        foreach (var kind in SeasonView.GameScenes)
            foreach (var (w, h) in new[] { (620.0, 380.0), (250.0, 36.0) })
            {
                var v = new SeasonView { Kind = kind, Compact = h < 60, Width = w, Height = h };
                var host = new Border { Child = v };
                void Draw() { v.Step(0.05); host.Measure(new Size(w, h)); host.Arrange(new Rect(0, 0, w, h)); host.UpdateLayout(); }
                Draw(); await Task.Delay(180); Draw();
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < 60; i++) Draw();
                double ms = clock.Elapsed.TotalMilliseconds / 60;
                check($"{kind} {(h < 60 ? "folded" : "open")}: {ms:0.00} ms a picture on the island's thread", ms < 6);
            }
        // ---- what hangs round the pill to go with them
        FrameworkElement Hung(string kind, bool docked, double at, bool noRoom = false)
        {
            var view = new GarlandView { Margin = new Thickness(-30, -14, -30, -72), Kind = kind, Docked = docked, Corner = docked ? 15 : 18, NoStrands = noRoom, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            view.Round(new Size(240, 36));
            view.Step(at);
            return new Grid
            {
                Width = 240, Height = 36, Margin = new Thickness(36, docked ? 0 : 20, 36, noRoom ? 20 : 70),
                Children = { new Border { Background = Brushes.Black, CornerRadius = docked ? new CornerRadius(0, 0, 15, 15) : new CornerRadius(18) }, view },
            };
        }
        var hung = new WrapPanel { Width = 960 };
        foreach (var kind in GarlandView.GameDecors)
        {
            hung.Children.Add(Hung(kind, false, 2.2)); hung.Children.Add(Hung(kind, false, 7.4)); hung.Children.Add(Hung(kind, true, 3.3));
        }
        foreach (var kind in GarlandView.GameDecors) hung.Children.Add(Hung(kind, false, 2.2, noRoom: true));
        ShowOnSheet(hung, new LinearGradientBrush(Color.FromRgb(0x39, 0x4A, 0x6B), Color.FromRgb(0x55, 0x3F, 0x66), 30), Path.Combine(folder, "game-decors.png"));
        await Task.CompletedTask;
    }
}
#endif
