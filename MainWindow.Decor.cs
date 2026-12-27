using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: Settings → Appearance: what hangs round the folded pill on any day of the year, and what moves inside the island whatever
/// its theme. A gallery each (<see cref="PictureGallery"/>).
/// </summary>
public partial class MainWindow
{
    private static (string Id, string Name)[] DecorChoices =>
    [
        ("none", L.T("Нет")), ("auto", L.T("По календарю")),
        ("neon", L.T("Неон")), ("comet", L.T("Бегущий огонь")), ("halo", L.T("Переливы")), ("music", L.T("Под музыку")), ("fireflies", L.T("Светлячки")), ("bubbles", L.T("Пузырьки")),
        ("sakura", L.T("Сакура")), ("ivy", L.T("Плющ")), ("leaves", L.T("Осенние листья")), ("rain", L.T("Дождик")), ("night", L.T("Звёздная ночь")),
        ("hearts", L.T("Сердечки")), ("flags", L.T("Флажки")), ("lanterns", L.T("Фонарики")), ("halloween", L.T("Хэллоуин")),
        ("runes", L.T("Золото и кристаллы")), ("chains", L.T("Цепи")), ("dice", L.T("Игральные кости")), ("rats", L.T("Крысята")), ("mushrooms", L.T("Грибы и феи")),
        ("lights", L.T("Огоньки")), ("tinsel", L.T("Мишура")), ("bulbs", L.T("Цветные лампы")), ("stars", L.T("Звёзды")),
    ];

    private static (string Id, string Name)[] BackdropChoices =>
    [
        ("none", L.T("Нет")), ("", L.T("Как в теме")),
        ("flow", L.T("Перелив")), ("waves", L.T("Волны под музыку")), ("aurora", L.T("Северное сияние")), ("space", L.T("Космос")), ("rain", L.T("Дождь за окном")), ("deep", L.T("Глубина океана")),
        ("embers", L.T("Искры костра")), ("synth", L.T("Неоновый закат")), ("lava", L.T("Лава-лампа")), ("forest", L.T("Ночной лес")), ("clouds", L.T("Облака")), ("signs", L.T("Поток символов")),
        ("arena", L.T("Волшебная арена")), ("dungeon", L.T("Подземелье")), ("tabletop", L.T("Карта и кости")), ("cellar", L.T("Крысиный подвал")), ("fairywood", L.T("Фэнтези-лес")),
        ("spring", L.T("Весна")), ("summer", L.T("Лето")), ("autumn", L.T("Осень")), ("winter", L.T("Зима")),
    ];

    private void Decor_Click(object sender, RoutedEventArgs e) => OpenSettingsAt(DecorHost);

    // ---------------------------------------------------------------- colours

    /// <summary>The island's accent; while it glides to a cover's colour, the one it is going to.</summary>
    private Color AccentNow => _accentGoal ?? (FindResource("Accent") as SolidColorBrush)?.Color ?? _accentOfTheme;

    /// <summary>The colours of a decoration made of light (none: its own).</summary>
    private Color[] GarlandTint(string kind) => !GarlandView.Tinted(kind) ? [] : _settings.DecorColor switch
    {
        "accent" => ColorTools.Kin(AccentNow),
        "cover" => _albumColor is { } cover ? ColorTools.Kin(cover) : [],
        "rainbow" => ColorTools.Rainbow,
        { Length: > 0 } hex when Theme.Parse(hex) is { } own => ColorTools.Kin(own),
        _ => [],
    };

    /// <summary>Another cover or accent: what takes its colour from there takes the new one.</summary>
    private void TintDecor()
    {
        TintScene();
        if (_settings.DecorColor is not ("cover" or "accent") || Garland.Kind.Length == 0) return;
        var was = Garland.Tint;
        Garland.Tint = GarlandTint(Garland.Kind);
        if (_garlandShown && !ReferenceEquals(was, Garland.Tint)) { Garland.UpdateLayout(); GarlandTick(); }
    }

    // ---------------------------------------------------------------- the two tiles

