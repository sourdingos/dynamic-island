using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: Settings → Appearance: what hangs round the folded pill on any day of the year, and what moves inside the island whatever
/// its theme. A gallery each: its cards are pictures drawn once, and only the one under the pointer is alive.
/// </summary>
public partial class MainWindow
{
    private static (string Id, string Name)[] DecorChoices =>
    [
        ("none", L.T("Нет")), ("auto", L.T("По календарю")),
        ("neon", L.T("Неон")), ("comet", L.T("Бегущий огонь")), ("halo", L.T("Переливы")), ("music", L.T("Под музыку")), ("fireflies", L.T("Светлячки")), ("bubbles", L.T("Пузырьки")),
        ("sakura", L.T("Сакура")), ("ivy", L.T("Плющ")), ("leaves", L.T("Осенние листья")), ("rain", L.T("Дождик")), ("night", L.T("Звёздная ночь")),
        ("hearts", L.T("Сердечки")), ("flags", L.T("Флажки")), ("lanterns", L.T("Фонарики")), ("halloween", L.T("Хэллоуин")),
        ("lights", L.T("Огоньки")), ("tinsel", L.T("Мишура")), ("bulbs", L.T("Цветные лампы")), ("stars", L.T("Звёзды")),
    ];

    private static (string Id, string Name)[] BackdropChoices =>
    [
        ("none", L.T("Нет")), ("", L.T("Как в теме")),
        ("flow", L.T("Перелив")), ("waves", L.T("Волны под музыку")), ("aurora", L.T("Северное сияние")), ("space", L.T("Космос")), ("rain", L.T("Дождь за окном")), ("deep", L.T("Глубина океана")),
        ("embers", L.T("Искры костра")), ("synth", L.T("Неоновый закат")), ("lava", L.T("Лава-лампа")), ("forest", L.T("Ночной лес")), ("clouds", L.T("Облака")), ("signs", L.T("Поток символов")),
        ("spring", L.T("Весна")), ("summer", L.T("Лето")), ("autumn", L.T("Осень")), ("winter", L.T("Зима")),
    ];

    private void Decor_Click(object sender, RoutedEventArgs e) => OpenSettingsAt(DecorHost);

    // ---------------------------------------------------------------- colours

    /// <summary>The island's accent; while it glides to a cover's colour, the one it is going to.</summary>
    private Color AccentNow => _accentGoal ?? (FindResource("Accent") as SolidColorBrush)?.Color ?? _accentOfTheme;

    /// <summary>A colour and two relatives of it, a little to each side round the circle of colours: they flow into one another and stay one colour.</summary>
    private static Color[] Kin(Color c)
    {
        var (h, s, v) = Hsv(c);
        return [c, FromHsv(h + 38, s * 0.92, Math.Min(1, v * 1.05)), FromHsv(h - 42, Math.Min(1, s * 1.05), v * 0.92)];
    }

    private static readonly Color[] Rainbow = [.. Enumerable.Range(0, 7).Select(i => FromHsv(i * 360.0 / 7, 0.72, 1))];

