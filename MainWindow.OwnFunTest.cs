#if DEBUG   // a look at games and manga: not in the release build
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; fun": the shelves of games and manga with made-up titles, their cards, the search with made-up answers, and what is counted. Nothing of the real ones is read or asked.</summary>
public partial class MainWindow
{
    /// <summary>An internet of our own: what is said to each address.</summary>
    private sealed class MadeUpNet(Func<string, string, object> say) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];
        /// <summary>How long each answer takes, ms.</summary>
        public Func<string, int> Wait { get; init; } = _ => 30;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop)
        {
            var url = Uri.UnescapeDataString(ask.RequestUri!.ToString());
            Asked.Add(url);
            var body = ask.Content == null ? "" : await ask.Content.ReadAsStringAsync(stop);
            await Task.Delay(Wait(url), stop);
            var said = say(url, body);
            if (said is byte[] picture) { var c = new ByteArrayContent(picture); c.Headers.ContentType = new("image/png"); return new(HttpStatusCode.OK) { Content = c }; }
            return new(said is int code ? (HttpStatusCode)code : HttpStatusCode.OK) { Content = new StringContent(said as string ?? "") };
        }
    }

    /// <summary>A cover nobody has drawn: a sky, a sun or a tower, a title's bar.</summary>
    private static byte[] MadeUpCover(int n)
    {
        var v = new DrawingVisual();
        var rnd = new Random(n * 7 + 3);
        double hue = rnd.Next(360);
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(ColorTools.FromHsv(hue, 0.55, 0.85), ColorTools.FromHsv((hue + 60) % 360, 0.7, 0.25), 90), null, new Rect(0, 0, 300, 420));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xF0, 0xD0)), null, new Point(80 + rnd.Next(140), 110 + rnd.Next(40)), 46, 46);
            for (int i = 0; i < 9; i++) { double h = 60 + rnd.Next(170); dc.DrawRectangle(new SolidColorBrush(ColorTools.FromHsv((hue + 40) % 360, 0.6, 0.12 + 0.02 * i)), null, new Rect(i * 34 - 4, 420 - h, 30, h)); }
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0x10, 0x10, 0x14)), null, new Rect(24, 340, 190, 16));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0x10, 0x10, 0x14)), null, new Rect(24, 364, 120, 12));
        }
        var b = new RenderTargetBitmap(300, 420, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(b) } };
        using var s = new MemoryStream();
        png.Save(s);
        return s.ToArray();
    }

    private async Task OwnFunAsync(string folder, Action<string, bool> check)
    {
        var home = Path.Combine(folder, "fun-data");
        Directory.CreateDirectory(home);
        CoverArt.Folder = Path.Combine(home, "covers");
        string Cover(int n) { var f = Path.Combine(home, $"cover{n}.png"); File.WriteAllBytes(f, MadeUpCover(n)); return f; }
        var today = DateTime.Today;
        void Press(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Button ButtonOf(DependencyObject at, string words) => FindAll<Button>(at).First(b => b.IsVisible && (b.Content as string == words || (b.Content as TextBlock)?.Text.Contains(words) == true || b.ToolTip as string == words));
        void Click(UIElement e) => e.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        async Task Shot(string name, int wait = 650) { await Task.Delay(wait); Snap(folder, name); }

        // ================================================================ games
        _games = new GameShelf(Path.Combine(home, "games.json"));
        _mangas = new MangaShelf(Path.Combine(home, "manga.json"));
        _settings.FunPart = "games"; _funView = ""; _settings.TrackGames = true; _settings.GamesWhileOpen = false; _settings.GameSummary = true; _settings.GamesFromSteam = false;
        _pinnedOpen = true;
        TabFun.IsChecked = true; Expand();
        await Shot("fun-games-empty", 1100);
        check("the tab stands among the others and opens empty, with a way to add something", PageTabs.Contains(TabFun) && FunPage.IsVisible && FindAll<Button>(FunPage).Any(b => b.IsVisible && b.Content as string == L.T("Добавить игры")));

        (string Name, string Shop, string State, int Before, int LastDays, bool Loved, int Cover)[] made =
        [
            ("Пепельный рыцарь", "steam", "playing", 2040, 0, true, 1), ("Станция «Заря»", "epic", "playing", 310, 1, false, 2), ("Долина ветров 2", "steam", "finished", 5400, 6, true, 3), ("Косынка подземелий", "", "playing", 95, 2, false, -1),
            ("Орбитальный трамвай", "gog", "dropped", 180, 40, false, 4), ("Последний маяк", "steam", "planned", 0, -1, false, 5), ("Сердце пустоши: издание с очень длинным названием", "xbox", "finished", 1210, 120, false, -1), ("Тихий порт", "epic", "planned", 0, -1, true, 6),
            ("Гонки по крышам", "steam", "", 45, 400, false, 7), ("Ферма на Луне", "steam", "playing", 3300, 9, false, 8), ("Кузнец", "", "planned", 0, -1, false, -1), ("Архив снов", "gog", "finished", 760, 700, false, 9), ("Ночной экспресс", "riot", "", 12000, 3, false, 10), ("Семь дорог", "steam", "dropped", 30, 900, false, 11),
        ];
        foreach (var m in made)
        {
            var g = new Game { Name = m.Name, Shop = m.Shop, ShopId = m.Name.GetHashCode().ToString(), State = m.State, Before = m.Before, Loved = m.Loved, Cover = m.Cover > 0 ? Cover(m.Cover) : "", Folder = @"C:\Games\" + m.Name, Launch = m.State == "planned" ? "" : @"C:\Games\x.exe", Last = m.LastDays < 0 ? null : DateTime.Now.AddDays(-m.LastDays), Added = today.AddDays(-20) };
            _games.Games.Add(g);
            var rnd = new Random(m.Name.Length);
            if (m.LastDays is >= 0 and < 10) for (int d = m.LastDays; d < 14; d += 1 + rnd.Next(3)) { int s = 900 + rnd.Next(9000); g.Days[GameShelf.KeyOf(today.AddDays(-d))] = s; g.Sessions.Add(new GameSession { Start = today.AddDays(-d).AddHours(20).AddMinutes(rnd.Next(50)), Seconds = s }); }
        }
        RenderFun();
        await Shot("fun-games");
        check($"a shelf of covers, six in a row ({FindAll<Image>(FunPage).Count(i => i.Source != null)} pictures there)", _onShelf.Count == made.Length);
        // a long shelf: as after taking all of Steam
        var many = Enumerable.Range(0, 400).Select(i => new Game { Name = "Игра номер " + i, Shop = "steam", Before = 60 + i, Last = today.AddDays(-30 - i), Cover = _games.Games[i % 3 == 0 ? 0 : 1].Cover }).ToList();
        _games.Games.AddRange(many);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        RenderFun();
        FunPage.UpdateLayout();
        long took = watch.ElapsedMilliseconds;
        check($"a shelf of {_games.Games.Count} is there in {took} ms, {_onShelf.Count} covers of it at first", took < 600 && _onShelf.Count == RackNow.First);
        _games.Games.RemoveAll(many.Contains);
        RenderFun();
        var filters = FindAll<RadioButton>(_shelfHost!).ToList();
        filters[2].IsChecked = true;
        await Task.Delay(400);
        check($"a filter leaves its own ({_funFilter["games"]})", _funFilter["games"] == "planned" && _onShelf.Count == 3);
        _funFilter["games"] = ""; _funSearch!.Text = "порт";
        await Task.Delay(300);
        check("the search too", _onShelf.Count == 1);
        _funSearch.Clear();
        await Task.Delay(200);

        // ---- the card of one
        var one = _games.Games[0];
        Click(_onShelf[one.Id].View);
        await Shot("fun-game-card", 900);
        check("a cover opens its card", _funView == one.Id && FindAll<TextBox>(FunPage).Any(t => t.Text == one.Name));
        Button StateOf(string id) => FindAll<Button>(FunPage).First(b => b.IsVisible && b.Tag as string == id);
        Press(StateOf("finished"));
        check("finished today, by a click on a state", one.State == "finished" && one.Finished?.Date == today);
        Press(StateOf("finished"));
        check("…and not, by another", one.State == "" && one.Finished == null);
        Press(StateOf("playing"));
        Click(FindAll<TextBlock>(FunPage).Where(t => t.Text == "\uE734").ElementAt(7));
        check($"eight stars out of ten ({one.Score})", one.Score == 8);
        FindAll<TextBox>(FunPage).First(t => t.AcceptsReturn).Text = "Второй страж, не хватает факелов";
        FindAll<TextBox>(FunPage).First(t => t.Width == 62).Text = "40,5";
        int slip = one.Sessions.Count;
        GoFun("");
        check($"what was typed is kept as the card is left ({one.Note}, {one.Before} min before)", one.Note.StartsWith("Второй") && one.Before == 2430);
        GoFun(one.Id);
        await Task.Delay(300);
        long whole = one.Total(); int first = one.Sessions[0].Seconds;
        Press(FindAll<Button>(FunPage).First(b => (b.ToolTip as string)?.StartsWith(L.T("Не считать этот сеанс")) == true));
        check("a session that was none goes with its time", one.Sessions.Count == slip - 1 && one.Total() == whole - first);
        GoFun("setup"); await Shot("fun-games-setup");
        GoFun("add"); await Shot("fun-games-add", 1500);
        var planned = FindAll<TextBox>(_funBody).First();
        planned.Text = "Песни дюн";
        Press(ButtonOf(_funBody, L.T("В планы")));
        check("one to play some day, by its name", _games.Games[0] is { Name: "Песни дюн", State: "planned" });
        GoFun("");

        // ================================================================ the time
        var play = _games.Games.First(g => g.Name == "Последний маяк");
        play.Folder = @"D:\Games\Lighthouse";
        _gameExe = @"D:\Games\Lighthouse\bin\game.exe";   // (what is told apart by it: is its program still there)
        check("a program of its folder is the game, whatever shop it is from", _games.ByProgram(@"D:\Games\Lighthouse\bin\game.exe") == play);
        int before = _games.On(today);
        var now = DateTime.Now;
        _gamesByTest = true;
        for (int i = 0; i < 1500; i++) GameSecond(now.AddSeconds(i - 1500), 1, (play, 4242));
        check($"twenty five minutes of it: counted, and the planned one is being played ({play.State}, {play.Counted()} s)", play.State == "playing" && play.Counted() == 1500 && _games.On(today) + _games.On(today.AddDays(-1)) >= before + 1500 - 1);
        RenderFun();
        await Shot("fun-games-now");
        SetMode(Mode.Compact); _pinnedOpen = false;
        await Task.Delay(500);
        GameSecond(now, 1, null);   // its program is there no more
        await Task.Delay(700);
        check($"it is over: a session, and a notice of how long it was ({ToastTitle.Text} / {ToastText.Text}; {_mode}, hidden {_hidden}, a side one {_sideToast?.IsVisible == true})", play.Sessions.Count == 1 && Clock.Now == null && _mode == Mode.Toast && ToastTitle.Text.Contains("25"));
        _gamesByTest = false;
        Snap(folder, "fun-game-over");
        _toastAction?.Invoke();
        await Task.Delay(700);
        check("a click on it opens the game's card", _funView == play.Id && FunPage.IsVisible);
        _pinnedOpen = true;
        GoFun("");
        // the die
        bool chosen = false;
        Press_Die();
        for (int i = 0; i < 40 && !chosen; i++) { await Task.Delay(50); chosen = _funView.Length > 0; }
        check("the die chooses one of those planned or begun", chosen && _games.Games.First(g => g.Id == _funView).State is "planned" or "playing");
        GoFun("");
        void Press_Die() => RollForOne();

        // ================================================================ manga
        const string dex = "801513ba-a712-498c-8f57-cae55b38cc92";
        var net = new MadeUpNet((url, body) =>
        {
            if (url.Contains("/pic/")) return MadeUpCover(url[^1] + 20);
            if (url.Contains("/api/graphql")) return """
                { "data": { "mangas": [
                    { "id": "2", "malId": "2", "name": "Lantern Keeper", "russian": "Хранитель фонаря", "synonyms": [], "kind": "manga", "status": "ongoing", "chapters": 0, "airedOn": { "year": 2019 }, "poster": { "mainUrl": "https://example.org/pic/1" } },
                    { "id": "3", "malId": "3", "name": "Lantern Street", "russian": "Улица фонарей", "synonyms": [], "kind": "manhwa", "status": "released", "chapters": 84, "airedOn": { "year": 2015 }, "poster": { "mainUrl": "https://example.org/pic/2" } },
                    { "id": "4", "malId": "4", "name": "The Lantern and the Sea", "russian": "Фонарь и море", "synonyms": [], "kind": "light_novel", "status": "ongoing", "chapters": 0, "airedOn": { "year": 2021 }, "poster": { "mainUrl": "https://example.org/pic/3" } } ] } }
                """;
            if (url.Contains("mangadex.org/manga?")) return $$"""{ "data": [ { "id": "{{dex}}", "attributes": { "title": { "en": "Lantern Keeper" }, "altTitles": [], "originalLanguage": "ja", "status": "ongoing", "year": 2019, "links": { "mal": "2", "mu": "njeqwry" } }, "relationships": [] } ] }""";
            if (url.Contains("/feed")) return $$"""{ "data": [ { "id": "c", "attributes": { "chapter": "{{(url.Contains("]=ru") ? "47" : "51")}}", "readableAt": "{{DateTime.UtcNow.AddDays(-2):yyyy-MM-ddTHH:mm:ssZ}}" }, "relationships": [ { "type": "scanlation_group", "attributes": { "name": "Тихий перевод" } } ] } ] }""";
            if (url.Contains("mangaupdates.com/v1/series/51239621230")) return """{ "latest_chapter": 52, "completed": false, "url": "https://www.mangaupdates.com/series/njeqwry" }""";
            if (url.Contains("read.example")) return "<a>Глава 49</a><a>Глава 48</a>";
            return url.Contains("anilist") ? 503 : """{ "data": [], "results": [] }""";
        });
        _mangaSources = new MangaSources(net);
        _settings.MangaLanguages = ["ru", "en"];
        GoFunPart("manga");
        await Shot("fun-manga-empty");
        check("the other half: empty, and nobody was asked yet", FunPage.IsVisible && !GamesOpen && net.Asked.Count == 0);
        void GoFunPart(string id) => _funParts!.Children.OfType<RadioButton>().First(c => (string)c.Tag == id).IsChecked = true;

        GoFun("add");
        await Task.Delay(300);
        var field = FindAll<TextBox>(_funBody).First();
        field.Text = "фонарь";
        await Task.Delay(400);
        check("typing asks nobody", net.Asked.Count == 0);
        Press(ButtonOf(_funBody, L.T("Найти")));
        for (int i = 0; i < 60 && FindAll<Button>(_funBody).Count(b => b.Content as string == L.T("Читаю")) == 0; i++) await Task.Delay(50);
        await Shot("fun-manga-find", 900);
        check($"found in several catalogues at once, one that is silent is named ({net.Asked.Count} requests)", FindAll<Button>(_funBody).Count(b => b.Content as string == L.T("Читаю")) == 3 && FindAll<TextBlock>(_funBody).Any(t => t.Text.Contains("AniList") && t.Text.Contains(L.T("Не ответили: {0}.")[..11])));
        // folded and opened again in the middle of it: what was found is still there
        _pinnedOpen = false; SetMode(Mode.Compact);
        await Task.Delay(500);
        _pinnedOpen = true; Expand();
        await Task.Delay(600);
        check("folded and open again: what was found is still there", FindAll<Button>(_funBody).Count(b => b.Content as string == L.T("Читаю")) == 3 && FindAll<TextBox>(_funBody).First().Text == "фонарь");
        Press(FindAll<Button>(_funBody).First(b => b.Content as string == L.T("Читаю")));
        await Task.Delay(500);
        var title = _mangas.Titles.Single();
        check($"on the shelf by a click: {title.Name}, {title.State}, its cover brought", title is { Name: "Хранитель фонаря", State: "reading" } && title.Cover.Length > 0 && File.Exists(title.Cover));

        // more of them, made up
        (string Name, string Kind, string Stage, string State, double Read, int Chapters, double Newest, bool Star, bool Heart, int Cover)[] shelf =
        [
            ("Тысяча ступеней", "manhwa", "ongoing", "reading", 118, 0, 121, true, false, 31), ("Повар при дворе дракона", "manhwa", "ongoing", "reading", 45, 0, 45, false, true, 32), ("Письма с севера", "manga", "finished", "finished", 64, 64, 64, false, true, 33),
            ("Монета и меч", "manhua", "ongoing", "reading", 210.5, 0, 214, false, false, 34), ("Дом у третьей реки", "novel", "finished", "planned", 0, 32, 0, false, false, 35), ("Старый город", "manga", "paused", "dropped", 12, 0, 40, false, false, 36), ("Синий автобус", "manga", "ongoing", "planned", 0, 0, 18, true, false, -1),
        ];
        foreach (var s in shelf) _mangas.Titles.Add(new Manga { Name = s.Name, Kind = s.Kind, Stage = s.Stage, State = s.State, Read = s.Read, Chapters = s.Chapters, Starred = s.Star, Loved = s.Heart, Cover = s.Cover > 0 ? Cover(s.Cover) : "", News = s.Newest > 0 ? [new MangaNews { Source = "MangaUpdates", Chapter = s.Newest }] : [], Added = today.AddDays(-30), Checked = null, Looked = DateTime.Now, Ids = new() { ["dex"] = "-", ["mu"] = "-", ["lib"] = "-", ["rlib"] = "-" } });
        _mangas.SetRead(title, 44, DateTime.Now);
        title.Link = "https://read.example/lantern";
        GoFun("");
        await Task.Delay(300);
        net.Asked.Clear();
        CheckAllManga();
        for (int i = 0; i < 100 && _mangaStop != null; i++) await Task.Delay(50);
        await Shot("fun-manga");
        check($"checked in several places: {title.Newest} is the newest, {title.Fresh} not read yet ({string.Join(", ", title.News.Select(n => $"{n.Source} {n.Language} {n.Chapter}"))})", title.Newest == 52 && title.Fresh == 8 && title.News.Count == 4);
        check("those that no catalogue knows were not asked about again", !net.Asked.Any(u => u.Contains("title=") && u.Contains("Монета")));
        GoFun(title.Id);
        await Shot("fun-manga-card", 900);
        Press(ButtonOf(_funBody, L.T("Прочитана ещё глава")));
        await Task.Delay(250);
        check($"one more is read ({title.Read}, {title.Fresh} left)", title.Read == 45 && title.Fresh == 7);
        Press(ButtonOf(_funBody, L.F("Прочитано всё, до {0}", "52")));
        await Task.Delay(250);
        check("all of them are", title.Read == 52 && title.Fresh == 0);
        GoFun("setup"); await Shot("fun-manga-setup");
        GoFun("");

        // ---- the widgets of both, in their shapes, and the small parts
        _games.Games.First(g => g.Name == "Станция «Заря»").Days[GameShelf.KeyOf(today)] = 4000;
        var sheet = new WrapPanel { Width = 1000 };
        foreach (var kind in new[] { "games", "manga" })
            foreach (var shape in new[] { WidgetSize.Small, WidgetSize.Medium, WidgetSize.Large })
            {
                var (view, content, wash, build) = ShapedView(kind, shape);
                var (w, h) = SizeOf(shape);
                (view.Width, view.Height) = (w, h);
                view.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "WFg");
                _buildSize = LayoutOf(build); _buildShape = build; _buildAccent = null;
                BuildWidget(kind, content, wash)();
                sheet.Children.Add(new Border { Width = w, Height = h, Margin = new Thickness(10), CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2C)), Child = view, VerticalAlignment = VerticalAlignment.Top });
            }
        foreach (var id in new[] { "game", "manga" })
            foreach (var (look, size, alone) in new[] { ("value", 22.0, false), ("icon", 22, false), ("value", 36, true), ("icon", 36, true) })
                if (MakeMini(new MiniPart { Id = id, Look = look }, size, alone) is { } mini) sheet.Children.Add(new Border { Margin = new Thickness(10), Padding = new Thickness(6), Background = Brushes.Black, CornerRadius = new CornerRadius(22), Child = mini.View, VerticalAlignment = VerticalAlignment.Top });
        ShowOnSheet(sheet, new SolidColorBrush(Color.FromRgb(0x46, 0x5A, 0x78)), Path.Combine(folder, "fun-widgets.png"));
        _settings.HomeWidgets.Clear();
        _settings.HomeWidgets["games"] = "M"; _settings.HomeWidgets["manga"] = "M"; _settings.HomeActions = false;
        BuildHome();
        TabHome.IsChecked = true;
        await Shot("fun-home", 1200);
        check("both stand on Home", _homeWidgets.ContainsKey("games") && _homeWidgets.ContainsKey("manga"));
        double read = title.Read;
        Press(FindAll<Button>(_homeWidgets["manga"].Tile).First());
        check($"«+1» on the widget: one more chapter is read ({read} → {_mangas.Titles.Max(m => m.Last)?.ToString("HH:mm")})", _mangas.Titles.Any(m => m.Last is { } l && DateTime.Now - l < TimeSpan.FromSeconds(5)));
        OpenHomeWidget("manga");
        await Task.Delay(500);
        check("a click on it opens its half of the tab", TabFun.IsChecked == true && !GamesOpen && _funView == "");
        _settings.HomeWidgets.Clear(); _settings.HomeActions = true;
        BuildHome();

        // ---- both at a glance on a light island
        _games = new GameShelf(Path.Combine(home, "none.json")); _mangas = new MangaShelf(Path.Combine(home, "none2.json"));
        _mangaSources.Dispose(); _mangaSources = null; _gameClock = null; _lastFront = ("", null);
        _settings.FunPart = "games"; _funView = "";
        TabHome.IsChecked = true;
        await Task.Delay(300);
    }
}
#endif