    private Border DecorTile()
    {
        var hint = SettingsHint("");
        var colours = new StackPanel();
        PictureGallery gallery = null!;
        void Colour(string id) { _settings.DecorColor = id; ApplyGarland(); gallery.Refresh(); }
        var pace = SettingsChoice(L.T("Движение"), "DecorPace", [("none", L.T("Нет")), ("calm", L.T("Спокойное")), ("", L.T("Обычное")), ("lively", L.T("Живое"))], () => _settings.DecorPace, v => { _settings.DecorPace = v; ApplyGarland(); });
        var named = SettingsChoice(L.T("Цвет"), "DecorColor", [("", L.T("Свой")), ("accent", L.T("Акцент")), ("cover", L.T("Обложка")), ("rainbow", L.T("Радуга"))], () => _settings.DecorColor, Colour);
        colours.Children.Add(named);
        var dots = new WrapPanel { Margin = new Thickness(92, 0, 0, 8) };
        foreach (var hex in AccentChoices)
        {
            var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 8, 4), Cursor = System.Windows.Input.Cursors.Hand, Background = new SolidColorBrush(Theme.Parse(hex) ?? Colors.White), ToolTip = hex };
            dot.MouseLeftButtonUp += (_, _) => { Colour(hex); _settings.Save(); ChooseNone(named); };
            dots.Children.Add(dot);
        }
        colours.Children.Add(dots);
        void Refresh()
        {
            string now = GarlandKind;
            colours.Visibility = GarlandView.Tinted(now) ? Visibility.Visible : Visibility.Collapsed;
            pace.Visibility = GarlandView.Decors.Contains(now) ? Visibility.Visible : Visibility.Collapsed;
            hint.Text = Vertical ? L.T("Сбоку от экрана украшений нет: они висят только вокруг острова у верхнего или нижнего края.")
                : Lite ? L.T("Включена облегчённая графика: украшение видно, но стоит на месте.")
                : _settings.Decor == "auto" ? L.F("Сегодня: {0}. Зимой — звёздная ночь, весной — сакура, летом — плющ, осенью — листья; на Хэллоуин, Новый год и 14 февраля — своё.", DecorChoices.First(c => c.Id == now).Name)
                : _settings.Decor.Length == 0 && now.Length > 0 ? L.T("Сейчас висит новогодняя гирлянда. Выбор здесь заменит её.")
                : now == "music" ? L.T("Столбики двигаются, пока играет музыка.")
                : L.T("Видно вокруг свёрнутого острова. Наведите на картинку, чтобы посмотреть её в движении.");
        }
        gallery = new PictureGallery(DecorChoices, () => _settings.Decor.Length > 0 ? _settings.Decor : GarlandKind is { Length: > 0 } hung ? hung : "none", id =>
        {
            _settings.Decor = id;
            _settings.Save();
            ApplyGarland();
            Refresh();
        }, DecorPicture, () => _settings.DecorColor + (_settings.DecorColor is "accent" or "cover" ? string.Concat(GarlandTint("neon")) : "") + DateTime.Today.DayOfYear, () => Lite, () => Morphing);
        var tile = SettingsTile(L.T("УКРАШЕНИЯ ВОКРУГ ОСТРОВА"), hint, gallery, colours, pace);
        tile.IsVisibleChanged += (_, _) => { if (tile.IsVisible) Refresh(); };
        Refresh();
        return tile;
    }

    private Border BackdropTile()
    {
        var hint = SettingsHint("");
        var more = new StackPanel();
        var colours = SettingsChoice(L.T("Цвет"), "BackdropColor", [("", L.T("Обложка")), ("accent", L.T("Акцент")), ("own", L.T("Свой"))], () => _settings.BackdropColor, v => { _settings.BackdropColor = v; TintScene(); });
        more.Children.Add(colours);
        more.Children.Add(SettingsSlider(L.T("Заметность"), 20, 100, 5, () => _settings.BackdropSeen, v => { _settings.BackdropSeen = v; LookOfScene(); }, v => v + "%"));
        more.Children.Add(SettingsSlider(L.T("Скорость"), 20, 250, 5, () => _settings.BackdropPace, v => { _settings.BackdropPace = v; LookOfScene(); }, v => v + "%"));
        void Refresh()
        {
            bool own = _settings.Backdrop is not ("" or "none");
            more.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
            colours.Visibility = SeasonView.Tinted(_settings.Backdrop) ? Visibility.Visible : Visibility.Collapsed;
            hint.Text = own && Lite ? L.T("Включена облегчённая графика: фон виден, но стоит на месте.")
                : L.T("Живёт внутри острова с любой темой: и в открытом, и в капсуле. Наведите на картинку, чтобы посмотреть её в движении.");
        }
        var gallery = new PictureGallery(BackdropChoices, () => _settings.Backdrop, id => { _settings.Backdrop = id; _settings.Save(); ApplyScene(); Refresh(); },
            BackdropPicture, () => $"{_settings.DarkTheme} {_settings.IslandColor} {_settings.Scene}", () => Lite, () => Morphing);
        _looksChanged.Tick += (_, _) => { _looksChanged.Stop(); if (gallery.IsVisible) gallery.Refresh(); };
        var tile = SettingsTile(L.T("ЖИВОЙ ФОН"), hint, gallery, more);
        tile.IsVisibleChanged += (_, _) => { if (tile.IsVisible) Refresh(); };
        Refresh();
        return tile;
    }

    // ---------------------------------------------------------------- the pictures

    /// <summary>The pill on a piece of wallpaper with this round it.</summary>
    private PictureGallery.Alive DecorPicture(string id)
    {
        if (id == "auto") id = DecorDays.For(DateTime.Today) is var day && day != DecorDays.NewYearGarland ? day : "lights";
        const double w = 118, h = 30;
        var view = new GarlandView { Margin = new Thickness(-30, -14, -30, -72), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Kind = id == "none" ? "" : id, Tint = GarlandTint(id) };
        view.Round(new Size(w, h));
        double t = 0;
        void Step(double dt)
        {
            t += dt;
            if (view.Bars.Count > 0) view.Sound = [.. Enumerable.Range(0, 16).Select(i => (float)(Math.Abs(Math.Sin(t * (3.1 + i * 0.37) + i * 1.9)) * (1 - i / 26.0)))];
            view.Step(dt == 0 ? 2.4 : dt);
        }
        var pill = new Grid { Width = w, Height = h, Margin = new Thickness(0, 22, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Children = { new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(h / 2) }, view } };
        var wall = new Grid { Width = 154, Height = 99, Background = new LinearGradientBrush(Color.FromRgb(0x33, 0x44, 0x6B), Color.FromRgb(0x5A, 0x40, 0x6C), 35), Children = { pill } };
        return new(new Viewbox { Width = PictureGallery.PictureWidth, Height = PictureGallery.PictureHeight, Stretch = Stretch.Fill, Child = wall, IsHitTestVisible = false }, Step);
    }

    /// <summary>A piece of the island with this moving in it.</summary>
    private PictureGallery.Alive BackdropPicture(string id)
    {
        var kind = id switch { "none" => "", "" => _settings.Scene ?? "", _ => id };
        if (!SeasonView.Known(kind)) kind = "";
        var view = new SeasonView { Kind = kind, Width = 192, Height = 124, Light = !_settings.DarkTheme, Level = 0.6 };
        for (int i = 0; i < 40; i++) view.Step(0.05);   // a moment into it, not its empty first picture
        var isle = Theme.Parse(_settings.IslandColor) ?? Colors.Black;
        var under = new Grid { Width = 192, Height = 124, Background = new SolidColorBrush(_settings.DarkTheme ? isle : Blend(isle, Colors.White, isle == Colors.Black ? 0.95 : 0.8)), Children = { view } };
        return new(new Viewbox { Width = PictureGallery.PictureWidth, Height = PictureGallery.PictureHeight, Stretch = Stretch.Fill, Child = under, IsHitTestVisible = false }, dt => { view.Level = 0.5 + 0.4 * Math.Sin(Environment.TickCount64 / 300.0); view.Step(dt); });
    }
}