    private static (double H, double S, double V) Hsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
        double h = d == 0 ? 0 : max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, max == 0 ? 0 : d / max, max);
    }

    private static Color FromHsv(double h, double s, double v)
    {
        byte Channel(double n) { double k = ((n + h / 60) % 6 + 6) % 6; return (byte)Math.Round(255 * (v - v * s * Math.Clamp(Math.Min(k, 4 - k), 0, 1))); }
        return Color.FromRgb(Channel(5), Channel(3), Channel(1));
    }

    /// <summary>The colours of a decoration made of light (none: its own).</summary>
    private Color[] GarlandTint(string kind) => !GarlandView.Tinted(kind) ? [] : _settings.DecorColor switch
    {
        "accent" => Kin(AccentNow),
        "cover" => _albumColor is { } cover ? Kin(cover) : [],
        "rainbow" => Rainbow,
        { Length: > 0 } hex when Theme.Parse(hex) is { } own => Kin(own),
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
        var pace = SettingsChoice(L.T("Движение"), "DecorPace", [("none", L.T("Нет")), ("calm", L.T("Спокойное")), ("", L.T("Обычное")), ("lively", L.T("Живое"))], () => _settings.DecorPace, v => { _settings.DecorPace = v; ApplyGarland(); });
        colours.Children.Add(SettingsChoice(L.T("Цвет"), "DecorColor",
            [("", L.T("Свой")), ("accent", L.T("Акцент")), ("cover", L.T("Обложка")), ("rainbow", L.T("Радуга"))], () => _settings.DecorColor, v => { _settings.DecorColor = v; ApplyGarland(); }));
        var dots = new WrapPanel { Margin = new Thickness(92, 0, 0, 8) };
        foreach (var hex in AccentChoices)
        {
            var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 8, 4), Cursor = System.Windows.Input.Cursors.Hand, Background = new SolidColorBrush(Theme.Parse(hex) ?? Colors.White), ToolTip = hex };
            dot.MouseLeftButtonUp += (_, _) =>
            {
                _settings.DecorColor = hex; _settings.Save(); ApplyGarland();
                foreach (var chip in ((colours.Children[0] as DockPanel)!.Children[1] as WrapPanel)!.Children.OfType<RadioButton>()) chip.IsChecked = false;
            };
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
        var gallery = Gallery(DecorChoices, () => _settings.Decor.Length > 0 ? _settings.Decor : GarlandKind is { Length: > 0 } hung ? hung : "none", id =>
        {
            _settings.Decor = id;
            ApplyGarland();
            if (Math.Abs(Island.Margin.Top - IslandTopMargin) > 0.1) ApplyDock(animate: false);
            Refresh();
        }, DecorPicture);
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
        more.Children.Add(BackdropSlider(L.T("Заметность"), 20, 100, () => _settings.BackdropSeen, v => _settings.BackdropSeen = v));
        more.Children.Add(BackdropSlider(L.T("Скорость"), 20, 250, () => _settings.BackdropPace, v => _settings.BackdropPace = v));
        void Refresh()
        {
            bool own = _settings.Backdrop is not ("" or "none");
            more.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
            colours.Visibility = SeasonView.Tinted(_settings.Backdrop) ? Visibility.Visible : Visibility.Collapsed;
            hint.Text = own && Lite ? L.T("Включена облегчённая графика: фон виден, но стоит на месте.")
                : L.T("Живёт внутри острова с любой темой: и в открытом, и в капсуле. Наведите на картинку, чтобы посмотреть её в движении.");
        }
        var gallery = Gallery(BackdropChoices, () => _settings.Backdrop, id => { _settings.Backdrop = id; ApplyScene(); Refresh(); }, BackdropPicture);
        var tile = SettingsTile(L.T("ЖИВОЙ ФОН"), hint, gallery, more);
        tile.IsVisibleChanged += (_, _) => { if (tile.IsVisible) Refresh(); };
        Refresh();
        return tile;
    }

    private UIElement BackdropSlider(string label, int min, int max, Func<int> get, Action<int> set)
    {
        var slider = new Scrubber { Label = label, Format = v => (int)Math.Round(v) + "%", Minimum = min, Maximum = max, Step = 5, Value = get(), Margin = new Thickness(0, 0, 0, 8) };
        slider.ValueChanged += (_, e) => { if ((int)Math.Round(e.NewValue) == get()) return; set((int)Math.Round(e.NewValue)); _settings.SaveSoon(); ApplyScene(); };
        slider.IsVisibleChanged += (_, _) => { if (slider.IsVisible) slider.Value = get(); };
        return slider;
    }

    // ---------------------------------------------------------------- a gallery of things that move

    private sealed record Alive(FrameworkElement View, Action<double> Step);
    private const double GalleryCard = 106;   // four in a row of the settings page

    /// <summary>Cards to choose one from. Each is drawn when there is time for it and moves only under the pointer.</summary>
    private WrapPanel Gallery((string Id, string Name)[] choices, Func<string> now, Action<string> choose, Func<string, Alive> make)
    {
        const double w = GalleryCard, h = w * 0.645;
        var all = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        var cards = new Dictionary<string, Border>();
        void Mark()
        {
            foreach (var (id, card) in cards)
                if (id == now()) card.SetResourceReference(Border.BorderBrushProperty, "Accent"); else card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80));
        }
        foreach (var (id, name) in choices)
        {
            var still = new Image { Stretch = Stretch.Fill, Width = w, Height = h };
            var inside = new Grid { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), 12, 12), Children = { still } };
            var card = new Border { Width = w + 4, Height = h + 4, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Child = inside, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = name };
            cards[id] = card;
            // pictures of all of them at once would hold the page up as it opens
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                var m = make(id);
                m.Step(0);
                still.Source = Pictured(m.View, w, h);
            });
            DispatcherTimer? alive = null;
            card.MouseEnter += (_, _) =>
            {
                if (Services.Motion.Reduced || Lite) return;
                var m = make(id);
                inside.Children.Add(m.View);
                var clock = Stopwatch.StartNew();
                alive = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => { m.Step(Math.Min(0.1, clock.Elapsed.TotalSeconds)); clock.Restart(); }, Dispatcher);
            };
            void Rest() { alive?.Stop(); alive = null; while (inside.Children.Count > 1) inside.Children.RemoveAt(1); }
            card.MouseLeave += (_, _) => Rest();
            card.IsVisibleChanged += (_, _) => { if (!card.IsVisible) Rest(); };
            card.MouseLeftButtonUp += (_, _) => { choose(id); _settings.Save(); Mark(); };
            var label = new TextBlock { Text = name, FontSize = 11.5, Margin = new Thickness(2, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = w };
            all.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 6, 8), Children = { card, label } });
        }
        all.IsVisibleChanged += (_, _) => { if (all.IsVisible) Mark(); };   // the New Year's tile, an outfit or a theme may have changed it
        Mark();
        return all;
    }

    private RenderTargetBitmap Pictured(FrameworkElement view, double w, double h)
    {
        view.Measure(new Size(w, h));
        view.Arrange(new Rect(0, 0, w, h));
        view.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(w * Dpi), (int)Math.Ceiling(h * Dpi), 96 * Dpi, 96 * Dpi, PixelFormats.Pbgra32);
        bmp.Render(view);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>The pill on a piece of wallpaper with this round it.</summary>
    private Alive DecorPicture(string id)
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
        return new Alive(new Viewbox { Width = GalleryCard, Height = GalleryCard * 0.645, Stretch = Stretch.Fill, Child = wall, IsHitTestVisible = false }, Step);
    }

    /// <summary>A piece of the island with this moving in it.</summary>
    private Alive BackdropPicture(string id)
    {
        var kind = id switch { "none" => "", "" => _settings.Scene ?? "", _ => id };
        if (!SeasonView.Known(kind)) kind = "";
        var view = new SeasonView { Kind = kind, Width = 192, Height = 124, Light = !_settings.DarkTheme, Level = 0.6 };
        for (int i = 0; i < 40; i++) view.Step(0.05);   // a moment into it, not its empty first picture
        var isle = Theme.Parse(_settings.IslandColor) ?? Colors.Black;
        var under = new Grid { Width = 192, Height = 124, Background = new SolidColorBrush(_settings.DarkTheme ? isle : Blend(isle, Colors.White, isle == Colors.Black ? 0.95 : 0.8)), Children = { view } };
        return new Alive(new Viewbox { Width = GalleryCard, Height = GalleryCard * 0.645, Stretch = Stretch.Fill, Child = under, IsHitTestVisible = false }, dt => { view.Level = 0.5 + 0.4 * Math.Sin(Environment.TickCount64 / 300.0); view.Step(dt); });
    }
}
