#if DEBUG   // the second film: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// The scenes of the second film, about what came in own.6, own.7 and own.8 (<see cref="OwnFilmAsync"/> says how a scene is filmed). The
/// games and the titles are made up, their covers are drawn by .github/film/covers.py (FILM_COVERS: where they lie).
/// </summary>
public partial class MainWindow
{
    private static readonly string FilmCovers = Environment.GetEnvironmentVariable("FILM_COVERS") ?? "";

    /// <returns>false: there is no such scene</returns>
    private async Task<bool> FilmNews(string scene)
    {
        switch (scene)
        {
            case "fun": await FilmFun(); break;
            case "stats": await FilmStats(); break;
            case "share": await FilmShare(); break;
            case "manga": await FilmManga(); break;
            case "menu": await FilmMenu(); break;
            case "notice": await FilmNotice(); break;
            case "board": await FilmBoard(); break;
            case "power": await FilmPower(); break;
            case "themes": await FilmThemes(); break;
            case "noted": await FilmNoted(); break;
            case "colour": await FilmColour(); break;
            case "pace": await FilmPace(); break;
            case "capture": await FilmCapture(); break;
            case "finish": await FilmFinish(); break;
            default: return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- the stage: menus, pictures held up, the wheel of a page

    /// <summary>A picture held up in front of the stage: its middle in points of the frame (1920×1080), how large and how turned.</summary>
    private sealed class Prop(ImageSource what, double wide)
    {
        public ImageSource What => what;
        public readonly Glide X = new(960), Y = new(1500), Size = new(1), Turn = new(0), Seen = new(1);
        public double Wide => wide;
        public double High => wide * what.Height / what.Width;
        public double Round = 26, Rim;
        public IEnumerable<Glide> All => [X, Y, Size, Turn, Seen];
        public void To(double x, double y, double size, double turn, double seconds) { X.To(x, seconds); Y.To(y, seconds); Size.To(size, seconds); Turn.To(turn, seconds); }
    }

    private readonly List<Prop> _props = [];
    private readonly Glide _flash = new(0), _veil = new(0);
    private Color _veilInk = Color.FromRgb(24, 12, 58);

    private void DrawProps()
    {
        if (_props.Count == 0 && _flash.Now <= 0.005 && _veil.Now <= 0.005) return;
        var all = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(all, BitmapScalingMode.HighQuality);
        using (var dc = all.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(FilmReel.K, FilmReel.K));
            if (_veil.Now > 0.005) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(_veil.Now * 255), _veilInk.R, _veilInk.G, _veilInk.B)), null, new Rect(0, 0, 1920, 1080));   // what is behind steps back
            foreach (var p in _props)
            {
                double w = p.Wide * p.Size.Now, h = p.High * p.Size.Now, r = p.Round * p.Size.Now;
                if (p.Seen.Now <= 0.01) continue;
                dc.PushOpacity(p.Seen.Now);
                dc.PushTransform(new RotateTransform(p.Turn.Now, p.X.Now, p.Y.Now));
                var at = new Rect(p.X.Now - w / 2, p.Y.Now - h / 2, w, h);
                for (int i = 9; i > 0; i--) dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(9, 10, 4, 30)), null, new Rect(at.X - i * 3, at.Y - i * 3 + 12, at.Width + i * 6, at.Height + i * 6), r + i * 3, r + i * 3);
                if (p.Rim > 0) dc.DrawRoundedRectangle(Brushes.White, null, new Rect(at.X - p.Rim, at.Y - p.Rim, at.Width + 2 * p.Rim, at.Height + 2 * p.Rim), r + p.Rim, r + p.Rim);
                dc.PushClip(new RectangleGeometry(at, r, r));
                dc.DrawImage(p.What, at);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
            if (_flash.Now > 0.005) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(_flash.Now * 255), 255, 255, 255)), null, new Rect(0, 0, 1920, 1080));
            dc.Pop();
        }
        _reel!.Draw(all, Matrix.Identity);
    }

    /// <summary>The menus that are open: each is a window of its own.</summary>
    private IEnumerable<(Visual Menu, Point At)> FilmMenus() =>
        PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).OfType<FrameworkElement>()
            .Where(r => r.GetType().Name == "PopupRoot" && r.IsVisible && FindAll<ContextMenu>(r).Any(m => m.IsOpen))
            .Select(r => ((Visual)r, Root.PointFromScreen(r.PointToScreen(new Point())))).ToList();

    /// <summary>A page is turned to this height, as with the wheel but evenly.</summary>
    private Glide? _pageAt;
    private ScrollViewer? _pageOf;

    private void TurnPageTo(ScrollViewer page, double to, double seconds)
    {
        _pageOf = page;
        _pageAt = new Glide(page.VerticalOffset);
        _pageAt.To(to, seconds);
    }

    private void StepProps(double dt)
    {
        foreach (var g in _props.SelectMany(p => p.All).Append(_flash).Append(_veil)) g.Step(dt);
        if (_pageAt is not { } at || _pageOf is not { } page) return;
        at.Step(dt);
        page.ScrollToVerticalOffset(at.Now);
        if (at.Left <= 0) (_pageAt, _pageOf) = (null, null);
    }

    /// <summary>Straight there, with the button held or not.</summary>
    private void HandStraight(Point to, double seconds) { Hand(to, seconds); _handBend = 0; }

    /// <summary>A click that is seen and heard, and nothing is pressed.</summary>
    private void SeemTap()
    {
        _clickedAt = FilmClock.Now;
        Heard("click");
    }

    /// <summary>What the film's music puts a sound to: a click, a letter typed, a photograph.</summary>
    private void Heard(string what) => Log.Write($"film: {what} at {_reel!.Frames / (double)FilmReel.Fps:0.00}");

    /// <summary>A sound of the program's own, for the film.</summary>
    private void KeepSound(string kind) =>
        File.WriteAllBytes(Path.Combine(_filmFolder, kind + ".f32"), System.Runtime.InteropServices.MemoryMarshal.AsBytes(Signals.Samples(SoundOf(kind)).AsSpan()).ToArray());

    private void Hold(bool down)
    {
        if (down) SeemTap();
        PressMouse(down);
    }

    private async Task RightTap(double after = 0.12)
    {
        SeemTap();
        mouse_event(0x0008, 0, 0, 0, IntPtr.Zero); mouse_event(0x0010, 0, 0, 0, IntPtr.Zero);
        await Roll(after);
    }

    /// <summary>The camera on the shelf: a wider page than Home, the words still to the left of it.</summary>
    private void CameraOnShelf(double seconds = 0.9) => Camera(1.5, -34, -246, seconds);

    // ---------------------------------------------------------------- what stands on the shelves

    private void FilmShelves()
    {
        var home = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "atoll-film-shelves")).FullName;
        CoverArt.Folder = Path.Combine(home, "covers");
        foreach (var f in new[] { "games.json", "manga.json" }) File.Delete(Path.Combine(home, f));
        _games = new GameShelf(Path.Combine(home, "games.json"));
        _mangas = new MangaShelf(Path.Combine(home, "manga.json"));
        string Cover(string id) => Path.Combine(FilmCovers, id + ".jpg");
        var today = DateTime.Today;
        // name, state, hours before the island counted, how many days ago it was played last (-1: never), how often (one day in so many), how long, since when
        (string Name, string State, int Before, int Last, int Every, double Hours, int Since, bool Loved, int Score)[] games =
        [
            ("Пепельный рыцарь", "playing", 34, 0, 3, 2.1, 330, true, 0), ("Орбитальный трамвай", "playing", 0, 1, 3, 1.4, 60, false, 0), ("Гонки по крышам", "playing", 6, 2, 4, 0.9, 130, false, 7),
            ("Ферма на Луне", "playing", 12, 3, 4, 1.7, 210, true, 8), ("Кузнец", "", 0, 5, 9, 0.8, 40, false, 0), ("Последний маяк", "finished", 9, 19, 2, 1.8, 74, true, 10), ("Тихий порт", "finished", 21, 96, 2, 2.3, 200, false, 8),
            ("Ночной экспресс", "finished", 14, 214, 2, 2.6, 330, false, 9), ("Архив снов", "planned", 0, -1, 0, 0, 0, false, 0), ("Станция «Заря»", "planned", 0, -1, 0, 0, 0, false, 0),
            ("Сад камней", "dropped", 3, 260, 12, 0.7, 300, false, 5), ("Город под куполом", "planned", 0, -1, 0, 0, 0, false, 0),
        ];
        string[] art = ["g01", "g02", "g04", "g05", "g09", "g03", "g07", "g10", "g08", "g06", "g11", "g12"];
        for (int i = 0; i < games.Length; i++)
        {
            var m = games[i];
            var g = new Game { Name = m.Name, State = m.State, Before = m.Before * 60, Loved = m.Loved, Score = m.Score, Cover = Cover(art[i]), Exe = m.State == "planned" ? "" : $@"C:\demo\g{i}.exe", Launch = m.State == "planned" ? "" : $@"C:\demo\g{i}.exe",
                Last = m.Last < 0 ? null : today.AddDays(-m.Last).AddHours(17.4 - i % 3), Added = today.AddDays(-300 + i), Finished = m.State == "finished" ? today.AddDays(-m.Last) : null };
            var rnd = new Random(100 + i);
            for (int d = m.Since; m.Every > 0 && d >= m.Last; d--)
            {
                if (d != m.Last && rnd.Next(m.Every) != 0) continue;
                int s = (int)(3600 * m.Hours * (0.45 + 1.1 * rnd.NextDouble()));
                g.Days[GameShelf.KeyOf(today.AddDays(-d))] = s;
                g.Sessions.Insert(0, new GameSession { Start = today.AddDays(-d).AddHours(d == 0 ? 15 : 20), Seconds = s });
            }
            _games.Games.Add(g);
        }
        _games.Games[0].Note = "Второй страж моста, не хватает факелов";

        (string Name, string Kind, string State, double Read, int Newest, int Coming, bool Star, bool Heart)[] titles =
        [
            ("Хранитель фонаря", "manga", "reading", 50, 50, 58, false, false), ("Повар при дворе дракона", "manga", "reading", 79, 79, 85, true, false), ("Тысяча ступеней", "manhwa", "reading", 118, 118, 121, false, false),
            ("Рыбак и луна", "manga", "reading", 175, 175, 183, false, false), ("Старый город", "manhua", "reading", 69, 69, 70, false, false), ("Письма с севера", "manga", "finished", 136, 136, 136, false, true),
            ("Дом у третьей реки", "manga", "reading", 25, 25, 25, false, false), ("Монета и меч", "manhwa", "planned", 0, 171, 171, false, false), ("Синий автобус", "manga", "planned", 0, 38, 38, true, false),
            ("Башня", "manhwa", "reading", 155, 155, 156, false, true), ("Песня о долгой зиме", "novel", "dropped", 40, 190, 190, false, false), ("Соль", "manga", "finished", 145, 145, 145, false, false),
        ];
        string[] pictures = ["m01", "m03", "m02", "m04", "m12", "m05", "m07", "m06", "m08", "m10", "m09", "m11"];
        var coming = new Dictionary<string, int>();
        for (int i = 0; i < titles.Length; i++)
        {
            var t = titles[i];
            string number = (51239621000 + i).ToString();
            coming[number] = t.Coming;
            _mangas.Titles.Add(new Manga
            {
                Name = t.Name, Kind = t.Kind, Stage = t.State == "finished" ? "finished" : "ongoing", State = t.State, Read = t.Read, Starred = t.Star, Loved = t.Heart, Cover = Cover(pictures[i]), Score = i % 3 == 0 ? 9 : 0,
                Ids = new() { ["dex"] = "-", ["lib"] = "-", ["mu"] = number }, News = [new MangaNews { Source = "MangaUpdates", Chapter = t.Newest }],
                Added = today.AddDays(-90 + i), Last = t.Read > 0 ? today.AddDays(-i).AddHours(11) : null, Checked = today.AddDays(-1).AddHours(21), Looked = DateTime.Now.AddDays(3),
            });
        }
        // the answers of the sites are made up as well: how many chapters there are now
        _mangaSources = new MangaSources(new MadeUpNet((url, _) => url.Contains("/v1/series/") && coming.TryGetValue(url[(url.LastIndexOf('/') + 1)..], out int n)
            ? $$"""{ "latest_chapter": {{n}}, "completed": false, "status": "", "url": "" }""" : """{ "data": [], "results": [] }""") { Wait = url => 240 + url[^1] % 7 * 60 });
        _settings.TrackGames = true; _settings.GameSummary = false; _settings.GamesFromSteam = false;
        _settings.ShelfLook.Clear(); _settings.ShelfOrder.Clear(); _settings.MangaLanguages = ["ru", "en"]; _settings.MangaOff.Clear();
        _funFilter["games"] = _funFilter["manga"] = ""; _funView = "";
    }

    /// <summary>The tab as it is when the scene begins, seen before: its covers are read by then.</summary>
    private async Task FunOpen(string half, string view = "")
    {
        _settings.FunPart = half; _funView = view;
        TabFun.IsChecked = true;
        _pinnedOpen = true; Expand();
        RenderFun();
        await Wait(1.6);
    }

    private FrameworkElement OnFunShelf(string name) => _onShelf[_games!.Games.Find(g => g.Name == name)?.Id ?? _mangas!.Titles.Find(m => m.Name == name)!.Id].View;

    // ---------------------------------------------------------------- the scenes

    /// <summary>The capsule comes; a click opens the new tab: the games on their shelf, the die, a game's card.</summary>
    private async Task FilmFun()
    {
        FilmShelves();
        await FunOpen("games");
        GoFun(_games!.Games[0].Id); await Wait(0.8);
        GoFun(""); await Wait(0.8);
        _pinnedOpen = false; SetMode(Mode.Compact);
        await Wait(1.5);
        Island.BeginAnimation(OpacityProperty, null);
        Island.Opacity = 0;
        Camera(4.1, -16, seconds: 0);
        await Until(0.4);
        Emerge();
        Camera(3.6, -14, seconds: 2.4);
        await Until(1.5);
        PlaceNow(new Point(262, 112));
        Hand(new Point(66, 62), 0.9);
        await Until(2.8);
        Hand(new Point(24, 28), 0.5);
        await Until(3.3);
        CameraOnShelf(0.8);
        await Until(3.6);
        await Tap();
        _pinnedOpen = true;
        await Until(4.5);
        Hand(StagePoint(OnFunShelf("Орбитальный трамвай"), 0.5, 0.45), 0.5);
        await Until(5.15);
        Hand(StagePoint(OnFunShelf("Ферма на Луне"), 0.5, 0.45), 0.55);
        await Until(5.8);
        Hand(StagePoint(_funDie!), 0.55);
        await Until(6.5);
        SeemTap();
        _funDie!.Roll(() => GoFun(_games!.Games[0].Id));   // (the real one lands on any of them)
        await Until(8);
        Hand(StagePoint(FindAll<TextBlock>(_funBody).Where(t => t.IsVisible && t.Text is "\uE734" or "\uE735" && t.FontSize < 22).ElementAt(8)), 0.6);
        await Until(8.8);
        await Tap(0.1);
        await Until(9.7);
        Hand(StagePoint(_funBack!), 0.6);
        await Until(10.4);
        await Tap(0.2);
        Hand(StagePoint(_funStats!), 0.6);
        await Until(12 + Over);
    }

    /// <summary>The statistics: a week, a month with what one day held, a year.</summary>
    private async Task FilmStats()
    {
        FilmShelves();
        await FunOpen("games", "stats");
        foreach (var span in new[] { "month", "year", "week" }) { _settings.GameSpan = span; RenderFun(); await Wait(0.4); }
        GoFun(""); await Wait(1);
        CameraOnShelf(0);
        PlaceNow(StagePoint(_funStats!));
        _handSeen.To(1, 0);
        await Until(0.35);
        await Tap(0.3);
        RadioButton Span(string id) => FindAll<RadioButton>(_funBody).First(r => r.GroupName == "GameSpan" && (string)r.Tag == id);
        Hand(StagePoint(Span("month")), 0.6);
        await Until(1.7);
        await Tap(0.35);
        StackBars Chart() => FindAll<StackBars>(_funBody).First();
        Hand(StagePoint(Chart(), 0.34, 0.6), 0.6);
        await Until(3);
        HandStraight(StagePoint(Chart(), 0.62, 0.5), 1);
        await Until(4.2);
        Hand(StagePoint(Span("year")), 0.6);
        await Until(4.9);
        await Tap(0.35);
        Hand(StagePoint(Chart(), 0.72, 0.55), 0.7);
        await Until(7.2 + Over);
    }

    /// <summary>The page the picture is made on, then what comes out of it.</summary>
    private async Task FilmShare()
    {
        FilmShelves();
        await FunOpen("games");
        _settings.Share = new() { Games = "all" };
        async Task Drawn() { for (int i = 0; i < 400 && _shared == null; i++) { Thread.Sleep(5); await Wait(0.05); } await Wait(0.4); }   // (.NET's own waiting stands still with the time)
        async Task<BitmapSource> Picture(Func<Task<ShareSheet?>> make, string shape, string ground, string head)
        {
            var going = make();
            while (!going.IsCompleted) { Thread.Sleep(5); await Wait(0.05); }
            var sheet = going.Result!;
            (sheet.Shape, sheet.Ground, sheet.Names, sheet.Lines, sheet.Scores) = (shape, ground, true, true, true);
            if (head.Length > 0) sheet.Heading = head;
            var drawing = SharePicture.DrawAsync(sheet);
            while (!drawing.IsCompleted) { Thread.Sleep(5); await Wait(0.05); }
            return drawing.Result;
        }
        var one = await Picture(() => OneSheet(_games!.Games[0].Id), "story", "", "");
        var loved = await Picture(() => MangaSheet("reading"), "square", "", "Что я читаю");
        var all = await Picture(() => GamesSheet("period"), "", "", "");
        _shared = null;
        GoFun("share");
        await Drawn();
        CameraOnShelf(0);
        PlaceNow(new Point(40, 560));
        _handSeen.To(1, 0);
        RadioButton Choice(string group, string id) => FindAll<RadioButton>(_funBody).First(r => r.GroupName == group && (string)r.Tag == id);
        await Until(0.2);
        Hand(StagePoint(Choice("ShareShape", "square")), 0.5);
        await Until(0.9);
        _shared = null;
        await Tap(0.1);
        Hand(StagePoint(Choice("ShareGround", "light")), 0.5);
        await Until(1.9);
        await Tap(0.1);
        Hand(StagePoint(ButtonWith(_funBody, L.T("Скопировать"))), 0.5);
        await Until(2.9);
        SeemTap();   // (the clipboard is the machine's)
        await Until(3);
        HandAway();
        _veil.To(0.5, 0.7);
        foreach (var (what, wide, x, y, turn, late) in new[] { (all, 450.0, 1322.0, 500.0, 1.5, 0.0), (loved, 470.0, 966.0, 650.0, -6.0, 0.12), (one, 352.0, 1672.0, 600.0, 6.5, 0.24) })
        {
            var p = new Prop(what, wide) { Round = 22 };
            p.X.To(1330, 0); p.Y.To(1560, 0); p.Turn.To(0, 0); p.Size.To(0.9, 0);
            _props.Add(p);
            await Until(3 + late);
            p.To(x, y, 1, turn, 0.75);
        }
        await Until(6 + Over);
    }

    private static Button ButtonWith(DependencyObject at, string words) => FindAll<Button>(at).First(b => b.IsVisible && (b.Content as string == words || (b.Content as TextBlock)?.Text == words));

    /// <summary>All of them asked about at once; then the ways of showing the shelf, on the beat.</summary>
    private async Task FilmManga()
    {
        FilmShelves();
        foreach (var rack in Racks) { _settings.ShelfLook["manga"] = rack.Id; await FunOpen("manga"); }
        _settings.ShelfLook.Clear();
        await FunOpen("manga");
        CameraOnShelf(0);
        PlaceNow(new Point(60, 520));
        _handSeen.To(1, 0);
        await Until(0.3);
        Hand(StagePoint(ButtonWith(_funBody, L.T("Проверить"))), 0.6);
        await Until(1.2);
        await Tap(0.1);
        Hand(new Point(20, 560), 0.8);
        await Until(4.6);
        Hand(StagePoint(_funLook!), 0.7);
        await Until(5.7);
        HandAway(0.3);
        double t = 6;
        foreach (var rack in new[] { "large", "small", "list", "pairs", "states" })
        {
            await Until(t);
            _settings.ShelfLook["manga"] = rack;
            _funLook!.Content = RackSign(rack, null);
            FillShelf();
            t += 0.6;
        }
        await Until(9.6 + Over);
    }

    /// <summary>The right button on a cover: a chapter is read.</summary>
    private async Task FilmMenu()
    {
        FilmShelves();
        foreach (var m in _mangas!.Titles) if (m.State == "reading") m.News = [new MangaNews { Source = "MangaUpdates", Chapter = m.Read + 3 + m.Name.Length % 6 }];
        await FunOpen("manga");
        CameraOnShelf(0);
        var cover = OnFunShelf("Повар при дворе дракона");
        PlaceNow(new Point(0, 470));
        _handSeen.To(1, 0);
        await Until(0.2);
        Hand(StagePoint(cover, 0.5, 0.42), 0.6);
        await Until(1);
        Camera(1.5, 118, -246, 0.9);   // the menu is as long as the page
        await RightTap(0.9);   // its rows come one after another
        MenuItem Row(string words) => FilmMenus().SelectMany(m => FindAll<MenuItem>(m.Menu)).First(i => (i.Header as TextBlock)?.Text == words);
        Point InMenu(FrameworkElement row) { var p = Root.PointFromScreen(row.PointToScreen(new Point(row.ActualWidth * 0.42, row.ActualHeight * 0.55))); return new Point(p.X - Root.ActualWidth / 2, p.Y + Top); }
        Hand(InMenu(Row(L.T("Прочитано"))), 0.55);
        await Until(2.75);
        Hand(InMenu(Row(L.F("Прочитана глава {0}", 80))), 0.5);
        await Until(3.45);
        Camera(1.5, -34, -246, 0.9);
        await Tap(0.3);
        Hand(new Point(120, 440), 0.7);
        await Until(4.8 + Over);
    }

    /// <summary>One notice for all of it, and the list in it.</summary>
    private async Task FilmNotice()
    {
        FilmShelves();
        var some = new[] { 0, 1, 4 }.Select(i => _mangas!.Titles[i]).ToList();
        int[] more = [2, 1, 1];
        for (int i = 0; i < some.Count; i++) some[i].News = [new MangaNews { Source = "MangaUpdates", Chapter = some[i].Read + more[i] }];
        await FunOpen("manga");
        _pinnedOpen = false; SetMode(Mode.Compact);
        Camera(3.2, -16, -70, 0);
        PlaceNow(new Point(170, 170));
        await Wait(1.2);
        KeepSound("manga");
        await Until(0.5);
        _settings.MangaNotify = true;
        TellOfManga([.. some.Select((m, i) => (m, more[i]))]);
        Camera(2.45, -30, -152, 1.1);
        await Until(1.6);
        Hand(new Point(40, 38), 0.6);
        await Until(2.4);
        await Tap(0.3);
        Hand(new Point(30, 118), 0.8);
        await Until(4.8 + Over);
    }

    /// <summary>Home laid out by hand: one tile is carried to another place, one is made larger by its corner.</summary>
    private async Task FilmBoard()
    {
        FilmShelves();
        foreach (var m in _mangas!.Titles) if (m.State == "reading") m.News = [new MangaNews { Source = "MangaUpdates", Chapter = m.Read + 1 + m.Name.Length % 5 }];
        _settings.HomeActions = _settings.HomeMusic = _settings.HomeWeather = _settings.HomeApps = false;
        _settings.HomeWidgets.Clear(); _settings.HomeMinis.Clear(); _settings.HomeButtons.Clear();
        foreach (var (id, shape) in new[] { ("gameshelf", "M"), ("weather", "M"), ("manga", "M"), ("notes", "M"), ("clock", "S") }) _settings.HomeWidgets[id] = shape;
        _settings.FunWidgets["gameshelf"] = new() { Show = "last", Under = "name" };
        _settings.HomePlaces = new()
        {
            ["w:manga"] = [0, 0, 6, 2], ["w:weather"] = [0, 2, 4, 2], ["w:notes"] = [4, 2, 4, 2], ["w:gameshelf"] = [0, 4, 4, 2], ["w:clock"] = [4, 4, 2, 2],
        };
        BuildHome();
        TabHome.IsChecked = true;
        _pinnedOpen = true; Expand();
        await Wait(1);
        EditHome(true); await Wait(0.8); EditHome(false); _pinnedOpen = true;
        await Wait(1.2);
        Camera(1.62, -34, -196, 0);
        PlaceNow(new Point(60, 460));
        _handSeen.To(1, 0);
        FrameworkElement Tile(string key) => HomeTiles.Children.OfType<FrameworkElement>().First(t => TileReorder.KeyOf(t) == key);
        Point InTiles(double col, double row) { var p = HomeTiles.TransformToAncestor(Root).Transform(new Point(col * (HomeGrid.Cell + HomeGrid.Gap), row * (HomeGrid.Row + HomeGrid.Gap))); return new Point(p.X - Root.ActualWidth / 2, p.Y + Top); }
        await Until(0.3);
        Hand(StagePoint(HomeEditButton), 0.6);
        await Until(1.1);
        await Tap(0.5);
        // carried to the free place at the top
        Hand(StagePoint(Tile("w:clock")), 0.55);
        await Until(2.4);
        Hold(true);
        await Roll(0.1);
        HandStraight(InTiles(7, 1), 1.15);
        await Until(4);
        Hold(false);
        await Roll(0.3);
        // larger, by its corner, over the place it has left
        var grip = HomeTiles.SlotOf(Tile("w:gameshelf"));
        Point Corner(double cols, double rows) => InTiles((grip.X + 0.01) / (HomeGrid.Cell + HomeGrid.Gap) + cols - 0.2, grip.Y / (HomeGrid.Row + HomeGrid.Gap) + rows - 0.2);
        Hand(Corner(4, 2), 0.55);
        await Until(5);
        Hold(true);
        await Roll(0.1);
        HandStraight(Corner(8, 2), 1.2);
        await Until(6.6);
        Hold(false);
        await Roll(0.3);
        Hand(StagePoint(HomeEditButton), 0.6);
        await Until(7.7);
        await Tap(0.1);
        _pinnedOpen = true;
        Hand(new Point(40, 500), 0.8);
        await Until(9);
        HandAway();
        await Until(9.6 + Over);
    }

    /// <summary>Circles beside the capsule that put the PC to sleep and switch it off. Only looked at: they do nothing here.</summary>
    private async Task FilmPower()
    {
        FilmShelves();
        foreach (var id in new[] { "lock", "sleep", "restart", "shutdown", "signout" })
        {
            int i = MiniKinds.FindIndex(k => k.Id == id);
            MiniKinds[i] = MiniKinds[i] with { Press = () => { } };
        }
        static MiniPart Part(string id, string back = "", string color = "", string look = "") => new() { Id = id, Back = back, Color = color, Look = look };
        CameraOnCapsule(0);
        PlaceNow(new Point(60, 200));
        await Wait(0.5);
        await Until(0.4);
        Camera(3.05, -18, seconds: 1.6);
        _settings.Parts = new MiniParts
        {
            Left = [Part("game", look: "icon"), Part("manga"), Part("signout", "#2BA6D6", "#FFFFFF"), Part("lock", "#6C6C74", "#FFFFFF")],
            Right = [Part("sleep", "#5E5CE6", "#FFFFFF"), Part("restart", "#F08A00", "#FFFFFF"), Part("shutdown", "#E0352B", "#FFFFFF"), Part("date", look: "leaf")],
        };
        BuildMinis();
        MiniView Circle(string id) => _sideMinis.First(m => m.Kind.Id == id).View;
        await Until(1.9);
        Hand(StagePoint(Circle("sleep")), 0.6);
        await Until(2.7);
        HandStraight(StagePoint(Circle("restart")), 0.4);
        await Until(3.2);
        HandStraight(StagePoint(Circle("shutdown")), 0.4);
        await Until(3.95);
        SeemTap();
        await Roll(0.25);
        _veilInk = Colors.Black;   // and it is off
        _veil.To(1, 0.32);
        HandAway(0.3);
        await Until(4.8 + Over);
    }

    /// <summary>The five looks on the open island, one a bar's half; then the new characters on the capsule.</summary>
    private async Task FilmThemes()
    {
        FilmShelves();
        _settings.HomeActions = true; _settings.HomeMusic = _settings.HomeWeather = true; _settings.HomeApps = false;
        _settings.HomeWidgets.Clear(); _settings.HomePlaces.Clear();
        _settings.HomeWidgets["gameshelf"] = "M"; _settings.HomeWidgets["calendar"] = "S"; _settings.HomeWidgets["clock"] = "S";
        BuildHome();
        PlaySong();
        TabHome.IsChecked = true;
        _pinnedOpen = true; Expand();
        await Wait(1);
        foreach (var look in GameLooks) { PutOnLook(look); await Wait(0.8); }   // what stands still in each is drawn by then
        PutOnLook(GameLooks[0]);
        CameraOnIsland(0);
        PlaceNow(new Point(0, 700));
        await Wait(1.5);
        for (int i = 1; i < GameLooks.Length; i++) { await Until(1.2 * i); PutOnLook(GameLooks[i]); }
        await Until(6);
        TakeLookOff();
        _demoMedia = null; UpdateMediaUi();
        _pinnedOpen = false; SetMode(Mode.Compact);
        Camera(4.7, -11, 0, 0.9);   // near: they are small
        double t = 6.8;
        foreach (var id in new[] { "rat", "hamster", "d20" })
        {
            await Until(t);
            UseCharacterHere(id);
            await Until(t + 0.15);
            Character.Cheer();
            t += 1.3;
        }
        await Until(10.8 + Over);
    }

    /// <summary>A note with boxes to tick; a new list, written on the spot, in a colour of its own.</summary>
    private async Task FilmNoted()
    {
        var today = DateTime.Today;
        _settings.Reminders.Clear();
        NotesStore.Notes.Clear();
        NotesStore.Notes.AddRange(
        [
            new Note { Text = "# Поездка\n☑ билеты\n☐ **паспорт** забрать до " + NoteText.DayText(today.AddDays(2).AddHours(18), true) + "\n☐ наличные", Created = today.AddHours(9), Color = "#64D2FF" },
            new Note { Text = "Идея: тёмная тема для сайта и плавные переходы", Created = today.AddDays(-1) },
        ]);
        NotesStore.Notes[0].Pinned = true;
        TabNotes.IsChecked = true;
        _pinnedOpen = true; Expand();
        RenderNotes();
        Camera(1.75, -32, -204, 0);
        PlaceNow(new Point(60, 470));
        _handSeen.To(1, 0);
        await Wait(1.5);
        Border Box(string uid) => Within(NotesList).OfType<NoteLines>().First(n => Within(n).OfType<Border>().Any(b => b.Uid == uid)) is var card ? Within(card).OfType<Border>().First(b => b.Uid == uid) : null!;
        await Until(0.2);
        Hand(StagePoint(Box("tick:2"), 0.3), 0.6);
        await Until(1);
        await Tap(0.25);
        Hand(StagePoint(Box("tick:3"), 0.3), 0.35);
        await Until(1.7);
        await Tap(0.25);
        Button Tool(string tip) => Within(NotesPage).OfType<Button>().First(b => b.IsVisible && b.ToolTip as string == tip);
        Hand(StagePoint(Tool(L.T("Новый список с галочками"))), 0.5);
        await Until(2.6);
        await Tap(0.3);
        void Type(string s) { foreach (var c in s) { _noteBox!.SelectedText = c.ToString(); _noteBox.CaretIndex = _noteBox.SelectionStart + 1; _noteBox.SelectionLength = 0; } }
        void Enter() => _noteBox!.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(_noteBox)!, 0, System.Windows.Input.Key.Enter) { RoutedEvent = PreviewKeyDownEvent });
        foreach (var word in new[] { "гирлянда", "мандарины" })
        {
            foreach (var c in word) { Type(c.ToString()); Heard("key"); await Roll(1 / 15.0); }
            if (word != "мандарины") { Enter(); await Roll(0.1); }
        }
        Hand(StagePoint(Within(NotesPage).OfType<Button>().Last(b => b.IsVisible && b.ToolTip as string == L.T("Цвет заметки"))), 0.4);
        await Until(5);
        await Tap(0.3);
        await Until(6 + Over);
    }

    /// <summary>The island's colour under a slider, then the colour of the plates in it.</summary>
    private async Task FilmColour()
    {
        SetIslandColor("#14244F");
        await SettingsOpen(IslandColorHost);
        var chooser = _islandColour!;
        FindAll<Border>(chooser).First(b => b.ToolTip as string == L.T("Свой цвет")).RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        await Wait(0.6);
        var plates = Within(SettingsSections).OfType<ColorChooser>().First(c => c != chooser && c.IsVisible);
        double PageAt(FrameworkElement e, double from) => SettingsScroll.VerticalOffset + e.TranslatePoint(new Point(), SettingsScroll).Y - from;
        SettingsScroll.ScrollToVerticalOffset(PageAt(IslandColorHost, 90));
        Camera(1.56, -34, -228, 0);
        await Wait(0.6);
        var hue = FindAll<ColorBar>(chooser).First();
        PlaceNow(new Point(60, 520));
        _handSeen.To(1, 0);
        await Until(0.15);
        Hand(StagePoint(hue, hue.At * 0.96 + 0.02), 0.5);
        await Until(0.8);
        Hold(true);
        HandStraight(StagePoint(hue, 0.93), 1.1);
        await Until(2);
        HandStraight(StagePoint(hue, 0.42), 1);
        await Until(3.1);
        Hold(false);
        TurnPageTo(SettingsScroll, PageAt(plates, 190), 0.6);
        await Until(3.8);
        var dots = FindAll<Border>(plates).Where(b => b.ToolTip is string && b.Cursor == System.Windows.Input.Cursors.Hand).ToList();
        foreach (var (i, at) in new[] { (dots.Count > 8 ? 6 : 1, 3.8), (dots.Count > 8 ? 4 : 2, 4.7) })
        {
            Hand(StagePoint(dots[i]), 0.45);
            await Until(at + 0.55);
            await Tap(0.1);
        }
        await Until(6 + Over);
    }

    /// <summary>Settings on the page this tile is on.</summary>
    private async Task SettingsOpen(FrameworkElement tile)
    {
        TabSettings.IsChecked = true;
        _pinnedOpen = true; Expand();
        await Wait(1);
        ShowSettingsPageOf(tile);
        await Wait(1);
    }

    /// <summary>How fast it all goes: a slider, and the island shows it.</summary>
    private async Task FilmPace()
    {
        await SettingsOpen(PaceHost);
        double at = SettingsScroll.VerticalOffset + PaceHost.TranslatePoint(new Point(), SettingsScroll).Y - 70;
        SettingsScroll.ScrollToVerticalOffset(at);
        Camera(1.56, -34, -228, 0);
        await Wait(0.8);
        var speed = (FrameworkElement)PaceHost.Children[0];
        PlaceNow(new Point(60, 500));
        _handSeen.To(1, 0);
        await Until(0.2);
        Hand(StagePoint(speed, 0.25), 0.5);
        await Until(0.9);
        Hold(true);
        HandStraight(StagePoint(speed, 0.52), 0.9);
        await Until(1.95);
        Hold(false);
        Hand(StagePoint(FindAll<RadioButton>(PaceHost).First(r => r.Content as string == L.T("60 кадров"))), 0.5);
        await Until(2.7);
        await Tap(0.2);
        Hand(StagePoint(ButtonWith(PaceHost, L.T("Посмотреть, как открывается"))), 0.5);
        await Until(3.6);
        await Tap(0.1);
        HandAway();
        await Until(5.4);
        _ = ShowPace();
        await Until(7.2 + Over);
    }

    /// <summary>The switch that lets the island be photographed, and a photograph.</summary>
    private async Task FilmCapture()
    {
        _settings.CaptureHidden = true;
        await SettingsOpen(CaptureSwitch);
        SettingsScroll.ScrollToVerticalOffset(0);
        Camera(1.56, -34, -228, 0);
        PlaceNow(new Point(60, 400));
        _handSeen.To(1, 0);
        await Wait(0.5);
        await Until(0.15);
        Hand(StagePoint(CaptureSwitch, 0.96), 0.55);
        await Until(0.9);
        await Tap(0.1);
        await Until(1.75);
        var shot = new Prop(_reel!.Last(), 1920) { Round = 40, Rim = 0 };
        shot.X.To(960, 0); shot.Y.To(540, 0);
        _flash.To(0.92, 0);
        _flash.To(0, 0.45);
        _props.Add(shot);
        Heard("shot");
        await Roll(0.1);
        shot.Rim = 12;
        shot.To(330, 836, 0.25, -4, 0.7);
        await Until(3.6 + Over);
    }

    private async Task FilmFinish()
    {
        FilmShelves();
        PlaySong();
        _settings.Parts = new MiniParts { Left = [new() { Id = "manga" }, new() { Id = "game", Look = "icon" }], Right = [new() { Id = "volume", Look = "ring" }, new() { Id = "shutdown", Back = "#E0352B", Color = "#FFFFFF" }] };
        BuildMinis();
        CameraOnCapsule(0);
        PlaceNow(new Point(-160, 230));
        await Wait(1.5);
        Hand(new Point(150, 200), 2);
        await Until(3.6 + Over);
    }
}
#endif
