#if DEBUG   // a look at the widgets of games and manga: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; shelves": the widgets of games and manga on Home and on the desktop, in every shape, with made-up titles: what they show, what a click does, the search in one.</summary>
public partial class MainWindow
{
    private async Task OwnShelvesAsync(string folder, Action<string, bool> check)
    {
        FillShelves(folder, 26, 18);
        var g0 = Games.Games[0]; g0.Note = "Второй страж, не хватает факелов"; g0.Last = DateTime.Now.AddHours(-3);
        foreach (var m in Mangas.Titles.Take(9)) m.Link = "https://read.example/" + m.Id;
        var home = Path.Combine(folder, "busy-data");
        var kept = _settings.HomeWidgets;
        _settings.HomeWidgets = []; _settings.HomePlaces.Clear(); _settings.HomeMinis.Clear(); _settings.HomeButtons.Clear(); _settings.TileOrder.Remove(HomeKey);
        _settings.HomeActions = _settings.HomeApps = _settings.HomeMusic = _settings.HomeWeather = false;
        _settings.FunWidgets.Clear();
        _pinnedOpen = true;
        TabHome.IsChecked = true; Expand();
        FrameworkElement Tile(string id) => _homeWidgets[id].Tile;
        static void Click(UIElement e) { foreach (var what in new[] { MouseLeftButtonDownEvent, MouseLeftButtonUpEvent }) e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what }); }
        List<StackPanel> CoversOf(string id) => FindAll<StackPanel>(Tile(id)).Where(p => p.Cursor == Cursors.Hand && System.Windows.Automation.AutomationProperties.GetName(p).Length > 0).ToList();
        bool Inside(FrameworkElement tile, IEnumerable<FrameworkElement> all) { var room = new Rect(-0.5, -0.5, tile.ActualWidth + 1, tile.ActualHeight + 1); return all.All(e => room.Contains(e.TransformToAncestor(tile).TransformBounds(new Rect(e.RenderSize)))); }

        // ---- in any room
        foreach (var id in FunShelves) _settings.HomeWidgets[id] = "M";
        BuildHome();
        await Task.Delay(700);
        foreach (var (cols, rows) in new[] { (4, 2), (8, 2), (8, 3), (2, 2), (4, 4), (8, 1), (3, 5), (6, 4) })
        {
            _homeBoard = new HomeBoard();
            _settings.HomePlaces.Clear(); BuildHome();
            foreach (var id in FunShelves) _homeBoard = _homeBoard.Resize("w:" + id, cols, rows);
            KeepHome(); BuildHome();
            await Task.Delay(650);
            Snap(folder, $"shelves-{cols}x{rows}");
            var games = CoversOf("gameshelf"); var manga = CoversOf("mangashelf");
            check($"{cols} × {rows}: {games.Count} games, {manga.Count} titles, the covers {games[0].ActualWidth:0} px wide, all of them inside", games.Count > 0 && manga.Count > 0 && Inside(Tile("gameshelf"), games) && Inside(Tile("mangashelf"), manga));
        }

        // ---- what a click does: the card, or the game itself
        _settings.HomePlaces.Clear(); BuildHome();
        await Task.Delay(400);
        var first = FunTitles("gameshelf")[0];
        check($"the last played stands first ({first.Name})", first.Name == g0.Name || Games.Games.First(g => g.Id == first.Id).Last >= g0.Last);
        Click(CoversOf("gameshelf")[0]);
        await Task.Delay(500);
        check($"a click opens the game's card, the island stays open ({_funView})", _mode == Mode.Expanded && TabFun.IsChecked == true && GamesOpen && _funView == first.Id);
        TabHome.IsChecked = true;
        await Task.Delay(300);
        Click(CoversOf("mangashelf")[0]);
        await Task.Delay(400);
        check("of manga too", TabFun.IsChecked == true && !GamesOpen && Mangas.Titles.Any(m => m.Id == _funView));
        GoFun("widget:mangashelf");
        await Task.Delay(500);
        Snap(folder, "shelves-setup-manga");
        OpenFun("games", "widget:gameshelf");
        KeepFun("gameshelf", w => { w.Show = "picked"; w.Picked = [Games.Games[5].Id, Games.Games[2].Id]; });
        RenderFun();
        await Task.Delay(500);
        Snap(folder, "shelves-setup");
        TabHome.IsChecked = true;
        await Task.Delay(1500);
        check($"picked by hand: those, in that order ({string.Join(", ", CoversOf("gameshelf").Select(c => c.ToolTip))})", CoversOf("gameshelf").Select(c => (string)c.ToolTip).SequenceEqual([Games.Games[5].Name, Games.Games[2].Name]));
        KeepFun("gameshelf", w => { w.Show = "last"; w.Click = "start"; w.Under = "time"; });
        KeepFun("mangashelf", w => { w.Show = "fresh"; w.Under = "time"; });
        TickHome();
        await Task.Delay(500);
        Snap(folder, "shelves-time");
        int hides = 0;
        _startAsked = _ => hides++;
        Click(CoversOf("gameshelf")[0]);
        check("told to, a click starts the game", hides == 1);
        _startAsked = null;

        // ---- the time in games: a row opens the card, its sign starts the game
        _settings.HomeWidgets.Clear(); _settings.HomePlaces.Clear();
        _settings.HomeWidgets["games"] = "L"; _settings.HomeWidgets["manga"] = "L"; BuildHome();
        await Task.Delay(900);
        Snap(folder, "shelves-old");
        var row = FindAll<DockPanel>(Tile("games")).First(b => b.ToolTip as string == GameRows()[0].Name);
        Click(row);
        await Task.Delay(400);
        check("a click on a game's row opens its card, the island doesn't fold", _mode == Mode.Expanded && TabFun.IsChecked == true && _funView == GameRows()[0].Id);
        List<Game> GameRows() => [.. Games.Games.Where(g => g.Last != null && !g.Ignored).OrderByDescending(g => g.Last)];

        // ---- the search in the manga widget
        var net = new MadeUpNet((url, body) => url.Contains("/pic/") ? MadeUpCover(url[^1] + 20) : url.Contains("/api/graphql") ? """
            { "data": { "mangas": [
                { "id": "2", "malId": "2", "name": "Lantern Keeper", "russian": "Хранитель фонаря", "synonyms": [], "kind": "manga", "status": "ongoing", "chapters": 0, "airedOn": { "year": 2019 }, "poster": { "mainUrl": "https://example.org/pic/1" } },
                { "id": "3", "malId": "3", "name": "Lantern Street", "russian": "Улица фонарей", "synonyms": [], "kind": "manhwa", "status": "released", "chapters": 84, "airedOn": { "year": 2015 }, "poster": { "mainUrl": "https://example.org/pic/2" } } ] } }
            """ : 503);
        _mangaSources?.Dispose();
        _mangaSources = new MangaSources(net);
        TabHome.IsChecked = true;
        await Task.Delay(400);
        var tile = Tile("manga");
        FrameworkElement Named(string name) => FindAll<FrameworkElement>(tile).First(e => System.Windows.Automation.AutomationProperties.GetName(e).StartsWith(name));
        Click(Named(L.T("Найти мангу")));
        await Task.Delay(300);
        var field = FindAll<TextBox>(tile).First();
        check($"the search takes the keyboard ({field.IsKeyboardFocusWithin})", field.IsVisible);
        field.Text = "фонар";
        field.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(field)!, Environment.TickCount, Key.Enter) { RoutedEvent = PreviewKeyDownEvent });
        for (int i = 0; i < 60 && FindAll<TextBlock>(tile).All(t => t.Text != "Улица фонарей"); i++) await Task.Delay(50);
        await Task.Delay(500);
        Snap(folder, "shelves-search");
        check("found in the widget itself", FindAll<TextBlock>(tile).Any(t => t.Text == "Улица фонарей" && t.IsVisible));
        int was = Mangas.Titles.Count;
        Click(Named(L.T("Поставить на полку")));
        await Task.Delay(500);
        check($"…and put on the shelf from there ({Mangas.Titles[^1].Name}, {Mangas.Titles[0].Name})", Mangas.Titles.Count == was + 1 && Mangas.Titles.Any(m => m is { Name: "Хранитель фонаря", State: "reading" }));
        await Task.Delay(300);
        Snap(folder, "shelves-added");
        var shown = FindAll<TextBlock>(tile).Where(t => t.IsVisible && Mangas.Titles.Any(m => m.Name == t.Text)).Select(t => t.Text).ToList();
        check($"the search closes by itself, the titles are back, the new one first ({string.Join(", ", shown.Take(3))})", FindAll<TextBox>(tile).All(t => !t.IsVisible) && shown.Count > 0 && shown[0] == "Хранитель фонаря");
        net.Asked.Clear();
        Click(Named(L.T("Обновить всё")));
        await Task.Delay(150);
        check($"«Обновить всё» asks about them, from Home ({_mangaGoes.Of} titles)", _mangaStop != null && _mangaGoes.Of > 5);
        TickHome();
        await Task.Delay(100);
        Snap(folder, "shelves-checking");
        Click(Named(L.T("Обновить всё")));
        for (int i = 0; i < 60 && _mangaStop != null; i++) await Task.Delay(50);
        check("another click stops it", _mangaStop == null && TabHome.IsChecked == true);

        // ---- on the desktop
        var sheet = new WrapPanel { Width = 1500 };
        foreach (var kind in FunShelves)
            foreach (var shape in "SMTLWG".Select(FromLetter))
            {
                var (view, content, wash, build) = ShapedView(kind, shape);
                var (w, h) = SizeOf(shape);
                (view.Width, view.Height) = (w, h);
                view.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "WFg");
                _buildSize = LayoutOf(build); _buildShape = build; _buildAccent = null;
                BuildWidget(kind, content, wash)();
                sheet.Children.Add(new Border { Width = w, Height = h, Margin = new Thickness(8), CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2C)), Child = view, VerticalAlignment = VerticalAlignment.Top });
            }
        ShowOnSheet(sheet, new SolidColorBrush(Color.FromRgb(0x46, 0x5A, 0x78)), Path.Combine(folder, "shelves-desktop.png"));

        // as it was
        _games = new GameShelf(Path.Combine(home, "none.json")); _mangas = new MangaShelf(Path.Combine(home, "none2.json"));
        _mangaSources.Dispose(); _mangaSources = null;
        _settings.FunWidgets.Clear(); _settings.HomeWidgets = kept; _settings.HomePlaces.Clear(); _settings.HomeActions = _settings.HomeApps = true; _settings.FunPart = "games"; _funView = "";
        BuildHome();
    }
}
#endif
