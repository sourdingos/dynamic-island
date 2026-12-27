using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: looks put on as a whole, in the mood of games: the island's colour and accent, what moves inside, what hangs outside, the
/// plates' tone and the character, one click for all of it and one to have it back as it was. Any part can be changed after.
/// </summary>
public partial class MainWindow
{
    /// <param name="Tone">the plates' colour</param>
    /// <param name="Character">"" leaves the one there is</param>
    private sealed record GameLook(string Id, string Name, string Scene, string Decor, string Island, string Accent, string Tone, string Character);

    private static GameLook[] GameLooks =>
    [
        new("arena", L.T("Волшебная арена"), "arena", "runes", "#081426", "#E8BE62", "#3C8CDC", ""),
        new("dungeon", L.T("Тёмное подземелье"), "dungeon", "chains", "#120C0A", "#FF8A3D", "#A8562C", "ghost"),
        new("tabletop", L.T("Настольная партия"), "tabletop", "dice", "#1C120B", "#F0586E", "#B98A4E", "d20"),
        new("rats", L.T("Крысиная семья"), "cellar", "rats", "#17120E", "#FFC94D", "#B08A4A", "rat"),
        new("wood", L.T("Фэнтези-лес"), "fairywood", "mushrooms", "#07160F", "#6AF0B8", "#46B482", "mushroom"),
    ];

    private const int GameLookTint = 34;
    private static readonly string[] LookKeys = ["tiles.tone", "tiles.tint"];

    /// <summary>The look that is on the island now, whatever was changed in its colours since.</summary>
    private GameLook? GameLookOn => GameLooks.FirstOrDefault(l => l.Scene == _settings.Backdrop && l.Decor == _settings.Decor);

    private void PutOnLook(GameLook look)
    {
        // what is to come back is the island before the first of them, not the look before this one
        if (GameLookOn == null || _settings.LookBefore == null)
        {
            _settings.LookBefore = OutfitNow("");
            _settings.LookBefore.Parts = null;   // a look doesn't touch these: they stay as they are then
        }
        _settings.OutfitOn = "";
        _settings.OutfitBefore = null;   // chosen by hand: the end of an outfit's rule won't undo it
        SetLook("tiles.tone", look.Tone);
        SetLook("tiles.tint", GameLookTint.ToString());
        _settings.Decor = look.Decor;
        _settings.Backdrop = look.Scene;
        if (look.Character.Length > 0 && _settings.Character != "none") UseCharacterHere(look.Character);
        ApplyThemePreset(new ThemePreset("look:" + look.Id, look.Name, true, look.Island, look.Accent, "none"));
        AfterLook();
        Log.Write($"look: {look.Id} put on");
    }

    /// <summary>The colours, the background, the decoration and the character as they were before the look; all else stays as it is now.</summary>
    private void TakeLookOff()
    {
        if (_settings.LookBefore is not { } was) return;
        _settings.LookBefore = null;
        foreach (var key in LookKeys) SetLook(key, was.Atelier.GetValueOrDefault(key, ""));
        if (_settings.Character != was.Character) UseCharacterHere(was.Character);
        ApplyThemePreset(new ThemePreset(was.ThemeId, "", was.Dark, was.Island, was.Accent, was.Aura, was.Scene));
        (_settings.Decor, _settings.Backdrop) = (was.Decor ?? "", was.Backdrop ?? "");   // a theme may have taken them away
        AfterLook();
        Log.Write("look: taken off, the island as it was");
    }

    private void AfterLook()
    {
        ApplyScene();
        ApplyGarland();
        AtelierRefresh(all: true);
        _settings.Save();
    }

    private Border GameLooksTile()
    {
        var back = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Вернуть как было"), Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
        PictureGallery gallery = null!;
        void Refresh() => back.Visibility = _settings.LookBefore != null ? Visibility.Visible : Visibility.Collapsed;
        gallery = new PictureGallery([.. GameLooks.Select(l => (l.Id, l.Name))], () => GameLookOn?.Id ?? "", id => { PutOnLook(GameLooks.First(l => l.Id == id)); Refresh(); },
            GameLookPicture, () => "", () => Lite, () => Morphing, LookPicture);
        back.Click += (_, _) => { TakeLookOff(); gallery.Refresh(); Refresh(); };
        var tile = SettingsTile(L.T("ОФОРМЛЕНИЯ ЦЕЛИКОМ"),
            SettingsHint(L.T("Одним кликом меняют всё сразу: цвета, живой фон, украшение вокруг острова, плашки и персонажа. Каждую часть потом можно заменить отдельно, а прежний вид вернёт кнопка.")),
            gallery, back);
        tile.IsVisibleChanged += (_, _) => { if (tile.IsVisible) Refresh(); };
        Refresh();
        return tile;
    }

    private static readonly Size LookPicture = new(146, 92);

    /// <summary>The open island's background with the folded pill over it: its decoration, its character, the time.</summary>
    private static PictureGallery.Alive GameLookPicture(string id)
    {
        var look = GameLooks.First(l => l.Id == id);
        const double w = 262, h = 165, pw = 164, ph = 36;
        var scene = new SeasonView { Kind = look.Scene, Width = w, Height = h, Level = 0.6 };
        for (int i = 0; i < 60; i++) scene.Step(0.1);
        var garland = new GarlandView { Margin = new Thickness(-30, -14, -30, -72), Kind = look.Decor, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        garland.Round(new Size(pw, ph));
        var isle = Theme.Parse(look.Island) ?? Colors.Black;
        var face = new CharacterView { Kind = look.Character.Length > 0 ? look.Character : "eyes", Tint = Theme.Parse(look.Accent), Width = 30, Height = 26, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(12, 0, 0, 0) };
        var pill = new Grid
        {
            Width = pw, Height = ph, Margin = new Thickness(0, 34, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Children =
            {
                new Border { Background = new SolidColorBrush(isle), CornerRadius = new CornerRadius(ph / 2) },
                face,
                new TextBlock { Text = DateTime.Now.ToString("HH:mm"), Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                garland,
            },
        };
        var whole = new Grid { Width = w, Height = h, Background = new SolidColorBrush(isle), ClipToBounds = true, Children = { scene, pill } };
        return new(new Viewbox { Width = LookPicture.Width, Height = LookPicture.Height, Stretch = Stretch.Fill, Child = whole, IsHitTestVisible = false }, dt =>
        {
            scene.Step(dt);
            garland.Step(dt == 0 ? 2.2 : dt);
            face.Tick(dt);
        });
    }
}
