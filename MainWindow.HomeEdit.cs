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
/// Settings. Every tile gets a frame: drag it to another place, press it for its sizes (or its buttons), the cross takes
/// it away; the bar on top adds what isn't there yet. Everything is kept at once; "Done", Esc or folding the island ends it.
/// </summary>
public partial class MainWindow
{
    private bool _homeEditing, _homeAdding;
    /// <summary>The tile whose options the bar shows: its key in the order, "" for none.</summary>
    private string _homeChosen = "";
    private readonly Dictionary<UIElement, Grid> _homeFrames = [];

    // the tile in the hand: where it was taken, whether it has moved, where the cursor was when it last changed places
    private FrameworkElement? _homeHeld;
    private Point _homeGrab, _homePress, _homeSwapped;
    private bool _homeMoved;
    private readonly TranslateTransform _homeFollow = new();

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
    private static (string Name, bool Own) HomeTileName(string key) => key switch
    {
        "ActionsGrid" => (L.T("Быстрые действия"), true),
        "HomeMusic" => (L.T("Музыка"), true),
        "HomeWeather" => (L.T("Погода"), true),
        "HomeApps" => (L.T("Приложения и сайты"), true),
        "HomeMissed" => (L.T("Уведомления"), false),
        "ClaudePlanTile" => (L.T("План Claude Code"), false),
        _ when IsButton(key) => (AllActions.FirstOrDefault(a => ButtonKey(a.Id) == key).Label ?? key, true),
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
        top.Children.Add(Text(L.T("Перетащите блок на другое место. Нажмите на него — там размер и настройка.")));
        rows.Children.Add(top);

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
                    var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeShape", Content = ShapeName(c), IsChecked = FromLetter(c) == w.Shape, Margin = new Thickness(0, 0, 4, 0) };
                    char shape = c;
                    chip.Click += (_, _) => ReshapeHome(id, shape);
                    sizes.Children.Add(chip);
                }
                line.Children.Add(sizes);
            }
            else if (IsButton(_homeChosen) && _settings.HomeButtons.TryGetValue(_homeChosen[2..], out var look))
            {
                string action = _homeChosen[2..];
                var looks = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var (kind, label) in new[] { ("icon", L.T("Значок")), ("wide", L.T("С названием")) })
                {
                    var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeShape", Content = label, IsChecked = look == kind || kind == "icon" && look != "wide", Margin = new Thickness(0, 0, 4, 0) };
                    string to = kind;
                    chip.Click += (_, _) => { _settings.HomeButtons[action] = to; HomeChanged(ButtonKey(action)); };
                    looks.Children.Add(chip);
                }
                if (_settings.HomeButtons.Count > 1) looks.Children.Add(Do("GhostPill", L.T("Собрать все кнопки в блок"), GatherActions));
                line.Children.Add(looks);
            }
            else if (_homeChosen == "ActionsGrid")
            {
                var looks = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                foreach (var (round, label) in new[] { (false, L.T("Есть крупные")), (true, L.T("Все круглые")) })
                {
                    var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "HomeShape", Content = label, IsChecked = _settings.ActionsRound == round, Margin = new Thickness(0, 0, 4, 0) };
                    bool to = round;
                    chip.Click += (_, _) => { _settings.ActionsRound = to; HomeChanged("ActionsGrid"); };
                    looks.Children.Add(chip);
                }
                looks.Children.Add(Do("GhostPill", L.T("Разделить на отдельные кнопки"), SplitActions));
                line.Children.Add(looks);
            }
            else if (!own) line.Children.Add(Text(L.T("Появляется сам, когда есть что показать.")));
            else line.Children.Add(new FrameworkElement());
            rows.Children.Add(line);

            if (_homeChosen == "ActionsGrid")
            {
                var chosen = _settings.Actions.Where(a => AllActions.Any(x => x.Id == a)).Distinct().ToList();
                var strip = ReorderStrip(chosen.Concat(AllActions.Select(a => a.Id).Where(a => !chosen.Contains(a))).Select(a => new StripItem(a, AllActions.First(x => x.Id == a).Label, chosen.Contains(a))), state =>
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

    private static readonly string GButtons = L.T("Кнопки");
    private static string[] HomeGroups => [GMain, GDo, GPc, GTools, GButtons, GCalm];   // (not kept: the names of the groups are made after it)
    /// <summary>The group of the list "+ Add" that is shown.</summary>
    private string _homeGroup = GMain;

    /// <summary>What isn't on Home yet: the blocks that are off, the widgets, and the quick actions as buttons of their own.</summary>
    private IEnumerable<(string Key, string Glyph, string Group)> HomeOffers()
    {
        if (!_settings.HomeActions) yield return ("ActionsGrid", "\uE945", GMain);
        if (!_settings.HomeMusic) yield return ("HomeMusic", "\uE8D6", GMain);
        if (!_settings.HomeWeather) yield return ("HomeWeather", "\uE706", GMain);
        if (!_settings.HomeApps) yield return ("HomeApps", "\uE71D", GMain);
        var offered = OfferedWidgets.ToDictionary(k => k.Id);
        foreach (var (id, _, _) in HomeKinds)
            if (!_homeWidgets.ContainsKey(id) && offered.TryGetValue(id, out var kind)) yield return (TileKey(id), kind.Icon, kind.Group);
        foreach (var (id, glyph, _) in AllActions)
            if (!_settings.HomeButtons.ContainsKey(id)) yield return (ButtonKey(id), glyph, GButtons);
    }

    // ---------------------------------------------------------------- adding, taking away, another size

    private void AddToHome(string key)
    {
        switch (key)
        {
            case "ActionsGrid": _settings.HomeActions = true; if (_settings.Actions.Count == 0) _settings.Actions = ["region", "full", "ocr"]; break;
            case "HomeMusic": _settings.HomeMusic = true; break;
            case "HomeWeather": _settings.HomeWeather = true; break;
            case "HomeApps": _settings.HomeApps = true; break;
            case var _ when IsButton(key): _settings.HomeButtons[key[2..]] = WideActions.Contains(key[2..]) ? "wide" : "icon"; break;
            default: _settings.HomeWidgets[key[2..]] = HomeKinds.First(k => TileKey(k.Id) == key).Shapes[..1]; break;
        }
        HomeChanged(key);
    }

    private void RemoveFromHome(string key)
    {
        switch (key)
        {
            case "ActionsGrid": _settings.HomeActions = false; break;
            case "HomeMusic": _settings.HomeMusic = false; break;
            case "HomeWeather": _settings.HomeWeather = false; break;
            case "HomeApps": _settings.HomeApps = false; break;
            case var _ when IsButton(key): _settings.HomeButtons.Remove(key[2..]); break;
            default: _settings.HomeWidgets.Remove(key[2..]); break;
        }
        HomeChanged("");
    }

    private void ReshapeHome(string id, char shape)
    {
        _settings.HomeWidgets[id] = shape.ToString();
        HomeChanged(TileKey(id));
    }

    private void HomeChanged(string chosen)
    {
        _homeChosen = chosen;
        BuildHome();
        KeepHomeOrder();
        RenderHomeBar();
        ShowHomeChoice();
        if (_homeEditing) Dispatcher.BeginInvoke(PlaceHomeFrames, DispatcherPriority.Loaded);   // a block that keeps its size (one button less) doesn't lay the tiles out again
    }

    /// <summary>The bar grew or the tiles moved: the chosen one is brought back into view.</summary>
    private void ShowHomeChoice() => Dispatcher.BeginInvoke(() =>
    {
        if (_homeChosen.Length == 0 || HomeTiles.Children.OfType<UIElement>().FirstOrDefault(t => TileReorder.KeyOf(t) == _homeChosen) is not { } tile) return;
        var slot = HomeTiles.SlotOf(tile);
        HomeScroll.Show(slot.Top, slot.Bottom);
    }, DispatcherPriority.Loaded);

    // ---------------------------------------------------------------- the frames

    /// <summary>A frame over every tile that is shown, where the tile stands (it slides and is carried with it).</summary>
    private void PlaceHomeFrames()
    {
        if (!_homeEditing) return;
        var shown = HomeTiles.Children.OfType<FrameworkElement>().Where(t => t.Visibility == Visibility.Visible).ToList();
        foreach (var gone in _homeFrames.Keys.Where(t => !shown.Contains(t)).ToList()) { HomeFrames.Children.Remove(_homeFrames[gone]); _homeFrames.Remove(gone); }
        foreach (var tile in shown)
        {
            if (!_homeFrames.TryGetValue(tile, out var frame)) { frame = _homeFrames[tile] = MakeHomeFrame(tile); HomeFrames.Children.Add(frame); }
            var slot = HomeTiles.SlotOf(tile);
            frame.Width = slot.Width; frame.Height = slot.Height;
            Canvas.SetLeft(frame, slot.X); Canvas.SetTop(frame, slot.Y);
            frame.RenderTransform = tile.RenderTransform;
            PaintHomeFrame(tile, frame);
            if (tile == ActionsGrid) PlaceActionCrosses(frame);
        }
    }

    private void PaintHomeFrame(FrameworkElement tile, Grid frame)
    {
        var face = (Border)frame.Children[0];
        bool chosen = TileReorder.KeyOf(tile) == _homeChosen;
        face.BorderThickness = new Thickness(chosen ? 2 : 1);
        face.SetResourceReference(Border.BorderBrushProperty, chosen ? "Accent" : "Fg3");
    }

    private Grid MakeHomeFrame(FrameworkElement tile)
    {
        string key = TileReorder.KeyOf(tile);
        // dimmed a little: what is under it is a picture now, its buttons don't work
        var face = new Border { Background = new SolidColorBrush(Color.FromArgb(0x38, 0, 0, 0)) };
        face.SetResourceReference(Border.CornerRadiusProperty, "TileRadius");
        var frame = new Grid { Children = { face }, Cursor = Cursors.SizeAll, Tag = key };
        if (HomeTileName(key).Own && key != "ActionsGrid")   // there every button has a cross of its own
        {
            bool tiny = IsButton(key);
            var off = HomeCross(tiny ? 18 : 22, L.T("Убрать"), () => RemoveFromHome(key));
            off.HorizontalAlignment = HorizontalAlignment.Right; off.VerticalAlignment = VerticalAlignment.Top;
            off.Margin = tiny ? new Thickness(0, 3, 3, 0) : new Thickness(0, 6, 6, 0);
            frame.Children.Add(off);
        }

        frame.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _homeHeld = tile;
            _homeMoved = false;
            _homePress = e.GetPosition(HomeTiles);
            _homeGrab = (Point)(_homePress - HomeTiles.SlotOf(tile).TopLeft);
            _homeSwapped = new Point(double.NaN, double.NaN);
            frame.CaptureMouse();   // the island sees that something inside took the mouse, and stays where it is
        };
        frame.MouseMove += (_, e) => { if (_homeHeld == tile && frame.IsMouseCaptured) CarryTile(e.GetPosition(HomeTiles)); };
        frame.MouseLeftButtonUp += (_, e) =>
        {
            if (_homeHeld != tile) return;
            e.Handled = true;
            bool moved = _homeMoved;
            LetGoOfTile();
            if (moved) { KeepHomeOrder(); return; }
            _homeChosen = _homeChosen == key ? "" : key;
            RenderHomeBar();
            PlaceHomeFrames();
            ShowHomeChoice();
        };
        frame.LostMouseCapture += (_, _) => LetGoOfTile();
        return frame;
    }

    /// <summary>The tile follows the cursor; over another one it takes its place, the rest make room.</summary>
    private void CarryTile(Point at)
    {
        if (_homeHeld is not { } held) return;
        if (!_homeMoved)
        {
            if ((at - _homePress).Length < 5) return;
            _homeMoved = true;
            HomeTiles.Held = held;
            held.RenderTransform = _homeFollow;
            Panel.SetZIndex(held, 10);
            foreach (var other in _homeFrames.Values) other.Opacity = 0.3;   // the one in the hand is over them, not under their shade
            if (_homeFrames.TryGetValue(held, out var f)) { f.RenderTransform = _homeFollow; f.Opacity = 1; Panel.SetZIndex(f, 10); }
        }
        // a big one and a small one would change places back and forth under a still hand: it has to go on a little first
        bool goneOn = double.IsNaN(_homeSwapped.X) || (at - _homeSwapped).Length > 18;
        if (goneOn)
        {
            var tiles = HomeTiles.Children.OfType<FrameworkElement>().Where(t => t != held && t.Visibility == Visibility.Visible).ToList();
            var over = tiles.FirstOrDefault(t => HomeTiles.SlotOf(t).Contains(at));
            int now = HomeTiles.Children.IndexOf(held);
            int to = over != null ? HomeTiles.Children.IndexOf(over)
                   : tiles.Count > 0 && at.Y > tiles.Max(t => HomeTiles.SlotOf(t).Bottom) ? HomeTiles.Children.Count - 1 : now;   // below them all: last
            if (to != now)
            {
                HomeTiles.Children.RemoveAt(now);
                HomeTiles.Children.Insert(to, held);
                HomeTiles.UpdateLayout();
                _homeSwapped = at;
                Remeasure();
            }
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
        if (_homeHeld is not { } held) return;
        _homeHeld = null;
        HomeTiles.Held = null;
        Panel.SetZIndex(held, 0);
        foreach (var other in _homeFrames.Values) other.Opacity = 1;
        if (_homeFrames.TryGetValue(held, out var frame)) { Panel.SetZIndex(frame, 0); if (frame.IsMouseCaptured) frame.ReleaseMouseCapture(); }
        if (!_homeMoved) return;
        // it glides home from the hand
        var home = new TranslateTransform(_homeFollow.X, _homeFollow.Y);
        _homeFollow.X = _homeFollow.Y = 0;
        held.RenderTransform = home;
        if (frame != null) frame.RenderTransform = home;
        System.Windows.Media.Animation.DoubleAnimation Back() => new(0, TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 200)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
        home.BeginAnimation(TranslateTransform.XProperty, Back());
        home.BeginAnimation(TranslateTransform.YProperty, Back());
    }
}
