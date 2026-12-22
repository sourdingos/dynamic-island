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
        _settings.HomeWidgets.Clear();
        BuildHome();
    }
}
#endif
