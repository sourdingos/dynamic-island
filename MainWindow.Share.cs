using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: games and manga to show friends, as a picture: all of it, the numbers alone, the loved ones, those of one state, those picked by
/// hand, or one title. The page is a preview and the choices; the picture is copied, saved, or pulled into a chat. Nothing is sent
/// anywhere, and what the owner has noted down gets onto it only when asked for.
/// </summary>
public partial class MainWindow
{
    private const string ShareView = "share";
    /// <summary>A heading written by hand, for each half and each choice: till the program is closed.</summary>
    private readonly Dictionary<string, string> _shareHeads = [];
    private bool _shareQuote;

    private static bool IsShare(string view) => view.StartsWith(ShareView, StringComparison.Ordinal);
    /// <summary>The one title that is shared ("": more than one).</summary>
    private string ShareOne => _funView.Length > ShareView.Length ? _funView[(ShareView.Length + 1)..] : "";

    private (string Id, string Name)[] ShareWhats => GamesOpen
        ? [("all", L.T("Всё")), ("stats", L.T("Только цифры")), ("period", L.T("За период")), ("playing", L.T("Прохожу")), ("loved", L.T("Любимые")), ("finished", L.T("Пройдено")), ("planned", L.T("В планах")), ("dropped", L.T("Заброшено")), ("picked", L.T("Выбрать самому"))]
        : [("all", L.T("Всё")), ("stats", L.T("Только цифры")), ("reading", L.T("Читаю")), ("loved", L.T("Любимое")), ("finished", L.T("Прочитано")), ("planned", L.T("В планах")), ("dropped", L.T("Заброшено")), ("picked", L.T("Выбрать самому"))];

    private string ShareWhat { get => GamesOpen ? _settings.Share.Games : _settings.Share.Manga; set { if (GamesOpen) _settings.Share.Games = value; else _settings.Share.Manga = value; } }
    private List<string> SharePicked => GamesOpen ? _settings.Share.GamesPicked : _settings.Share.MangaPicked;

    /// <summary>From the shelf: what is seen there through its filter is what is shown first.</summary>
    private void ShareFrom(string filter)
    {
        if (ShareWhats.Any(w => w.Id == filter)) ShareWhat = filter;
        GoFun(ShareView);
    }

    // ================================================================ the page

