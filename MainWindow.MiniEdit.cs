using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: Settings → Island → "The capsule and the circles": the capsule as it stands, with a "+" at each of its four places. A
/// "+" opens the list of parts for that place; a part chosen there shows its looks, its colours and where to move it.
/// </summary>
public partial class MainWindow
{
    private StackPanel? _miniEditor;
    private readonly List<Mini> _editorMinis = [];
    private MiniPart? _miniChosen;
    private string _miniPlace = "";    // the "+" pressed: "left", "inleft", "inright", "right"
    private string? _miniGroup;

    private UIElement MiniTile()
    {
        _miniEditor = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        RenderMiniEditor();
        return SettingsTile(L.T("КАПСУЛА И КРУЖОЧКИ"),
            SettingsHint(L.T("Нажмите «+» там, где нужна новая деталь: в самой капсуле или в кружочке рядом с ней. Нажмите на деталь, чтобы сменить её вид, подвинуть или убрать.")),
            _miniEditor,
            SettingsSlider(L.T("Размер кружочков"), 24, 36, 2, () => _settings.SideSize, v => { _settings.SideSize = v; BuildMinis(); }, v => v == 36 ? L.T("как капсула") : v.ToString(Loc.Culture)),
            Edition.Study ? new Border() : new StackPanel { Children = { SettingsChoice(L.T("Сердечко"), "MusicHeart", [("yandex", L.T("Для Яндекс Музыки")), ("any", L.T("Для любой музыки")), ("none", L.T("Нет"))], () => _settings.MusicHeart, v => _settings.MusicHeart = v),
                SettingsHint(L.T("Появляется справа от капсулы, пока играет музыка. В Яндекс Музыке нажимает её собственную кнопку «Нравится»: в плеере острова, в приложении или во вкладке браузера, которая открыта впереди. Если окно плеера свёрнуто, а песня сменилась, остров на мгновение покажет его: иначе не видно, стоит ли уже лайк. Другую музыку сохраняет в избранном острова.")) } },
            SettingsHint(L.T("Правый клик по детали на экране открывает её меню. У боковых краёв экрана и на панели задач кружочки не показываются.")));
    }

    private void OpenMiniEditor() => OpenSettingsAt(IslandTopHost);

