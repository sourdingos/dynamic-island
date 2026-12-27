using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: Home changed right on it, as on a phone: the pencil in the header, a long press on a tile, the island's menu or
/// Settings. Every tile gets a frame: drag it to any place, its corner makes it larger and smaller, a press shows what else
/// there is to choose, the cross takes it away; the bar on top adds what isn't there yet and takes back the last change.
/// Everything is kept at once; "Done", Esc or folding the island ends it.
/// </summary>
public partial class MainWindow
{
    private bool _homeEditing, _homeAdding;
    /// <summary>The tile whose options the bar shows: its key in the order, "" for none.</summary>
    private string _homeChosen = "";
    /// <summary>The frames by their tiles' keys: a tile that changes its size is another element, its frame stays.</summary>
    private readonly Dictionary<string, Grid> _homeFrames = [];

    // the tile in the hand ("": none): where it was taken, whether it has moved; Home as it was then, and its rows' heights
    private string _homeHeld = "";
    private Point _homeGrab, _homePress;
    private bool _homeMoved;
    private HomeBoard _homeWas = new();
    private Func<double, (int Band, int Row)> _homeRowsWere = _ => (0, 0);
    private readonly TranslateTransform _homeFollow = new();
    /// <summary>Where the tile in the hand would land.</summary>
    private readonly Border _homeLand = new() { IsHitTestVisible = false, BorderThickness = new Thickness(2), Opacity = 0.55 };

    private FrameworkElement? HomeTileOf(string key) => HomeTiles.Children.OfType<FrameworkElement>().FirstOrDefault(t => TileReorder.KeyOf(t) == key);

    private readonly DispatcherTimer _homeHold = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private Point _homeHoldAt;

    private void InitHomeEdit()
    {
        // not in the middle of laying the tiles out: the frames would keep their old sizes
        HomeTiles.Arranged += () => { if (_homeEditing) Dispatcher.BeginInvoke(PlaceHomeFrames, DispatcherPriority.Render); };
        HomeEditBar.SizeChanged += (_, _) => { if (_homeEditing) { FitHomeHeight(); Remeasure(); } };

        // a long press on a tile, as on a phone (not on a text field or anything that is dragged itself)
        HomePage.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _homeHold.Stop();
            if (_homeEditing || _homeOpen != null || Mouse.Captured is not (null or ButtonBase) || Holds(e.OriginalSource as DependencyObject)) return;
            _homeHoldAt = e.GetPosition(HomePage);
            _homeHold.Start();
        };
        HomePage.PreviewMouseMove += (_, e) => { if (_homeHold.IsEnabled && (e.GetPosition(HomePage) - _homeHoldAt).Length > 5) _homeHold.Stop(); };
        HomePage.PreviewMouseLeftButtonUp += (_, _) => _homeHold.Stop();
        _homeHold.Tick += (_, _) =>
        {
            _homeHold.Stop();
            if (Mouse.LeftButton != MouseButtonState.Pressed || Mouse.Captured is not (null or ButtonBase) || _dragging || !HomePage.IsVisible) return;
            _pressed = false;        // no longer the island's
            Mouse.Capture(null);     // nor a click on the button under it
            EditHome(true);
        };