    private UIElement SharePage()
    {
        bool games = GamesOpen, one = ShareOne.Length > 0;
        var look = _settings.Share;
        if (ShareWhats.All(w => w.Id != ShareWhat)) ShareWhat = "all";

        var picture = new Image { Stretch = Stretch.Uniform, MaxWidth = 232, MaxHeight = 330 };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        var frame = new Border { Child = picture, HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.SizeAll, ToolTip = L.T("Потяните картинку в чат или в папку"), Background = Brushes.Transparent };
        frame.SizeChanged += (_, _) => frame.Clip = new RectangleGeometry(new Rect(frame.RenderSize), 10, 10);
        MakeDraggable(frame, () => ShareFile() is { } f ? [f] : []);
        var copy = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Скопировать"), Padding = new Thickness(14, 7, 14, 7), Focusable = false };
        copy.Click += (_, _) => CopyShare();
        var save = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Сохранить"), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(6, 0, 0, 0), Focusable = false };
        save.Click += (_, _) => SaveShare();
        var hint = new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0), Text = L.T("Или потяните картинку прямо в чат.") };
        var left = new StackPanel
        {
            Width = 232, Margin = new Thickness(0, 0, 16, 0),
            Children = { frame, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0), Children = { copy, save } }, hint },
        };

        var right = new StackPanel();
        var picks = new ScrollViewer { MaxHeight = 224, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Visibility = Visibility.Collapsed };
        FrameworkElement? manner = null;
        void Row(string caption, FrameworkElement what)
        {
            right.Children.Add(new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11.5, Text = caption, Margin = new Thickness(0, right.Children.Count == 0 ? 0 : 7, 0, 4) });
            right.Children.Add(what);
        }
        WrapPanel Choice(string group, (string Id, string Name)[] of, Func<string> get, Action<string> set)
        {
            var chips = new WrapPanel();
            foreach (var (id, name) in of)
            {
                var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = group, Content = name, Tag = id, IsChecked = get() == id, Margin = new Thickness(0, 0, 3, 3) };
                chip.Checked += (_, _) => { if (get() == id) return; set(id); _settings.SaveSoon(); Redraw(); };
                chips.Children.Add(chip);
            }
            return chips;
        }

        // drawn when the last word is typed, and only the last one asked for is shown
        var soon = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
        int asked = 0;
        var head = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, MaxLength = 60 };
        if (!one)
        {
            Row(L.T("Что показать"), Choice("ShareWhat", ShareWhats, () => ShareWhat, v => { ShareWhat = v; SyncShare(); }));
            right.Children.Add(picks);
        }
        head.TextChanged += (_, _) => { if (head.Tag as string == head.Text) return; _shareHeads[HeadKey] = head.Text; Redraw(); };
        if (!one) Row(L.T("Заголовок"), head);
        if (!one)
        {
            var kinds = Choice("ShareManner", [("", L.T("Обложки")), ("list", L.T("Список по порядку"))], () => look.Listed ? "list" : "", v => look.Listed = v == "list");
            manner = kinds;
            Row(L.T("Вид"), kinds);
        }
        Row(L.T("Размер"), Choice("ShareShape", [("", L.T("Авто")), ("square", L.T("Квадрат")), ("story", L.T("Сторис")), ("wide", L.T("Широкая"))], () => look.Shape, v => look.Shape = v));
        Row(L.T("Фон"), Choice("ShareGround", [("", L.T("Из обложек")), ("dark", L.T("Тёмный")), ("light", L.T("Светлый"))], () => look.Ground, v => look.Ground = v));
        CheckBox Switch(string words, Func<bool> get, Action<bool> set)
        {
            var c = new CheckBox { Style = (Style)FindResource("Switch"), Content = words, IsChecked = get() };
            c.Click += (_, _) => { set(c.IsChecked == true); _settings.SaveSoon(); Redraw(); };
            return c;
        }
        var switches = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        if (!one)
        {
            switches.Children.Add(Switch(L.T("Названия"), () => look.Names, v => look.Names = v));
            switches.Children.Add(Switch(games ? L.T("Время в игре") : L.T("Главы"), () => look.Lines, v => look.Lines = v));
        }
        switches.Children.Add(Switch(L.T("Оценки и сердечки"), () => look.Scores, v => look.Scores = v));
        if (one && ShareNote().Length > 0) switches.Children.Add(Switch(L.T("Моя заметка"), () => _shareQuote, v => _shareQuote = v));
        right.Children.Add(switches);

        DockPanel.SetDock(left, Dock.Left);
        left.VerticalAlignment = VerticalAlignment.Top;
        var page = new Border { Style = (Style)FindResource("Tile"), Child = new DockPanel { Children = { left, right } } };

        soon.Tick += async (_, _) =>
        {
            soon.Stop();
            int turn = ++asked;
            try
            {
                var sheet = one ? await OneSheet(ShareOne) : games ? await GamesSheet(ShareWhat) : await MangaSheet(ShareWhat);
                if (sheet == null) return;
                (sheet.Shape, sheet.Ground, sheet.Listed, sheet.Names, sheet.Lines, sheet.Scores) = (look.Shape, look.Ground, look.Listed, look.Names, look.Lines, look.Scores);
                if (one) sheet.Quote = _shareQuote ? ShareNote() : "";
                var made = await SharePicture.DrawAsync(sheet);
                if (turn != asked || !IsShare(_funView)) return;
                _shared = (made, sheet.Heading.Length > 0 ? sheet.Heading : sheet.One?.Name ?? "");
                picture.Source = made;
                Remeasure();
            }
            catch (Exception ex) { Log.Write("share: " + ex); }
        };
        page.Unloaded += (_, _) => soon.Stop();
        void Redraw() { soon.Stop(); soon.Start(); }
        void SyncShare()
        {
            if (manner != null) manner.Visibility = ((UIElement)right.Children[right.Children.IndexOf(manner) - 1]).Visibility = ShareWhat is "all" or "stats" or "period" ? Visibility.Collapsed : Visibility.Visible;
            head.Tag = head.Text = _shareHeads.GetValueOrDefault(HeadKey) ?? ShareHeading(games, ShareWhat);
            bool pick = !one && ShareWhat == "picked", period = !one && ShareWhat == "period";
            picks.Visibility = pick || period ? Visibility.Visible : Visibility.Collapsed;
            picks.Content = period ? NoteLink(DaysWords(StatDays.From, StatDays.To, DateTime.Today) + " · " + L.T("другие даты"), () => GoFun(_shareStats && _shareStatsOne.Length > 0 ? StatsView + ":" + _shareStatsOne : StatsView)) : pick ? TitlePicks(games ? Games.Show("", "").ConvertAll(OnShelfOf) : Mangas.Show("", "").ConvertAll(OnShelfOf), SharePicked, false, () => { _settings.SaveSoon(); Redraw(); }) : null;
            Remeasure();
        }
        SyncShare();
        Redraw();
        return page;
    }

    private string HeadKey => _settings.FunPart + "|" + ShareWhat;

    private static string ShareHeading(bool games, string what) => (games, what) switch
    {
        (true, "stats") => L.T("Мои игры в цифрах"), (true, "period") => L.T("Во что я играю"), (true, "playing") => L.T("Сейчас прохожу"), (true, "loved") => L.T("Любимые игры"), (true, "finished") => L.T("Пройденные игры"), (true, "planned") => L.T("Хочу сыграть"), (true, "dropped") => L.T("Не зашло"), (true, _) => L.T("Мои игры"),
        (_, "stats") => L.T("Что я читаю, в цифрах"), (_, "reading") => L.T("Сейчас читаю"), (_, "loved") => L.T("Любимое"), (_, "finished") => L.T("Прочитано"), (_, "planned") => L.T("Хочу прочитать"), (_, "dropped") => L.T("Не зашло"), _ => L.T("Что я читаю"),
    };

    private string ShareNote() => (GamesOpen ? Games.Games.Find(g => g.Id == ShareOne)?.Note : Mangas.Titles.Find(m => m.Id == ShareOne)?.Note)?.Trim() ?? "";

    // ================================================================ what goes onto the picture

    private async Task<ShareTitle> ShareTitleOf(Game g, string line, double weight = 0)
    {
        var from = g.Cover.Length > 0 && File.Exists(g.Cover) ? "" : g.Icon.Length > 0 ? g.Icon : g.Exe;
        var icon = from.Length > 0 ? await ShellIcons.GetAsync(from, 256) as BitmapSource : null;
        if (icon is { IsFrozen: false, CanFreeze: true }) icon.Freeze();   // it is drawn on another thread
        return new(g.Name, line, from.Length > 0 ? "" : g.Cover, icon is { IsFrozen: true } ? icon : null, g.Score, g.Loved, weight);
    }

    private static ShareTitle ShareTitleOf(Manga m, double weight = 0) => new(m.Name, ShareLine(m), m.Cover, null, m.Score, m.Loved, weight);

    private static string ShareLine(Game g) => g.Total() >= 60 ? PlayShort(g.Total()) : "";
    private static string ShareLine(Manga m) => m.Read > 0 ? m.Chapters > 0 && m.Read < m.Chapters ? L.F("гл. {0} из {1}", MangaShelf.Number(m.Read), m.Chapters) : L.F("гл. {0}", MangaShelf.Number(m.Read)) : m.Chapters > 0 ? L.F("глав: {0}", m.Chapters) : KindName(m.Kind);

    /// <summary>1 игра, 2 игры, 5 игр, 11 игр, 21 игра.</summary>
    internal static string Counted(int n, string one, string few, string many) =>
        n + " " + (n % 100 is >= 11 and <= 14 ? many : (n % 10) switch { 1 => one, 2 or 3 or 4 => few, _ => many });

    private static string ShareDay => DateTime.Today.ToString("d MMMM yyyy", Loc.Culture);

    private async Task<ShareSheet?> GamesSheet(string what)
    {
        if (what == "period") return await PeriodSheet();
        var all = Games.Games.Where(g => !g.Ignored).ToList();
        async Task<List<ShareTitle>> Of(IEnumerable<Game> some) => [.. await Task.WhenAll(some.Select(g => ShareTitleOf(g, ShareLine(g), g.Total())))];
        List<Game> State(string s) => [.. all.Where(g => s == "loved" ? g.Loved : g.State == s).OrderByDescending(g => s == "playing" ? g.Last ?? g.Added : DateTime.MinValue).ThenByDescending(g => g.Total()).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)];
        var sheet = new ShareSheet { Heading = _shareHeads.GetValueOrDefault("games|" + what) ?? ShareHeading(true, what), Under = ShareDay };
        if (what is "all" or "stats")
        {
            long whole = all.Sum(g => g.Total());
            var scored = all.Where(g => g.Score > 0).ToList();
            int month = Games.In(DateTime.Today, 30), done = all.Count(g => g.State == "finished");
            sheet.Facts.Add(new(all.Count.ToString(Loc.Culture), L.T("игр на полке")));   // (the number stands apart: its form needn't follow)
            sheet.Facts.Add(new((whole / 3600).ToString("N0", Loc.Culture), L.T("часов в играх")));
            sheet.Facts.Add(new(done.ToString(Loc.Culture), L.T("пройдено")));
            if (scored.Count >= 3) sheet.Facts.Add(new(scored.Average(g => g.Score).ToString("0.0", Loc.Culture), L.T("средняя оценка")));
            else if (month >= 3600) sheet.Facts.Add(new((month / 3600).ToString(Loc.Culture), L.T("часов за 30 дней")));
            else sheet.Facts.Add(new(all.Count(g => g.State == "playing").ToString(Loc.Culture), L.T("в процессе")));
        }
        if (what == "all")
            foreach (var (id, name) in new[] { ("playing", L.T("Сейчас прохожу")), ("loved", L.T("Любимые")), ("finished", L.T("Пройдено")), ("planned", L.T("В планах")), ("dropped", L.T("Заброшено")) })
                sheet.Groups.Add(new(name, id == "loved" ? "#FF5C8A" : StateColor(id), await Of(State(id))));
        if (what == "stats" || what == "all" && sheet.Groups.All(g => g.Titles.Count == 0))
        {
            // nobody has said how far they are: the time speaks
            sheet.Groups.Clear();
            var most = all.Where(g => g.Total() >= 60).OrderByDescending(g => g.Total()).Take(10).ToList();
            if (most.Count > 0) sheet.Top = new(L.T("Больше всего времени"), "", await Of(most));
            sheet.States = PartsOf(GameShelf.States.Select(s => (s, all.Count(g => g.State == s))), true);
            sheet.Weeks = WeeksOf(null);
        }
        if (sheet.Facts.Count == 0)
        {
            var some = what == "picked" ? [.. _settings.Share.GamesPicked.Select(p => all.Find(g => g.Id == p)).OfType<Game>()] : State(what);
            sheet.Titles = await Of(some);
            sheet.Under = Counted(some.Count, L.T("игра"), L.T("игры"), L.T("игр")) + " · " + ShareDay;
        }
        return sheet;
    }

    private Task<ShareSheet?> MangaSheet(string what)
    {
        var all = Mangas.Titles;
        List<Manga> State(string s) => [.. all.Where(m => s == "loved" ? m.Loved : m.State == s).OrderByDescending(m => m.Score).ThenByDescending(m => s == "reading" ? m.Last ?? m.Added : DateTime.MinValue).ThenByDescending(m => m.Read).ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)];
        var sheet = new ShareSheet { Heading = _shareHeads.GetValueOrDefault("manga|" + what) ?? ShareHeading(false, what), Under = ShareDay };
        if (what is "all" or "stats")
        {
            var scored = all.Where(m => m.Score > 0).ToList();
            sheet.Facts.Add(new(all.Count.ToString(Loc.Culture), L.T("тайтлов на полке")));
            sheet.Facts.Add(new(all.Sum(m => Math.Floor(m.Read)).ToString("N0", Loc.Culture), L.T("глав прочитано")));
            sheet.Facts.Add(new(all.Count(m => m.State == "finished").ToString(Loc.Culture), L.T("закончено")));
            sheet.Facts.Add(scored.Count >= 3 ? new(scored.Average(m => m.Score).ToString("0.0", Loc.Culture), L.T("средняя оценка")) : new(all.Count(m => m.State == "reading").ToString(Loc.Culture), L.T("читаю сейчас")));
        }
        if (what == "all")
            foreach (var (id, name) in new[] { ("reading", L.T("Сейчас читаю")), ("loved", L.T("Любимое")), ("finished", L.T("Прочитано")), ("planned", L.T("В планах")), ("dropped", L.T("Заброшено")) })
                sheet.Groups.Add(new(name, id == "loved" ? "#FF5C8A" : StateColor(id), State(id).ConvertAll(m => ShareTitleOf(m))));
        if (what == "stats" || what == "all" && sheet.Groups.All(g => g.Titles.Count == 0))
        {
            sheet.Groups.Clear();
            var most = all.Where(m => m.Read >= 1).OrderByDescending(m => m.Read).Take(10).ToList();
            if (most.Count > 0) sheet.Top = new(L.T("Больше всего глав"), "", most.ConvertAll(m => ShareTitleOf(m, m.Read)));
            sheet.States = PartsOf(MangaShelf.States.Select(s => (s, all.Count(m => m.State == s))), false);
        }
        if (sheet.Facts.Count == 0)
        {
            var some = what == "picked" ? [.. _settings.Share.MangaPicked.Select(p => all.Find(m => m.Id == p)).OfType<Manga>()] : State(what);
            sheet.Titles = some.ConvertAll(m => ShareTitleOf(m));
            sheet.Under = Counted(some.Count, L.T("тайтл"), L.T("тайтла"), L.T("тайтлов")) + " · " + ShareDay;
        }
        return Task.FromResult<ShareSheet?>(sheet);
    }

    private (string, List<SharePart>)? PartsOf(IEnumerable<(string State, int Count)> states, bool games)
    {
        var parts = states.Where(s => s.Count > 0).Select(s => new SharePart(s.State == "finished" ? games ? L.T("Пройдено") : L.T("Прочитано") : StateName(s.State), StateColor(s.State), s.Count)).ToList();
        return parts.Count > 0 ? (L.T("На каком они этапе"), parts) : null;
    }

    /// <summary>The last twelve weeks, in one game or in all of them; null: nothing was counted.</summary>
    private ShareBars? WeeksOf(Game? only)
    {
        var monday = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
        var weeks = Enumerable.Range(0, 12).Select(i => Games.In(monday.AddDays(6 - 7 * (11 - i)), 7, only)).ToList();
        if (weeks.Count(s => s >= 60) < 2) return null;
        return new(L.T("Часы по неделям"), weeks.ConvertAll(s => (double)s), monday.AddDays(-77).ToString("d MMM", Loc.Culture), L.T("эта неделя"), PlayShort(weeks.Max()));
    }

    private async Task<ShareSheet?> OneSheet(string id)
    {
        if (GamesOpen)
        {
            if (Games.Games.Find(g => g.Id == id) is not { } g) return null;
            var sheet = new ShareSheet { One = await ShareTitleOf(g, ShopName(g.Shop)), OneState = g.State.Length > 0 ? (g.State == "finished" ? L.T("Пройдено") : StateName(g.State), StateColor(g.State)) : ("", ""), Weeks = WeeksOf(g) };
            int month = Games.In(DateTime.Today, 30, g);
            if (g.Total() >= 60) sheet.Facts.Add(new(PlayShort(g.Total()), L.T("в игре")));
            if (month >= 60 && month < g.Total()) sheet.Facts.Add(new(PlayShort(month), L.T("за 30 дней")));
            if (g.Finished is { } done) sheet.Facts.Add(new(done.ToString(done.Year == DateTime.Today.Year ? "d MMM" : "MM.yyyy", Loc.Culture), L.T("пройдена")));
            else if (g.Last is { } last) sheet.Facts.Add(new(last.ToString(last.Year == DateTime.Today.Year ? "d MMM" : "MM.yyyy", Loc.Culture), L.T("последний раз")));
            return sheet;
        }
        if (Mangas.Titles.Find(m => m.Id == id) is not { } t) return null;
        var one = new ShareSheet
        {
            One = ShareTitleOf(t) with { Line = string.Join(" · ", new[] { KindName(t.Kind), t.Year > 0 ? t.Year.ToString() : "", StageName(t.Stage) }.Where(x => x.Length > 0)) },
            OneState = t.State.Length > 0 ? (t.State == "finished" ? L.T("Прочитано") : StateName(t.State), StateColor(t.State)) : ("", ""),
        };
        if (t.Read > 0) one.Facts.Add(new(MangaShelf.Number(t.Read), L.T("глав прочитано")));
        if (t.Chapters > 0 && t.Read < t.Chapters) one.Facts.Add(new(t.Chapters.ToString(Loc.Culture), L.T("глав всего")));
        if (t.Finished is { } end) one.Facts.Add(new(end.ToString(end.Year == DateTime.Today.Year ? "d MMM" : "MM.yyyy", Loc.Culture), L.T("дочитано")));
        return one;
    }

    // ================================================================ out of the program

    /// <summary>The picture that is seen now, and what it is called.</summary>
    private (BitmapSource Picture, string Name)? _shared;

    /// <summary>As a file of its own in this folder; null: there is none, or no room for it.</summary>
    private string? ShareFile(string? folder = null)
    {
        if (_shared is not var (picture, name)) return null;
        try
        {
            bool pulled = folder == null;   // into a chat: a file for the moment
            folder ??= Path.Combine(Path.GetTempPath(), "DynamicIsland", "share");
            Directory.CreateDirectory(folder);
            if (pulled) foreach (var old in Directory.EnumerateFiles(folder, "*.png").Where(f => DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromDays(1)).ToList()) File.Delete(old);
            var plain = string.Join(' ', new string([.. name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == '.' ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
            string start = Path.Combine(folder, (plain.Length > 0 ? plain : "Atoll") + " " + DateTime.Now.ToString("yyyy-MM-dd")), file = start + ".png";
            for (int i = 2; File.Exists(file) && i < 1000; i++) file = $"{start} ({i}).png";
            File.WriteAllBytes(file, SharePicture.Png(picture));
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.Write("share: " + ex.GetType().Name + ": " + ex.Message);
            ShowToast("\uE783", L.T("Не получилось сохранить картинку"), ex.Message, ms: 4000);
            return null;
        }
    }

    private void CopyShare()
    {
        if (_shared is not var (picture, _)) return;
        try
        {
            var data = new DataObject();
            data.SetImage(picture);
            data.SetData("PNG", new MemoryStream(SharePicture.Png(picture)));   // some programs take only this one, or prefer it
            Clipboard.SetDataObject(data, true);
            ShowToast("\uE8C8", L.T("Картинка скопирована"), L.T("Вставьте её в чат: Ctrl+V"));
        }
        catch (Exception ex) { Log.Write("share: copy: " + ex.Message); ShowToast("\uE783", L.T("Не получилось скопировать"), L.T("Буфер обмена занят другой программой")); }
    }

    private void SaveShare()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Atoll");
        if (ShareFile(folder) is not { } file) return;
        ShowToast("\uE74E", L.T("Сохранено в «Изображения»"), Path.GetFileName(file), () => SafeShell.ShowInFolder(file), ms: 5000);
    }
}