    /// <summary>The settings, at the page with this host of tiles, its first tile on top.</summary>
    private void OpenSettingsAt(StackPanel host)
    {
        OpenTab(TabSettings);
        Dispatcher.BeginInvoke(() =>
        {
            ShowSettingsPageOf(host);
            Dispatcher.BeginInvoke(() =>
            {
                if (host.Children.Count > 0) SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + host.Children[0].TranslatePoint(new Point(), SettingsScroll).Y);
            }, DispatcherPriority.Loaded);
        }, DispatcherPriority.Loaded);
    }

    private void MiniEdit_Click(object sender, RoutedEventArgs e) => OpenMiniEditor();

    private void RenderMiniEditor()
    {
        if (_miniEditor == null) return;
        if (_miniChosen != null && !_settings.Parts.All.Contains(_miniChosen)) _miniChosen = null;
        if (_miniChosen != null) _miniPlace = "";
        _miniEditor.Children.Clear();
        _editorMinis.Clear();
        _miniEditor.Children.Add(MiniStrip());
        UIElement? below = _miniChosen != null ? MiniOptions(_miniChosen) : _miniPlace.Length > 0 ? MiniList() : null;
        Remeasure();
        if (below == null) return;
        _miniEditor.Children.Add(below);
        // what has just opened under the capsule is seen without scrolling to it
        Dispatcher.BeginInvoke(() => _miniEditor.BringIntoView(new Rect(0, -60, 10, Math.Min(_miniEditor.ActualHeight + 70, 460))), DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- the capsule as it stands

    private UIElement MiniStrip()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var inside = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var time = new TextBlock { Text = DateTime.Now.ToString(_settings.Clock12 ? "h:mm" : "HH:mm"), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        time.SetResourceReference(TextBlock.ForegroundProperty, "Fg");

        row.Children.Add(MiniPlus("left"));
        foreach (var p in _settings.Parts.Left) Add(row, p, alone: true);
        inside.Children.Add(MiniPlus("inleft"));
        foreach (var p in _settings.Parts.InLeft) Add(inside, p, alone: false);
        inside.Children.Add(time);
        foreach (var p in _settings.Parts.InRight) Add(inside, p, alone: false);
        inside.Children.Add(MiniPlus("inright"));
        var capsule = new Border { Height = 36, CornerRadius = new CornerRadius(18), Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(5, 0, 5, 0), BorderThickness = new Thickness(1), Child = inside };
        capsule.SetResourceReference(Border.BackgroundProperty, "IslandBg");
        capsule.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        row.Children.Add(capsule);
        foreach (var p in _settings.Parts.Right) Add(row, p, alone: true);
        row.Children.Add(MiniPlus("right"));

        // a piece of a desktop under it: that is where it stands
        var wall = new LinearGradientBrush(Color.FromRgb(0x3C, 0x55, 0x8E), Color.FromRgb(0x8A, 0x5A, 0x92), 20);
        wall.Freeze();
        return new Border
        {
            Height = 72, CornerRadius = new CornerRadius(14), Background = wall, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 0, 10),
            Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, MaxHeight = 46, Child = row },
        };

        void Add(Panel to, MiniPart p, bool alone)
        {
            if (MakeMini(p, alone ? 32 : InsideSize, alone) is not { } m)
            {
                // from a newer version, or its tab is gone: it can still be taken away
                m = new Mini(p, new(p.Id, MiniOwn, "\uE9CE", p.Id, "#8E8E93", "icon", () => new("\uE9CE", Dim: true)), new MiniView("icon", alone ? 32 : InsideSize, alone, Colors.Gray));
                m.Update();
            }
            m.View.Wheel = null;
            m.View.Press = () => { _miniChosen = _miniChosen == p ? null : p; _miniPlace = ""; RenderMiniEditor(); };
            m.View.Cursor = System.Windows.Input.Cursors.Hand;
            _editorMinis.Add(m);
            var ring = new Border { CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(2), Padding = new Thickness(1), Margin = new Thickness(1, 0, 1, 0), VerticalAlignment = VerticalAlignment.Center, Child = m.View, BorderBrush = Brushes.Transparent };
            if (p == _miniChosen) ring.SetResourceReference(Border.BorderBrushProperty, "Accent");
            to.Children.Add(ring);
        }
    }

    private static string PlaceName(string place) => place switch
    {
        "left" => L.T("Кружочек слева от капсулы"), "inleft" => L.T("В капсуле, слева от часов"), "inright" => L.T("В капсуле, справа от часов"), _ => L.T("Кружочек справа от капсулы"),
    };

    private FrameworkElement MiniPlus(string place)
    {
        var (_, parts, most) = MiniPlaces.First(x => x.Id == place);
        bool alone = place is "left" or "right", on = _miniPlace == place, full = parts.Count >= most;
        double d = alone ? 28 : 20;
        var circle = new Ellipse { Width = d, Height = d, StrokeThickness = 1.2, StrokeDashArray = on ? null : [2.5, 2], Stroke = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)), Fill = Brushes.Transparent };
        if (!alone) circle.SetResourceReference(Shape.StrokeProperty, "Fg3");
        if (on) { circle.SetResourceReference(Shape.FillProperty, "Accent"); circle.Stroke = Brushes.Transparent; }
        var plus = new TextBlock { Text = "\uE710", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = d * 0.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White, IsHitTestVisible = false };
        if (!alone && !on) plus.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var b = new Button { Style = (Style)FindResource("IconButton"), Width = d + 4, Height = d + 4, Content = new Grid { Children = { circle, plus } }, ToolTip = PlaceName(place), Margin = new Thickness(2, 0, 2, 0), Uid = "plus:" + place, Visibility = full ? Visibility.Collapsed : Visibility.Visible };
        b.Click += (_, _) => { _miniChosen = null; _miniPlace = on ? "" : place; RenderMiniEditor(); };
        return b;
    }

    // ---------------------------------------------------------------- the list to add from

    private void AddMini(MiniPart p)
    {
        var place = MiniPlaces.FirstOrDefault(x => x.Id == _miniPlace);
        if (place.Parts == null || place.Parts.Count >= place.Most) return;
        // to the left it is put on the outer side, as to the right: the one nearest to the clock stays where it was
        if (_miniPlace is "left" or "inleft") place.Parts.Insert(0, p); else place.Parts.Add(p);
        _miniChosen = p;
        MinisChanged();
    }

    private UIElement MiniList()
    {
        _miniGroup ??= MiniSwitches;
        var all = new StackPanel();
        all.Children.Add(new TextBlock { Style = (Style)FindResource("Caption"), Text = PlaceName(_miniPlace), Margin = new Thickness(0, 0, 0, 8) });
        var groups = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var g in MiniGroups.Where(g => g == MiniOwn || MiniKinds.Exists(k => k.Group == g)))
        {
            var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "MiniGroup", Content = g, IsChecked = g == _miniGroup, Margin = new Thickness(0, 0, 4, 4) };
            chip.Checked += (_, _) => { _miniGroup = g; RenderMiniEditor(); };
            groups.Children.Add(chip);
        }
        all.Children.Add(groups);
        if (_miniGroup == MiniOwn) { all.Children.Add(OwnMinis()); return all; }

        var items = new WrapPanel();
        bool alone = _miniPlace is "left" or "right";
        foreach (var k in MiniKinds.Where(k => k.Group == _miniGroup && !(k.Id == "battery" && BatteryPercent() < 0)))
        {
            var chip = MiniChip(new MiniView(k.UsualLook(alone) is "ring" or "num" or "leaf" or "dial" ? k.UsualLook(alone) : "icon", 22, false, Theme.Parse(k.Color) ?? Colors.White), k.Name, () => AddMini(new MiniPart { Id = k.Id }));
            chip.Uid = "mini:" + k.Id;
            var view = (MiniView)((StackPanel)chip.Content).Children[0];
            var m = new Mini(new MiniPart { Id = k.Id }, k, view);
            m.Update();
            _editorMinis.Add(m);
            items.Children.Add(chip);
        }
        all.Children.Add(items);
        return all;
    }

    private Button MiniChip(FrameworkElement icon, string name, Action add)
    {
        icon.Margin = new Thickness(0, 0, 8, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 190, TextTrimming = TextTrimming.CharacterEllipsis } } };
        var b = new Button { Style = (Style)FindResource("GhostPill"), Content = row, Padding = new Thickness(8, 5, 12, 5), Margin = new Thickness(0, 0, 6, 6) };
        b.Click += (_, _) => add();
        return b;
    }

    /// <summary>A program by its name, a site by its address, any file or folder, what is on Home already; and the user's own words.</summary>
    private UIElement OwnMinis()
    {
        void Open(string path) => AddMini(new MiniPart { Id = OpenPart + path });
        FrameworkElement Picture(string path) => new Image { Source = SiteLinks.IsSite(path) ? SiteBadge(path) : _apps.Icon(path) ?? ShellIcons.Get(path, 64) ?? SmallAppIcon(path), Width = 18, Height = 18 };
        var found = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var box = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, MaxLength = 200 };
        void Search()
        {
            found.Children.Clear();
            var q = box.Text.Trim();
            if (SiteLinks.AddressFrom(q) is { } site) found.Children.Add(MiniChip(Picture(site), SiteLinks.NameOf(site), () => Open(site)));
            // nothing typed yet: what is on Home, that is what one uses
            var paths = q.Length == 0 ? DockHere.Take(10).Select(p => (Name: KindOf(new MiniPart { Id = OpenPart + p })!.Name, Path: p)) : _apps.Search(q, 8).Select(a => (a.Name, a.Path));
            foreach (var (name, path) in paths) found.Children.Add(MiniChip(Picture(path), name, () => Open(path)));
            if (found.Children.Count == 0) found.Children.Add(SettingsHint(q.Length == 0 ? L.T("Начните вводить название программы.") : L.T("Ничего не найдено")));
            Remeasure();
        }
        box.TextChanged += (_, _) => Search();
        _ = _apps.EnsureLoadedAsync().ContinueWith(_ => Dispatcher.BeginInvoke(() => { if (box.IsVisible) Search(); }));
        Search();

        Button Pick(string text, bool folder)
        {
            var b = new Button { Style = (Style)FindResource("GhostPill"), Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += (_, _) => { if ((folder ? PickPath(folder: true, L.T("Добавить папку")) : PickPath(folder: false, L.T("Добавить файл или программу"), L.T("Все файлы") + "|*.*")) is { } path) Open(path); };
            return b;
        }
        var words = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, MaxLength = 24 };
        var say = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Добавить"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0) };
        say.Click += (_, _) => { if (words.Text.Trim().Length > 0) AddMini(new MiniPart { Id = "text", Text = words.Text.Trim() }); };
        DockPanel.SetDock(say, Dock.Right);
        return new StackPanel
        {
            Children =
            {
                AtelierPlaceholder(box, L.T("Программа или адрес сайта")), found,
                new WrapPanel { Margin = new Thickness(0, 4, 0, 4), Children = { Pick(L.T("Файл или программа…"), false), Pick(L.T("Папка…"), true) } },
                new DockPanel { Margin = new Thickness(0, 0, 0, 12), Children = { say, AtelierPlaceholder(words, L.T("Своя надпись или смайлик")) } },
            },
        };
    }

    // ---------------------------------------------------------------- a part chosen

    private UIElement MiniOptions(MiniPart p)
    {
        var kind = KindOf(p);
        bool alone = _settings.Parts.Left.Contains(p) || _settings.Parts.Right.Contains(p);
        var all = new StackPanel();
        all.Children.Add(new TextBlock { Style = (Style)FindResource("Caption"), Text = kind?.Name ?? p.Id, Margin = new Thickness(0, 0, 0, 8), TextTrimming = TextTrimming.CharacterEllipsis });

        if (p.Id == "text")
        {
            var words = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, MaxLength = 24, Text = p.Text, Margin = new Thickness(0, 0, 0, 8) };
            words.LostFocus += (_, _) => { if (words.Text.Trim() is { Length: > 0 } t && t != p.Text) { p.Text = t; MinisChanged(); } };
            words.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && words.Text.Trim() is { Length: > 0 } t) { e.Handled = true; p.Text = t; MinisChanged(); } };
            all.Children.Add(words);
        }
        string look = kind == null ? "" : kind.AllLooks.Contains(p.Look) ? p.Look : kind.UsualLook(alone);
        if (kind is { AllLooks.Length: > 1 })
        {
            var looks = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            foreach (var l in kind.AllLooks)
            {
                var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "MiniLook", Content = LookName(l), IsChecked = l == look, Margin = new Thickness(0, 0, 4, 4), Tag = l };
                chip.Checked += (_, _) => { p.Look = l; MinisChanged(); };
                looks.Children.Add(chip);
            }
            all.Children.Add(looks);
        }
        TextBlock Of(string text) => new() { Style = (Style)FindResource("Muted"), Text = text, Margin = new Thickness(0, 4, 0, 6) };
        if (kind != null && look != "text" && !p.Id.StartsWith(OpenPart, StringComparison.Ordinal))
        {
            // the usual one: its own, where it shows it (lit, as a ring, a graph…), else the text's
            var usual = kind.Now().Ink is { } own ? TintText(own.ToString()) : kind.Group == MiniSwitches || kind.Id is LikePart or "todo" or "unread" or "manga" || look is "ring" or "num" or "graph" or "leaf" or "dial" ? TintText(kind.Color) : (Brush)FindResource("Fg");
            all.Children.Add(Of(L.T("Цвет значка")));
            all.Children.Add(new ColorChooser(MiniColors.Select(hex => ColorChooser.Ready(hex)).Prepend(("", L.T("Обычный цвет"), usual)),
                () => p.Color, hex => { p.Color = hex; MinisRepainted(); }) { Margin = new Thickness(0, 0, 0, 6) });
        }
        if (kind != null && alone)
        {
            var now = kind.Now();
            var ready = new List<(string, string, Brush)> { ("", L.T("Как капсула"), (Brush)FindResource("SidePlate")) };
            if (now.Picture is System.Windows.Media.Imaging.BitmapSource icon) ready.Add(("icon", L.T("По значку"), TintText(IconArt.Behind(IconArt.Of(icon)).ToString())));
            ready.AddRange(MiniColors.Append("#000000").Select(hex => ColorChooser.Ready(hex)));
            all.Children.Add(Of(L.T("Цвет кружочка")));
            all.Children.Add(new ColorChooser(ready, () => p.Back, id => { p.Back = id; MinisRepainted(); }) { Margin = new Thickness(0, 0, 0, 6) });
            // one after another it would be a lot of clicks for a row of programs
            var others = _settings.Parts.Left.Concat(_settings.Parts.Right).Where(o => o != p && o.Id.StartsWith(OpenPart, StringComparison.Ordinal) == p.Id.StartsWith(OpenPart, StringComparison.Ordinal)).ToList();
            if (others.Count > 0)
            {
                var same = new Button { Style = (Style)FindResource("GhostPill"), Content = p.Id.StartsWith(OpenPart, StringComparison.Ordinal) ? L.T("Так же у всех программ") : L.T("Такой цвет у всех"), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Left };
                same.Click += (_, _) =>
                {
                    foreach (var o in others) { o.Back = p.Back; if (KindOf(o) is { } k && k.AllLooks.Contains(p.Look) && p.Id.StartsWith(OpenPart, StringComparison.Ordinal)) o.Look = p.Look; }
                    MinisChanged();
                };
                all.Children.Add(same);
            }
        }

        Button Move(string glyph, string tip, int way, bool can)
        {
            var b = new Button { Style = (Style)FindResource("IconButton"), Content = glyph, ToolTip = tip, FontSize = 13, IsEnabled = can, Opacity = can ? 1 : 0.35, Margin = new Thickness(0, 0, 4, 0) };
            b.Click += (_, _) => MoveMini(p, way);
            return b;
        }
        var places = MiniPlaces;
        var remove = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Убрать"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        remove.Click += (_, _) => RemoveMini(p);
        var done = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Готово"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        done.Click += (_, _) => { _miniChosen = null; RenderMiniEditor(); };
        all.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10),
            Children =
            {
                Move("\uE76B", L.T("Левее"), -1, places[0].Parts.FirstOrDefault() != p),
                Move("\uE76C", L.T("Правее"), 1, places[^1].Parts.LastOrDefault() != p),
                remove, done,
            },
        });
        return all;
    }
}