        static bool Holds(DependencyObject? d)
        {
            for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) if (d is TextBoxBase or RangeBase or ScrollBar) return true;
            return false;
        }
    }

    private void HomeEdit_Click(object sender, RoutedEventArgs e) => EditHome(!_homeEditing);

    private void EditHome(bool on)
    {
        if (on == _homeEditing) return;
        if (on)
        {
            if (_mode != Mode.Expanded || TabHome.IsChecked != true) OpenTab(TabHome);
            if (_mode != Mode.Expanded) return;
            CloseHomeWidget();
        }
        _homeEditing = on;
        _homeAdding = false;
        _homeChosen = "";
        _homeUndo.Clear();
        _pinnedOpen = on;   // it doesn't fold under the hand
        HomeTiles.Glide = on;
        HomeFrames.Visibility = HomeEditBar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        HomeEditButton.Content = on ? "\uE73E" : "\uE70F";
        HomeEditButton.ToolTip = on ? L.T("Готово") : L.T("Настроить главную");
        if (on) HomeEditButton.SetResourceReference(ForegroundProperty, "Accent"); else HomeEditButton.ClearValue(ForegroundProperty);
        if (on) { RenderHomeBar(); PlaceHomeFrames(); }
        else
        {
            LetGoOfTile();
            HomeFrames.Children.Clear();
            _homeFrames.Clear();
            foreach (UIElement tile in HomeTiles.Children) tile.RenderTransform = null;
            HomeEditBar.Child = null;
            if (IsKeyboardFocusWithin) Keyboard.ClearFocus();   // a new to-do list took it: the island must be able to fold
        }
        FitHomeHeight();
        Remeasure();
    }

    // ---------------------------------------------------------------- the bar on top

    /// <summary>What a tile is called, and whether the user can take it away.</summary>
    private (string Name, bool Own) HomeTileName(string key) => key switch
    {
        "ActionsGrid" => (L.T("Быстрые действия"), true),
        "HomeMusic" => (L.T("Музыка"), true),
        "HomeWeather" => (L.T("Погода"), true),
        "HomeApps" => (L.T("Приложения и сайты"), true),
        "HomeMissed" => (L.T("Уведомления"), false),
        "ClaudePlanTile" => (L.T("План Claude Code"), false),
        _ when IsButton(key) => (AllActions.FirstOrDefault(a => ButtonKey(a.Id) == key).Label ?? key, true),
        _ when IsMini(key) => (KindOf(new MiniPart { Id = key[2..] })?.Name ?? key, true),
        _ => (WidgetKinds.FirstOrDefault(k => TileKey(k.Id) == key)?.Name ?? key, true),
    };

    private void RenderHomeBar()
    {
        TextBlock Text(string s, bool muted = true)
        {
            var t = new TextBlock { Text = s, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Fg2" : "Fg");
            return t;
        }
        Button Do(string style, object content, Action click)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = content, Padding = new Thickness(13, 6, 13, 6), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Click += (_, _) => click();
            return b;
        }

        var rows = new StackPanel();
        var top = new DockPanel();
        var done = Do("AccentPill", L.T("Готово"), () => EditHome(false));
        var add = Do("Pill", L.T(_homeAdding ? "Скрыть список" : "+ Добавить"), () => { _homeAdding = !_homeAdding; RenderHomeBar(); });
        DockPanel.SetDock(done, Dock.Right); DockPanel.SetDock(add, Dock.Right);
        top.Children.Add(done); top.Children.Add(add);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 0, 0, 0) };
        if (_homeUndo.Count > 0)
        {
            var back = Do("GhostPill", L.T("Отменить"), UndoHome);
            back.ToolTip = L.T("Вернуть, как было до последнего изменения");
            left.Children.Add(back);
        }
        if (_homeBoard.Close() is var closer && !SamePlaces(_homeBoard, closer))
        {
            var close = Do("GhostPill", L.T("Сдвинуть плотнее"), () => { RememberHome(); HomeChanged(_homeChosen, _homeBoard.Close()); });
            close.ToolTip = L.T("Убрать пустые места между плитками");
            left.Children.Add(close);
        }
        top.Children.Add(left);
        rows.Children.Add(top);
        if (_homeChosen.Length == 0 && !_homeAdding)
        {
            var hint = Text(L.T("Перетащите плитку в любое место, за угол меняется размер. Нажмите на неё — там настройка."));
            hint.Margin = new Thickness(0, 10, 0, 0);
            rows.Children.Add(hint);
        }

        if (_homeChosen.Length > 0)
        {
            var (name, own) = HomeTileName(_homeChosen);
            var line = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var title = Text(name, muted: false);
            title.FontWeight = FontWeights.SemiBold;
            title.Margin = new Thickness(0, 0, 12, 0);
            if (own)
            {
                var off = Do("DangerPill", L.T("Убрать"), () => RemoveFromHome(_homeChosen));
                DockPanel.SetDock(off, Dock.Right);
                line.Children.Add(off);
            }
            line.Children.Add(title);
            string id = _homeChosen.StartsWith("w:", StringComparison.Ordinal) ? _homeChosen[2..] : "";
            if (id.Length > 0 && _homeWidgets.TryGetValue(id, out var w))
            {
                var sizes = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (char c in HomeKinds.First(k => k.Id == id).Shapes.OrderBy(c => "SMTLWG".IndexOf(c)))
                {
                    var cells = HomeCells(FromLetter(c));
                    var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeShape", Content = ShapeName(c), IsChecked = cells == w.Cells, Margin = new Thickness(0, 0, 4, 0) };
                    chip.Click += (_, _) => ReshapeHome(TileKey(id), cells);
                    sizes.Children.Add(chip);
                }
                if (HomeKinds.First(k => k.Id == id).Shapes.All(c => HomeCells(FromLetter(c)) != w.Cells)) sizes.Children.Add(Text($"{w.Cells.Cols} × {w.Cells.Rows}"));
                line.Children.Add(sizes);
            }
            else if (IsMini(_homeChosen) && _homeMinis.TryGetValue(_homeChosen[2..], out var mini))
            {
                var looks = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                var round = mini.Part.Kind.AllLooks.Where(l => l is not ("value" or "graph" or "name" or "text")).ToList();
                if (round.Count > 1)
                    foreach (var look in round)
                    {
                        var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeShape", Content = LookName(look), IsChecked = look == mini.Part.View.Look, Margin = new Thickness(0, 0, 4, 0) };
                        chip.Click += (_, _) =>
                        {
                            RememberHome();
                            _settings.HomeMinis[mini.Part.Part.Id] = look;
                            HomeTiles.Children.Remove(mini.Tile);
                            _homeMinis.Remove(mini.Part.Part.Id);   // made anew
                            HomeChanged(MiniKey(mini.Part.Part.Id));
                        };
                        looks.Children.Add(chip);
                    }
                line.Children.Add(looks);
            }
            else if (IsButton(_homeChosen) && _settings.HomeButtons.ContainsKey(_homeChosen[2..]))
            {
                string action = _homeChosen[2..];
                var looks = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var (kind, label, cols) in new[] { ("icon", L.T("Значок"), 1), ("wide", L.T("С названием"), 2) })
                {
                    var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeShape", Content = label, IsChecked = _homeButtons.GetValueOrDefault(action)?.Cells == (cols, 1), Margin = new Thickness(0, 0, 4, 0) };
                    string to = kind;
                    chip.Click += (_, _) => { RememberHome(); _settings.HomeButtons[action] = to; HomeChanged(ButtonKey(action), _homeBoard.Resize(ButtonKey(action), cols, 1)); };
                    looks.Children.Add(chip);
                }
                if (_settings.HomeButtons.Count > 1) looks.Children.Add(Do("GhostPill", L.T("Собрать все кнопки в блок"), () => { RememberHome(); GatherActions(); }));
                line.Children.Add(looks);
            }
            else if (_homeChosen == "ActionsGrid")
            {
                var looks = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var (round, label) in new[] { (false, L.T("Есть крупные")), (true, L.T("Все круглые")) })
                {
                    var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeShape", Content = label, IsChecked = _settings.ActionsRound == round, Margin = new Thickness(0, 0, 4, 0) };
                    bool to = round;
                    chip.Click += (_, _) => { RememberHome(); _settings.ActionsRound = to; HomeChanged("ActionsGrid"); };
                    looks.Children.Add(chip);
                }
                looks.Children.Add(Do("GhostPill", L.T("Разделить на отдельные кнопки"), () => { RememberHome(); SplitActions(); }));
                line.Children.Add(looks);
            }
            else if (!own) line.Children.Add(Text(L.T("Появляется сам, когда есть что показать.")));
            else line.Children.Add(new FrameworkElement());
            rows.Children.Add(line);

            if (_homeChosen.StartsWith("w:", StringComparison.Ordinal) && FunShelves.Contains(_homeChosen[2..]))
            {
                string shelf = _homeChosen[2..];
                var set = Do("Pill", L.T("Что показывать…"), () => { EditHome(false); OpenFun(shelf == "mangashelf" ? "manga" : "games", "widget:" + shelf); });
                set.HorizontalAlignment = HorizontalAlignment.Left; set.Margin = new Thickness(0, 10, 0, 0);
                rows.Children.Add(set);
            }
            if (_homeChosen == "w:power")
            {
                var strip = ReorderStrip(PowerChosen.Concat(PowerActions.Except(PowerChosen)).Select(id => new StripItem(id, ActionFace(id).Label, PowerChosen.Contains(id))), state =>
                {
                    if (!state.Any(s => s.On)) return;   // the last one stays
                    _settings.PowerButtons = state.Where(s => s.On).Select(s => s.Id).ToList();
                    RemakeHomeWidget("power");
                });
                strip.Margin = new Thickness(0, 10, 0, -6);
                var says = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                var apart = Do("GhostPill", L.T("Разделить на отдельные кнопки"), () => { RememberHome(); SplitPower(); });
                DockPanel.SetDock(apart, Dock.Right);
                says.Children.Add(apart);
                says.Children.Add(Text(L.T("Нажмите, чтобы добавить кнопку или убрать её. Выключение и перезагрузка срабатывают сразу, без вопроса.")));
                rows.Children.Add(says);
                rows.Children.Add(strip);
            }
            if (_homeChosen == "ActionsGrid")
            {
                var chosen = _settings.Actions.Where(a => AllActions.Any(x => x.Id == a)).Distinct().ToList();
                var strip = ReorderStrip(chosen.Concat(AllActions.Select(a => a.Id).Where(a => !chosen.Contains(a) && ActionHere(a))).Select(a => new StripItem(a, AllActions.First(x => x.Id == a).Label, chosen.Contains(a))), state =>
                {
                    _settings.Actions = state.Where(s => s.On).Select(s => s.Id).ToList();
                    _settings.Save();
                    BuildHome();
                });
                strip.Margin = new Thickness(0, 10, 0, -6);
                rows.Children.Add(Text(L.T("Нажмите, чтобы добавить кнопку или убрать её. Перетащите, чтобы поменять порядок.")));
                ((FrameworkElement)rows.Children[^1]).Margin = new Thickness(0, 8, 0, 0);
                rows.Children.Add(strip);
            }
        }

        if (_homeAdding)
        {
            // one group at a time: all of them at once would leave no room for Home itself
            var offers = HomeOffers().ToList();
            var groups = HomeGroups.Where(g => offers.Any(o => o.Group == g)).ToList();
            if (!groups.Contains(_homeGroup)) _homeGroup = groups.FirstOrDefault() ?? "";
            var tabs = new WrapPanel { Margin = new Thickness(-4, 12, 0, 0) };
            foreach (var g in groups)
            {
                var tab = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeGroup", Content = g, IsChecked = g == _homeGroup, Margin = new Thickness(0, 0, 4, 0), Tag = g };
                tab.Click += (_, _) => { _homeGroup = (string)tab.Tag; RenderHomeBar(); };
                tabs.Children.Add(tab);
            }
            var list = new WrapPanel { Margin = new Thickness(0, 10, 0, -6) };
            foreach (var (key, glyph, _) in offers.Where(o => o.Group == _homeGroup))
            {
                var icon = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
                var chip = new Button
                {
                    Style = (Style)FindResource("ToolChip"), Margin = new Thickness(0, 0, 6, 6), Uid = key,
                    Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = HomeTileName(key).Name, VerticalAlignment = VerticalAlignment.Center } } },
                };
                chip.Click += (_, _) => AddToHome(key);
                list.Children.Add(chip);
            }
            if (offers.Count == 0) rows.Children.Add(Text(L.T("Всё, что есть, уже на главной.")));
            else { rows.Children.Add(tabs); rows.Children.Add(list); }
        }
        HomeEditBar.Child = rows;
    }

    private static string ShapeName(char c) => c switch
    {
        'S' => L.T("Маленький"), 'M' => L.T("Средний"), 'T' => L.T("Высокий"), 'W' => L.T("Широкий"), 'G' => L.T("Огромный"), _ => L.T("Большой"),
    };

    private static readonly string GButtons = L.T("Кнопки"), GMini = L.T("Мини");
    private static string[] HomeGroups => [GMain, GDo, GPc, GTools, GButtons, GMini, GCalm];   // (not kept: the names of the groups are made after it)
    /// <summary>The group of the list "+ Add" that is shown.</summary>
    private string _homeGroup = GMain;

    /// <summary>What isn't on Home yet: the blocks that are off, the widgets, and the quick actions as buttons of their own.</summary>
    private IEnumerable<(string Key, string Glyph, string Group)> HomeOffers()
    {
        if (!_settings.HomeActions) yield return ("ActionsGrid", "\uE945", GMain);
        if (!_settings.HomeMusic && !Edition.Study) yield return ("HomeMusic", "\uE8D6", GMain);
        if (!_settings.HomeWeather && !Edition.Study) yield return ("HomeWeather", "\uE706", GMain);
        if (!_settings.HomeApps) yield return ("HomeApps", "\uE71D", GMain);
        var offered = OfferedWidgets.ToDictionary(k => k.Id);
        foreach (var (id, _, _) in HomeKinds)
            if (!_homeWidgets.ContainsKey(id) && offered.TryGetValue(id, out var kind)) yield return (TileKey(id), kind.Icon, kind.Group);
        foreach (var (id, glyph, _) in AllActions)
            if (!_settings.HomeButtons.ContainsKey(id) && ActionHere(id)) yield return (ButtonKey(id), glyph, GButtons);
        foreach (var k in HomeMiniKinds)
            if (!_settings.HomeMinis.ContainsKey(k.Id)) yield return (MiniKey(k.Id), k.Glyph, GMini);
    }

    // ---------------------------------------------------------------- adding, taking away, another size

    private void AddToHome(string key)
    {
        RememberHome();
        switch (key)
        {
            case "ActionsGrid": _settings.HomeActions = true; if (_settings.Actions.Count == 0) _settings.Actions = ["region", "full", "ocr"]; break;
            case "HomeMusic": _settings.HomeMusic = true; break;
            case "HomeWeather": _settings.HomeWeather = true; break;
            case "HomeApps": _settings.HomeApps = true; break;
            case var _ when IsMini(key): _settings.HomeMinis[key[2..]] = ""; break;
            case var _ when IsButton(key): _settings.HomeButtons[key[2..]] = WideActions.Contains(key[2..]) ? "wide" : "icon"; break;
            default: _settings.HomeWidgets[key[2..]] = HomeKinds.First(k => TileKey(k.Id) == key).Shapes[..1]; break;
        }
        HomeChanged(key);
    }

    private void RemoveFromHome(string key)
    {
        RememberHome();
        switch (key)
        {
            case "ActionsGrid": _settings.HomeActions = false; break;
            case "HomeMusic": _settings.HomeMusic = false; break;
            case "HomeWeather": _settings.HomeWeather = false; break;
            case "HomeApps": _settings.HomeApps = false; break;
            case var _ when IsButton(key): _settings.HomeButtons.Remove(key[2..]); break;
            case var _ when IsMini(key): _settings.HomeMinis.Remove(key[2..]); break;
            default: _settings.HomeWidgets.Remove(key[2..]); break;
        }
        HomeChanged("");
    }

    private void ReshapeHome(string key, (int Cols, int Rows) cells)
    {
        RememberHome();
        HomeChanged(key, _homeBoard.Resize(key, cells.Cols, cells.Rows));
    }

    /// <summary>The settings have changed (or the board: then that is kept first). Home is made from them, and where everything stands is kept.</summary>
    private void HomeChanged(string chosen, HomeBoard? board = null)
    {
        _homeChosen = chosen;
        if (board != null) { _homeBoard = board; KeepHome(); }
        BuildHome();
        ShowBoard(_homeBoard.Tidy());
        KeepHome();
        RenderHomeBar();
        ShowHomeChoice();
        if (_homeEditing) Dispatcher.BeginInvoke(PlaceHomeFrames, DispatcherPriority.Loaded);   // a block that keeps its size (one button less) doesn't lay the tiles out again
    }

    private static bool SamePlaces(HomeBoard a, HomeBoard b)
    {
        var (p, q) = (a.Places(), b.Places());
        return p.Count == q.Count && p.All(x => q.TryGetValue(x.Key, out var y) && x.Value.SequenceEqual(y));
    }

    /// <summary>What the widget is made of has changed: it is built again where it stands.</summary>
    private void RemakeHomeWidget(string id)
    {
        _settings.SaveSoon();
        if (!_homeWidgets.Remove(id, out var w)) return;
        HomeTiles.Children.Remove(w.Tile);
        ShowBoard(_homeBoard);
        if (HomePage.IsVisible) TickHome();
    }

    /// <summary>The power widget's buttons, each a tile of its own, in its place.</summary>
    private void SplitPower()
    {
        if (_homeBoard.Find("w:power") is not { } was) return;
        var ids = PowerChosen.Where(id => !_settings.HomeButtons.ContainsKey(id)).ToList();
        _settings.HomeWidgets.Remove("power");
        foreach (var id in ids) _settings.HomeButtons[id] = "icon";
        HomeChanged("", _homeBoard.Replace("w:power", ids.Select(id => (ButtonKey(id), 1, 1))));
    }

    // ---------------------------------------------------------------- taking a change back

    private sealed record HomeState(bool Actions, bool Music, bool Weather, bool Apps, bool Round, List<string> Buttons, Dictionary<string, string> Widgets, Dictionary<string, string> Single, Dictionary<string, string> Minis,
        Dictionary<string, int[]> Places, List<string>? Order);

    private readonly Stack<HomeState> _homeUndo = [];

    /// <summary>Before Home is changed: as it is now.</summary>
    private void RememberHome() => _homeUndo.Push(new(_settings.HomeActions, _settings.HomeMusic, _settings.HomeWeather, _settings.HomeApps, _settings.ActionsRound, [.. _settings.Actions], new(_settings.HomeWidgets), new(_settings.HomeButtons),
        new(_settings.HomeMinis), new(_settings.HomePlaces), _settings.TileOrder.TryGetValue(HomeKey, out var order) ? [.. order] : null));

    private void UndoHome()
    {
        if (!_homeUndo.TryPop(out var was)) return;
        (_settings.HomeActions, _settings.HomeMusic, _settings.HomeWeather, _settings.HomeApps, _settings.ActionsRound, _settings.Actions) = (was.Actions, was.Music, was.Weather, was.Apps, was.Round, was.Buttons);
        (_settings.HomeWidgets, _settings.HomeButtons, _settings.HomeMinis, _settings.HomePlaces) = (was.Widgets, was.Single, was.Minis, was.Places);
        if (was.Order != null) _settings.TileOrder[HomeKey] = was.Order; else _settings.TileOrder.Remove(HomeKey);
        _homeChosen = "";
        _settings.Save();
        BuildHome();
        RenderHomeBar();
        Dispatcher.BeginInvoke(PlaceHomeFrames, DispatcherPriority.Loaded);
    }

    /// <summary>The bar grew or the tiles moved: the chosen one is brought back into view.</summary>
    private void ShowHomeChoice() => Dispatcher.BeginInvoke(() =>
    {
        if (_homeChosen.Length == 0 || HomeTileOf(_homeChosen) is not { } tile) return;
        var slot = HomeTiles.SlotOf(tile);
        HomeScroll.Show(slot.Top, slot.Bottom);
    }, DispatcherPriority.Loaded);

    // ---------------------------------------------------------------- the frames

    /// <summary>A frame over every tile that is shown, where the tile stands (it slides and is carried with it).</summary>
    private void PlaceHomeFrames()
    {
        if (!_homeEditing) return;
        var shown = HomeTiles.Children.OfType<FrameworkElement>().Where(t => t.Visibility == Visibility.Visible && HomeTiles.SlotOf(t).Height > 1).ToDictionary(TileReorder.KeyOf);
        foreach (var gone in _homeFrames.Keys.Where(k => !shown.ContainsKey(k)).ToList()) { HomeFrames.Children.Remove(_homeFrames[gone]); _homeFrames.Remove(gone); }
        if (!HomeFrames.Children.Contains(_homeLand))
        {
            _homeLand.SetResourceReference(Border.BorderBrushProperty, "Accent");
            _homeLand.SetResourceReference(Border.CornerRadiusProperty, "TileRadius");
            HomeFrames.Children.Insert(0, _homeLand);
        }
        _homeLand.Visibility = _homeMoved && _homeHeld.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (key, tile) in shown)
        {
            if (!_homeFrames.TryGetValue(key, out var frame)) { frame = _homeFrames[key] = MakeHomeFrame(key); HomeFrames.Children.Add(frame); }
            var slot = HomeTiles.SlotOf(tile);
            frame.Width = slot.Width; frame.Height = slot.Height;
            Canvas.SetLeft(frame, slot.X); Canvas.SetTop(frame, slot.Y);
            frame.RenderTransform = tile.RenderTransform;
            if (key == _homeHeld) { _homeLand.Width = slot.Width; _homeLand.Height = slot.Height; Canvas.SetLeft(_homeLand, slot.X); Canvas.SetTop(_homeLand, slot.Y); }
            PaintHomeFrame(key, frame);
            if (tile == ActionsGrid) PlaceActionCrosses(frame);
        }
    }

    private void PaintHomeFrame(string key, Grid frame)
    {
        var face = (Border)frame.Children[0];
        bool chosen = key == _homeChosen;
        face.BorderThickness = new Thickness(chosen ? 2 : 1);
        face.SetResourceReference(Border.BorderBrushProperty, chosen ? "Accent" : "Fg3");
    }

    private Grid MakeHomeFrame(string key)
    {
        // dimmed a little: what is under it is a picture now, its buttons don't work
        var face = new Border { Background = new SolidColorBrush(Color.FromArgb(0x38, 0, 0, 0)) };
        face.SetResourceReference(Border.CornerRadiusProperty, "TileRadius");
        var frame = new Grid { Children = { face }, Cursor = Cursors.SizeAll, Tag = key };
        if (HomeTileName(key).Own && key != "ActionsGrid")   // there every button has a cross of its own
        {
            bool tiny = IsButton(key) || IsMini(key);
            var off = HomeCross(tiny ? 18 : 22, L.T("Убрать"), () => RemoveFromHome(key));
            off.HorizontalAlignment = HorizontalAlignment.Right; off.VerticalAlignment = VerticalAlignment.Top;
            off.Margin = tiny ? new Thickness(0, 3, 3, 0) : new Thickness(0, 6, 6, 0);
            frame.Children.Add(off);
        }
        if (KindOnHome(key) == HomeBoard.Kind.Tile) frame.Children.Add(HomeGrip(key));

        frame.MouseLeftButtonDown += (_, e) =>
        {
            if (HomeTileOf(key) is not { } tile) return;
            e.Handled = true;
            _homeHeld = key;
            _homeMoved = false;
            _homePress = e.GetPosition(HomeTiles);
            _homeGrab = (Point)(_homePress - HomeTiles.SlotOf(tile).TopLeft);
            frame.CaptureMouse();   // the island sees that something inside took the mouse, and stays where it is
        };
        frame.MouseMove += (_, e) => { if (_homeHeld == key && frame.IsMouseCaptured) CarryTile(e.GetPosition(HomeTiles)); };
        frame.MouseLeftButtonUp += (_, e) =>
        {
            if (_homeHeld != key) return;
            e.Handled = true;
            bool moved = _homeMoved;
            LetGoOfTile();
            if (moved) return;
            _homeChosen = _homeChosen == key ? "" : key;
            RenderHomeBar();
            PlaceHomeFrames();
            ShowHomeChoice();
        };
        frame.LostMouseCapture += (_, e) => { if (e.OriginalSource == frame) LetGoOfTile(); };
        return frame;
    }

    /// <summary>
    /// The tile follows the cursor and lands on the cells it is over; those it comes upon give way, the others stay where they are.
    /// Every step is reckoned from Home as it was when the tile was taken up: what gave way goes back once the tile has gone on.
    /// </summary>
    private void CarryTile(Point at)
    {
        if (_homeHeld.Length == 0 || HomeTileOf(_homeHeld) is not { } held) return;
        if (!_homeMoved)
        {
            if ((at - _homePress).Length < 5) return;
            _homeMoved = true;
            RememberHome();
            _homeWas = _homeBoard;
            _homeRowsWere = HomeTiles.RowsNow();
            HomeTiles.Held = held;
            held.RenderTransform = _homeFollow;
            Panel.SetZIndex(held, 10);
            foreach (var other in _homeFrames.Values) other.Opacity = 0.3;   // the one in the hand is over them, not under their shade
            if (_homeFrames.TryGetValue(_homeHeld, out var f)) { f.RenderTransform = _homeFollow; f.Opacity = 1; Panel.SetZIndex(f, 10); }
            PlaceHomeFrames();
        }
        var (band, row) = _homeRowsWere(at.Y - _homeGrab.Y);
        var to = KindOnHome(_homeHeld) == HomeBoard.Kind.Tile ? _homeWas.Move(_homeHeld, band, (int)Math.Round((at.X - _homeGrab.X) / (HomeGrid.Cell + HomeGrid.Gap)), row) : _homeWas.MoveAcross(_homeHeld, band, row);
        if (!SamePlaces(to, _homeBoard) || !to.Order().SequenceEqual(_homeBoard.Order()))
        {
            ShowBoard(to);
            HomeTiles.UpdateLayout();
            PlaceHomeFrames();
            Remeasure();
        }
        var slot = HomeTiles.SlotOf(held);
        _homeFollow.X = at.X - _homeGrab.X - slot.X;
        _homeFollow.Y = at.Y - _homeGrab.Y - slot.Y;

        // near the edge of a Home that scrolls: it moves on
        double y = at.Y - HomeScroll.TranslatePoint(new Point(), HomeTiles).Y;
        if (HomeScroll.Over > 0 && y > HomeScroll.ActualHeight - 26) HomeScroll.Show(0, at.Y + 60);
        else if (HomeScroll.Over > 0 && y < 26) HomeScroll.Show(at.Y - 60, at.Y);
    }

    private void LetGoOfTile()
    {
        if (_homeHeld.Length == 0) return;
        var held = HomeTileOf(_homeHeld);
        _homeFrames.TryGetValue(_homeHeld, out var frame);
        _homeHeld = "";
        HomeTiles.Held = null;
        if (held != null) Panel.SetZIndex(held, 0);
        foreach (var other in _homeFrames.Values) other.Opacity = 1;
        if (frame != null) { Panel.SetZIndex(frame, 0); if (frame.IsMouseCaptured) frame.ReleaseMouseCapture(); }
        if (!_homeMoved) return;
        _homeMoved = false;
        // it glides home from the hand
        var home = new TranslateTransform(_homeFollow.X, _homeFollow.Y);
        _homeFollow.X = _homeFollow.Y = 0;
        if (held != null) held.RenderTransform = home;
        if (frame != null) frame.RenderTransform = home;
        System.Windows.Media.Animation.DoubleAnimation Back() => new(0, TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 200)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
        home.BeginAnimation(TranslateTransform.XProperty, Back());
        home.BeginAnimation(TranslateTransform.YProperty, Back());
        ShowBoard(_homeBoard.Tidy());   // a row it has left empty closes up
        KeepHome();
        if (!_homeEditing) return;
        RenderHomeBar();
        Dispatcher.BeginInvoke(PlaceHomeFrames, DispatcherPriority.Loaded);
    }

    // ---------------------------------------------------------------- another size, by the corner

    /// <summary>From how many cells to how many a tile can be taken.</summary>
    private static (int Cols, int Rows, int MostCols, int MostRows) HomeRange(string key) => key switch
    {
        "HomeMusic" => (4, 1, 8, 1), "HomeWeather" => (2, 1, 8, 1),
        _ when IsButton(key) || IsMini(key) => (1, 1, 4, 3),
        _ when FreeWidgets.Contains(key[2..]) => (1, 1, 8, 8),
        _ => HomeKinds.First(k => TileKey(k.Id) == key).Shapes.Contains('S') ? (2, 2, 8, 8) : (4, 2, 8, 8),
    };

    /// <summary>The corner that makes a tile larger and smaller, cell by cell; meanwhile it says how large it is.</summary>
    private Grid HomeGrip(string key)
    {
        var arc = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 15,3 A 12,12 0 0 1 3,15"), StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 2, 2) };
        arc.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Fg");
        var grip = new Grid { Width = 26, Height = 26, Background = Brushes.Transparent, Cursor = Cursors.SizeNWSE, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Children = { arc }, ToolTip = L.T("Потяните, чтобы изменить размер") };
        System.Windows.Automation.AutomationProperties.SetName(grip, L.T("Размер") + ": " + HomeTileName(key).Name);
        Border? says = null;
        Vector off = default;
        HomeBoard was = new();
        grip.MouseLeftButtonDown += (_, e) =>
        {
            if (HomeTileOf(key) is not { } tile) return;
            e.Handled = true;
            was = _homeBoard;
            off = HomeTiles.SlotOf(tile).BottomRight - e.GetPosition(HomeTiles);
            RememberHome();
            grip.CaptureMouse();
        };
        grip.MouseMove += (_, e) => { if (grip.IsMouseCaptured) SizeTo(e.GetPosition(HomeTiles) + off); };
        grip.MouseLeftButtonUp += (_, e) => { e.Handled = true; grip.ReleaseMouseCapture(); };
        grip.LostMouseCapture += (_, _) =>
        {
            if (says != null) { ((Grid)grip.Parent).Children.Remove(says); says = null; }
            if (SamePlaces(was, _homeBoard)) { _homeUndo.TryPop(out _); return; }
            ShowBoard(_homeBoard.Tidy());
            KeepHome();
            RenderHomeBar();
            Dispatcher.BeginInvoke(PlaceHomeFrames, DispatcherPriority.Loaded);
        };
        return grip;

        void SizeTo(Point corner)
        {
            if (was.Find(key) is not { } at) return;
            var slot = HomeTiles.PlaceOf(at.Band, at.Tile);
            var (least, low, most, high) = HomeRange(key);
            int Cells(double length, double one, int from, int to) => Math.Clamp((int)Math.Round((length + HomeGrid.Gap) / (one + HomeGrid.Gap)), from, to);
            int cols = Cells(corner.X - slot.X, HomeGrid.Cell, least, Math.Min(most, HomeBoard.Columns - at.Tile.Col)), rows = Cells(corner.Y - slot.Y, HomeGrid.Row, low, high);
            if (_homeBoard.Find(key) is { } now && (now.Tile.Cols, now.Tile.Rows) == (cols, rows)) return;
            ShowBoard((cols, rows) == (at.Tile.Cols, at.Tile.Rows) ? was : was.Resize(key, cols, rows));
            HomeTiles.UpdateLayout();
            PlaceHomeFrames();
            Remeasure();
            if (says == null)
            {
                says = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 0, 0, 0)), CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 3, 9, 4), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Child = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White } };
                ((Grid)grip.Parent).Children.Add(says);
            }
            ((TextBlock)says.Child).Text = $"{cols} × {rows}";
        }
    }
}
