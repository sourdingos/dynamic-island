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

/// <summary>"--run own &lt;folder&gt; gamescenes": the five backgrounds, open and folded, in two moments each, and what a picture of them costs. "gamelooks": the tile of looks in the settings, each of them on the island, and the way back.</summary>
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

    private async Task OwnGameLooksAsync(string folder, Action<string, bool> check)
    {
        bool? lite = _settings.LiteGraphics;
        _settings.LiteGraphics = false;
        _settings.NewYearMode = "off"; _settings.Decor = "hearts"; _settings.Backdrop = "waves"; _settings.LookBefore = null; _settings.Character = "fox"; Character.Kind = "fox";
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "ocean"));
        SetLook("tiles.tone", ""); SetLook("tiles.tint", "");
        ApplyNewYear(); ApplyScene(); ApplyGarland();
        string Now() => string.Join("|", _settings.ThemeId, _settings.IslandColor, _settings.AccentColor, _settings.Aura, _settings.Scene, _settings.DarkTheme, _settings.Decor, _settings.Backdrop, _settings.Character, Look("tiles.tone"), Look("tiles.tint"));
        string first = Now();
        _pinnedOpen = true; TabSettings.IsChecked = true; Expand();
        ShowSettingsPageOf(GameLooksHost);
        await Task.Delay(900);
        for (int i = 0; i < 100 && FindAll<Image>(GameLooksHost).Any(p => p.Source == null); i++) await Task.Delay(50);
        var cards = FindAll<Image>(GameLooksHost).Count(p => p.Source != null);
        check($"each look has its picture ({cards} of {GameLooks.Length})", cards == GameLooks.Length);
        var back = FindAll<Button>(GameLooksHost).Single();
        check("before any of them there is nothing to take back", !back.IsVisible);
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + GameLooksHost.TranslatePoint(new Point(), SettingsScroll).Y - 4);
        await Task.Delay(500);
        Snap(folder, "gamelooks-tile");
        void Choose(string name) => FindAll<Border>(GameLooksHost).First(b => b.ToolTip as string == name)
            .RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        foreach (var look in GameLooks)
        {
            TabSettings.IsChecked = true;
            await Task.Delay(300);
            Choose(look.Name);
            check($"{look.Id}: its colour, its background, its decoration, its character, all at once", _settings.IslandColor == look.Island && _settings.AccentColor == look.Accent && Season.Kind == look.Scene && Garland.Kind == look.Decor
                && (look.Character.Length == 0 || Character.Kind == look.Character) && GameLookOn?.Id == look.Id && back.IsVisible);
            TabHome.IsChecked = true;
            await Task.Delay(1300);
            Snap(folder, $"gamelook-{look.Id}-home");
            _pinnedOpen = false; SetMode(Mode.Compact);
            await Task.Delay(1100);
            Snap(folder, $"gamelook-{look.Id}-pill");
            _pinnedOpen = true; Expand();
            await Task.Delay(500);
        }
        TabSettings.IsChecked = true;
        await Task.Delay(400);
        SetIslandColor("#334455");
        check("its colour changed by hand: it is still the look that is on", GameLookOn?.Id == "wood");
        back.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        check($"all of it taken back after five looks, one after another ({Now()})", Now() == first && _settings.LookBefore == null && !back.IsVisible && Garland.Kind == "hearts" && Season.Kind == "waves" && Character.Kind == "fox");
        _settings.LiteGraphics = lite;
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "midnight"));
        _settings.Decor = _settings.Backdrop = ""; _settings.Character = "eyes"; Character.Kind = "eyes";
        ApplyScene(); ApplyGarland(); AtelierRefresh(all: true);
    }
}
#endif
