#if DEBUG   // a look at the plates: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; plates": Home, Settings and the Atelier's page with the plates lighter, darker, denser, clearer, on three islands.</summary>
public partial class MainWindow
{
    private async Task OwnPlatesAsync(string folder, Action<string, bool> check)
    {
        _settings.HomeWidgets.Clear();
        _settings.HomeWidgets["system"] = "M"; _settings.HomeWidgets["todo"] = "M"; _settings.HomeWidgets["weather"] = "S"; _settings.HomeWidgets["battery"] = "S";
        BuildHome();
        TabHome.IsChecked = true;
        Expand();
        await Task.Delay(1500);
        (string Name, int Light, int Clear)[] looks =
        [
            ("usual", 0, 0), ("lighter", 60, 0), ("lightest", 100, 0), ("darker", -60, 0),
            ("dense", 0, -100), ("half dense", 0, -50), ("clearer", 0, 60), ("none", 0, 100), ("light and dense", 60, -70),
        ];
        foreach (var theme in new[] { "midnight", "autumn", "sand", "liquid" })
        {
            ApplyThemePreset(BuiltInThemes.First(t => t.Id == theme));
            var shots = new List<System.Drawing.Bitmap>();
            var usual = (LinearGradientBrush)Application.Current.Resources["TileBg"];
            foreach (var (_, light, clear) in looks)
            {
                SetLookNum("tiles.light", light, 0); SetLookNum("tiles.clear", clear, 0);
                await Task.Delay(500);
                shots.Add(Grab(560));
            }
            Sheet(shots, 3).Save(Path.Combine(folder, $"plates-{theme}.png"));
            check($"{theme}: every plate of Home takes its colour from the two sliders (its alpha now {((LinearGradientBrush)Application.Current.Resources["TileBg"]).GradientStops[0].Color.A})",
                ((LinearGradientBrush)Application.Current.Resources["TileBg"]).GradientStops[0].Color.A > 150);
            SetLookNum("tiles.light", 0, 0); SetLookNum("tiles.clear", 0, 0);
            var back = (LinearGradientBrush)Application.Current.Resources["TileBg"];
            check($"{theme}: back at the middle the look is the theme's own", back.GradientStops.Select(s => s.Color).SequenceEqual(usual.GradientStops.Select(s => s.Color)) && !_settings.Atelier.ContainsKey("tiles.light"));
        }
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "midnight"));

        // the sliders themselves, in Settings
        TabSettings.IsChecked = true;
        await Task.Delay(700);
        ShowSettingsPageOf(LookHost);
        await Task.Delay(700);
        var sliders = Within(LookHost).OfType<Views.Scrubber>().Where(s => s.Label == TileLightLabel || s.Label == TileClearLabel).ToList();
        check($"Settings have both sliders ({sliders.Count}), their middle the usual look", sliders.Count == 2 && sliders.All(s => s.Origin == 0 && s.Value == 0));
        if (sliders.Count == 2)
        {
            sliders[0].BringIntoView();
            sliders[0].Value = 40; sliders[1].Value = -60;
            await Task.Delay(700);
            Snap(folder, "plates-settings");
            check($"moved, they are the Atelier's looks ({Tiles})", Tiles == new TileLook(40, -60) && _tilesPainted == Tiles);
            // an outfit keeps the plates, and putting it on brings them back
            var outfit = OutfitNow("plates");
            SetLookNum("tiles.light", 0, 0); SetLookNum("tiles.clear", 0, 0);
            Wear(outfit);
            check($"an outfit keeps the plates ({Tiles})", Tiles == new TileLook(40, -60) && _tilesPainted == Tiles);
            sliders[0].Value = 0; sliders[1].Value = 0;
        }
        await OwnPlateColoursAsync(folder, check);
        _settings.HomeWidgets.Clear();
        BuildHome();
    }

    /// <summary>The island's colour at once; plates of a colour of their own; what is behind them blurred.</summary>
    private async Task OwnPlateColoursAsync(string folder, Action<string, bool> check)
    {
        TabSettings.IsChecked = true;
        Expand();
        await Task.Delay(1500);
        Color Body() => ((LinearGradientBrush)IslandShape.Fill).GradientStops[2].Color;
        static bool Same(Color a, Color b) => a.R == b.R && a.G == b.G && a.B == b.B;
        ShowSettingsPageOf(IslandColorHost);
        await Task.Delay(600);
        foreach (var hex in new[] { "#4A1C2C", "#0F3D3E", "#123456" })
        {
            SetIslandColor(hex);
            check($"the open island is {hex} at once: {Body()}", Same(Body(), Theme.Parse(hex)!.Value));
        }
        _settings.DarkTheme = false; ApplyTheme();
        SetIslandColor("#16324F");
        var pale = ((SolidColorBrush)FindResource("IslandBg")).Color;
        check($"on the light theme too: {Body()}", Same(Body(), pale) && pale.R > 0xC0);
        _settings.DarkTheme = true; ApplyTheme();
        var chooser = Within(IslandColorHost).OfType<Views.ColorChooser>().First();
        var code = Within(chooser).OfType<TextBox>().FirstOrDefault();
        Within(chooser).OfType<Border>().Last(b => b.Cursor == System.Windows.Input.Cursors.Hand).RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        await Task.Delay(500);
        code = Within(chooser).OfType<TextBox>().First();
        code.Text = "#2A0";
        check("half a code changes nothing", _settings.IslandColor == "#16324F");
        code.Text = "#2A0F4D";
        check($"a code typed to its end is the island's colour ({Body()})", _settings.IslandColor == "#2A0F4D" && Same(Body(), Theme.Parse("#2A0F4D")!.Value));
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + chooser.TranslatePoint(new Point(0, -60), SettingsScroll).Y);
        await Task.Delay(700);
        Snap(folder, "colour-chooser");
        SetLook("tiles.tone", "#0A84FF"); SetLookNum("tiles.tint", 30, TintAtFirst);
        var plates = (FrameworkElement)LookHost.Children[0];
        plates.UpdateLayout();
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + plates.TranslatePoint(new Point(0, -8), SettingsScroll).Y);
        await Task.Delay(700);
        Snap(folder, "plates-tile");

        // ---- plates of a colour of their own
        TabHome.IsChecked = true;
        await Task.Delay(700);
        foreach (var theme in new[] { "midnight", "sand", "liquid" })
        {
            ApplyThemePreset(BuiltInThemes.First(t => t.Id == theme));
            var shots = new List<System.Drawing.Bitmap>();
            foreach (var (tone, tint) in new[] { ("", 50), ("#0A84FF", 30), ("#0A84FF", 60), ("#BF5AF2", 100), ("#FFD60A", 60), ("accent", 60) })
            {
                SetLook("tiles.tone", tone); SetLookNum("tiles.tint", tint, TintAtFirst);
                await Task.Delay(450);
                shots.Add(Grab(560));
            }
            Sheet(shots, 3).Save(Path.Combine(folder, $"tones-{theme}.png"));
        }
        SetLook("tiles.tone", ""); SetLook("tiles.tint", ""); AtelierRefresh();
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "midnight"));

        // ---- blurred behind (with light graphics, which Atoll chooses itself where there is no card, there is none)
        bool? lite = _settings.LiteGraphics;
        _settings.LiteGraphics = false;
        foreach (var scene in new[] { "synth", "space", "rain" })
        {
            _settings.Backdrop = scene; ApplyScene();
            var shots = new List<System.Drawing.Bitmap>();
            foreach (int blur in new[] { 0, 30, 100 })
            {
                SetLookNum("tiles.blur", blur, 0);
                await Task.Delay(1100);
                shots.Add(Grab(560));
                if (blur == 0) check($"{scene}: no blur asked for, nothing is drawn a second time", PlateBlurHost.Visibility != Visibility.Visible && (_plateBlurBrush == null || _plateBlurBrush.Visual == null));
                else check($"{scene}, {blur}: under each of the {_platesAt.Count} plates of Home, and only there", PlateBlurHost.Visibility == Visibility.Visible && _platesAt.Count >= 4 && PlateBlurHost.Clip == _platesClip
                    && _platesAt.All(p => p.At.Width > 20 && p.At.Right <= Island.ActualWidth + 1));
            }
            Sheet(shots, 3).Save(Path.Combine(folder, $"blur-{scene}.png"));
        }
        // a page that scrolls: the blur goes along in the same frame, and never over its edge
        TabSettings.IsChecked = true;
        await Task.Delay(700);
        ShowSettingsPageOf(LookHost);
        await Task.Delay(1200);
        var scroll = Within(SettingsPage).OfType<ScrollViewer>().First(s => s.IsVisible && s.ScrollableHeight > 100);
        var before = _platesAt.ToList();
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 40);
        scroll.UpdateLayout();
        double Moved(int i) => _platesAt[i].At.Top - before[i].At.Top;
        check($"scrolled by 40, the blur moved by {(_platesAt.Count > 0 && before.Count == _platesAt.Count ? Moved(0) : double.NaN):0.#}", before.Count == _platesAt.Count && Math.Abs(Moved(0) + 40) < 1);
        var view = scroll.TransformToAncestor(IslandBody).TransformBounds(new Rect(0, 0, scroll.ViewportWidth, scroll.ViewportHeight));
        view.Inflate(1, 1);
        check($"nothing of it over the page's edges ({_platesClip.Bounds:0} in {view:0})", Within(scroll).OfType<Border>().Any() && _platesAt.Where(p => !p.Seen.IsEmpty).All(p => view.Contains(p.Seen)));
        await Task.Delay(500);
        Snap(folder, "blur-settings");
        _pinnedOpen = false; SetMode(Mode.Compact);
        await Task.Delay(1000);   // it goes out along with the plates
        check("folded, there is nothing of it left", PlateBlurHost.Visibility != Visibility.Visible && _plateBlurBrush!.Visual == null);
        _pinnedOpen = true; Expand();
        SetLook("tiles.blur", ""); AtelierRefresh();
        _settings.Backdrop = ""; ApplyScene();
        _settings.LiteGraphics = lite;
    }
}
#endif
