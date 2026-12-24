using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: «Развлечения» → Манга: what is read and how far, titles found in open catalogues, new chapters looked for in several places
/// (<see cref="MangaSources"/>). The internet is asked only for what the reader has just asked for, or as often as he has said.
/// </summary>
public partial class MainWindow
{
    private MangaShelf? _mangas;
    private MangaShelf Mangas => _mangas ??= new MangaShelf(MangaShelf.DefaultFile);
    private MangaSources? _mangaSources;
    private MangaSources Catalogues => _mangaSources ??= new MangaSources();

    /// <summary>A run for tests asks nobody (unless it brings an internet of its own).</summary>
    private bool OffLine => App.TestRun && _mangaSources == null;

    private void KeepManga() { Mangas.Changed(); Mangas.Save(); }

    private static string KindName(string kind) => kind switch { "manga" => L.T("Манга"), "manhwa" => L.T("Манхва"), "manhua" => L.T("Маньхуа"), "novel" => L.T("Книга"), _ => "" };

    private static string StageName(string stage) => stage switch
    {
        "ongoing" => L.T("выходит"), "finished" => L.T("закончена"), "paused" => L.T("перерыв"), "cancelled" => L.T("прекращена"), "announced" => L.T("анонс"), _ => "",
    };

    private OnShelf OnShelfOf(Manga m)
    {
        var read = MangaShelf.Number(m.Read);
        var line = m.Read > 0 ? m.Chapters > 0 ? L.F("гл. {0} из {1}", read, m.Chapters) : L.F("гл. {0}", read) : m.State == "planned" ? L.T("в планах") : m.Chapters > 0 ? L.F("глав: {0}", m.Chapters) : KindName(m.Kind).ToLower(Loc.Culture);
        double of = Math.Max(m.Chapters, m.Newest);
        AskCover(m);
        return new(m.Id, m.Name, line, m.Cover, w => CoverFace(m.Name, "", w), m.State, m.Loved, m.Starred, m.Fresh > 0 ? "+" + m.Fresh : "", m.Read > 0 && of > 0 ? m.Read / of : -1,
            m.State is "finished" or "dropped" ? null : ("+1", L.T("Прочитана ещё глава"), () => { Mangas.SetRead(m, Math.Floor(m.Read) + 1, DateTime.Now); Mangas.Save(); RefreshFunHead(); FillShelf(sameOrder: true); })) { Start = m.Link.Length > 0 ? () => OpenPage(m.Link) : null };
    }

    // ================================================================ covers

    private int _coversAsked;
    private readonly Queue<Manga> _coversWanted = new();

    /// <summary>A title seen for the first time brings its cover from where it was found, a few at a time. Only while the shelf is looked at.</summary>
    private void AskCover(Manga m)
    {
        if (m.Cover.Length > 0 || m.CoverFrom.Count == 0 || OffLine || !FunPage.IsVisible && !HomePage.IsVisible || _coversWanted.Contains(m)) return;
        _coversWanted.Enqueue(m);
        while (_coversAsked < 3 && _coversWanted.Count > 0) _ = BringCover(_coversWanted.Dequeue());
    }

    private async Task BringCover(Manga m)
    {
        _coversAsked++;
        var from = m.CoverFrom;
        m.CoverFrom = [];
        try
        {
            foreach (var url in from)
                if (await Catalogues.PictureAsync(url, CancellationToken.None) is { Length: > 0 } bytes && await Task.Run(() => CoverArt.Keep(m.Id, bytes)) is { Length: > 0 } file) { m.Cover = file; break; }
            if (m.Cover.Length > 0) KeepManga();   // had none: it is asked again the next time the shelf is opened
        }
        catch (Exception ex) { Log.Write("manga: cover: " + ex.GetType().Name); }
        finally { _coversAsked--; }
        if (_coversWanted.Count > 0) _ = BringCover(_coversWanted.Dequeue());
        else if (_coversAsked == 0 && FunPage.IsVisible && !GamesOpen) { if (_funView.Length == 0) FillShelf(sameOrder: true); else if (_funView == m.Id) RedrawCard(); }
    }

    // ================================================================ is there anything new

    private CancellationTokenSource? _mangaStop;
    private (int Done, int Of) _mangaGoes;

    /// <summary>Asks about these titles, a few at once (each site is still asked one thing after another, at its own pace).</summary>
    /// <param name="lookAgain">also where a title was not found the last time</param>
    /// <returns>titles with chapters that were not known before</returns>
    private async Task<List<Manga>> CheckManga(List<Manga> titles, bool lookAgain)
    {
        if (_mangaStop != null || titles.Count == 0) return [];
        var stop = _mangaStop = new CancellationTokenSource();
        _mangaGoes = (0, titles.Count);
        _mangaSilent = [];
        var news = new List<Manga>();
        var next = new Queue<Manga>(titles);
        async Task One()
        {
            while (!stop.IsCancellationRequested && next.TryDequeue(out var m))
            {
                try
                {
                    double before = m.Newest;
                    var languages = _settings.MangaLanguages.ToList();
                    var c = await Task.Run(() => Catalogues.CheckAsync(m, languages, lookAgain, stop.Token));   // a page read whole is not for the island's own thread
                    if (c.More != null) Mangas.Learn(m, c.More);
                    // who did not answer now, or knows nothing of it now, is believed as of the last time
                    m.News = [.. m.News.Where(n => c.News.All(x => x.Source != n.Source || x.Language != n.Language)), .. c.News];
                    if (c.Asked.Count > 0) m.Checked = DateTime.Now;
                    if (m.Newest > before && m.Fresh > 0) news.Add(m);
                    _mangaSilent = [.. _mangaSilent.Union(c.Silent)];
                    Mangas.Changed();
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { Log.Write("manga: check: " + ex.GetType().Name + ": " + ex.Message); }
                _mangaGoes = (_mangaGoes.Done + 1, _mangaGoes.Of);
                if (!GamesOpen) RefreshFunHead();
            }
        }
        await Task.WhenAll(One(), One(), One());
        _mangaStop = null;
        if (titles.Count > 1 && !stop.IsCancellationRequested) { _settings.MangaAsked = DateTime.Now; _settings.Save(); }
        Mangas.Save();
        return news;
    }

    private List<string> _mangaSilent = [];

    private async void CheckAllManga()
    {
        var titles = Mangas.ToCheck();
        if (titles.Count == 0) { ShowToast("\uE736", L.T("Проверять пока нечего"), L.T("Отметьте то, что читаете, словом «Читаю» или звёздочкой"), ms: 3500); return; }
        var going = CheckManga(titles, lookAgain: false);
        if (FunPage.IsVisible) RenderFun();   // (asked from a widget the page isn't there)
        await going;
        if (FunPage.IsVisible && !GamesOpen && _funView.Length == 0) RenderFun();
    }

    /// <summary>Every second (from SlowTick): the check by itself, if the reader has asked for it. Never beside a game.</summary>
    private async void WatchManga()
    {
        if (_settings.MangaEvery <= 0 || _slowCount % 60 != 40 || Settings.ReadOnly || App.TestRun || _liveDemo || _gameFront || _mangaStop != null) return;
        if (_settings.MangaAsked is { } last && DateTime.Now - last < TimeSpan.FromHours(_settings.MangaEvery)) return;
        var titles = Mangas.ToCheck();
        if (titles.Count == 0) return;
        _settings.MangaAsked = DateTime.Now;   // without the internet too: again after as many hours, not every minute
        var news = await CheckManga(titles, lookAgain: false);
        if (news.Count == 0 || _shutDown) return;
        var names = string.Join(", ", news.Take(2).Select(m => m.Name)) + (news.Count > 2 ? " " + L.F("и ещё {0}", news.Count - 2) : "");
        Chime("done");
        ShowToast("\uE736", L.T("Вышли новые главы"), names, () => { _funFilter["manga"] = "fresh"; OpenFun("manga", news.Count == 1 ? news[0].Id : ""); }, TintText("#30D158"), ms: 6000, keep: true);
    }

    // ================================================================ over the shelf

    private UIElement MangaHead()
    {
        int fresh = Mangas.Titles.Sum(m => m.Fresh), titles = Mangas.Titles.Count(m => m.Fresh > 0);
        bool going = _mangaStop != null;
        var last = Mangas.Titles.Where(m => m.Checked != null).Max(m => m.Checked);
        var big = new TextBlock { FontSize = 24, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("DisplayFont"), Margin = new Thickness(0, 1, 0, 1), Text = fresh > 0 ? "+" + fresh : last == null ? L.T("Ещё не проверяли") : L.T("Всё прочитано") };
        big.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        if (fresh == 0) big.FontSize = 19;
        var under = going ? L.F("Спрашиваю: {0} из {1}", _mangaGoes.Done, _mangaGoes.Of)
            : (fresh > 0 ? L.F("тайтлов: {0} · ", titles) : "") + (last is { } at ? L.F("проверено {0} в {1:HH:mm}", AgoWords(at, DateTime.Now), at) : L.T("новые главы ищутся на MangaDex, MangaUpdates и на вашей странице"));
        if (!going && _mangaSilent.Count > 0 && last != null) under += " · " + L.F("не ответили: {0}", string.Join(", ", _mangaSilent));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Style = (Style)FindResource("Caption"), Text = L.T("Новые главы") }, big, new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11.5, Text = under, TextWrapping = TextWrapping.Wrap } } };
        var go = new Button { Style = (Style)FindResource(going ? "ToolChip" : "AccentPill"), Content = going ? L.T("Остановить") : L.T("Проверить"), Padding = new Thickness(18, 8, 18, 8), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Focusable = false, IsEnabled = going || Mangas.Titles.Count > 0 };
        go.Click += (_, _) => { if (_mangaStop is { } s) s.Cancel(); else CheckAllManga(); };
        DockPanel.SetDock(go, Dock.Right);
        var inside = new StackPanel { Children = { new DockPanel { Children = { go, words } } } };
        if (going)
        {
            var track = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 10, 0, 0) };
            track.SetResourceReference(Border.BackgroundProperty, "TrackBg");
            var bar = new Border { CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 600.0 * _mangaGoes.Done / Math.Max(1, _mangaGoes.Of) };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            track.Child = bar;
            inside.Children.Add(track);
        }
        return new Border { Style = (Style)FindResource("Tile"), Child = inside };
    }

    // ================================================================ a title's card

    /// <summary>The open card drawn anew where it is scrolled to, what was typed in it kept.</summary>
    private void RedrawCard()
    {
        double at = (_funBody.Children.Count > 0 ? _funBody.Children[0] as ScrollViewer : null)?.VerticalOffset ?? 0;
        LeaveFunCard();
        RenderFun();
        if (_funBody.Children.Count > 0 && _funBody.Children[0] is ScrollViewer s) { s.UpdateLayout(); s.ScrollToVerticalOffset(at); }
    }

    private UIElement MangaCard(Manga m)
    {
        var name = new TextBox { Text = m.Name, FontSize = 18, FontWeight = FontWeights.SemiBold, Background = Brushes.Transparent, BorderThickness = default, Padding = default, Margin = new Thickness(-2, 0, 0, 0), TextWrapping = TextWrapping.Wrap, MaxLength = 160, ToolTip = L.T("Название можно поправить") };
        name.SetResourceReference(ForegroundProperty, "Fg");
        name.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Fg");
        void KeepName() { var n = name.Text.Trim(); if (n.Length == 0 || n == m.Name) return; if (!m.Names.Contains(m.Name)) m.Names.Insert(0, m.Name); m.Name = n; KeepManga(); }
        name.LostKeyboardFocus += (_, _) => KeepName();
        name.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Keyboard.ClearFocus(); } };
        _funKeep += KeepName;
        var marks = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children =
        {
            MarkButton("\uE735", "\uE734", "#FFD60A", L.T("Избранное: проверяется вместе с тем, что читаете"), () => m.Starred, v => { m.Starred = v; KeepManga(); }),
            MarkButton("\uEB52", "\uEB51", "#FF5C8A", L.T("Любимое"), () => m.Loved, v => { m.Loved = v; KeepManga(); }),
        } };
        DockPanel.SetDock(marks, Dock.Right);

        var other = m.Names.FirstOrDefault(n => n.All(c => c < 0x250) && MangaMatch.Plain(n) != MangaMatch.Plain(m.Name)) ?? "";
        var facts = new[] { KindName(m.Kind), StageName(m.Stage), m.Year > 0 ? m.Year.ToString() : "", m.Chapters > 0 ? L.F("глав: {0}", m.Chapters) : "" }.Where(f => f.Length > 0);

        var beside = new StackPanel { Children = { new DockPanel { Children = { marks, name } } } };
        if (other.Length > 0) beside.Children.Add(new TextBlock { Style = (Style)FindResource("Muted"), Text = other, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = string.Join("\n", m.Names.Take(12)) });
        beside.Children.Add(new TextBlock { Style = (Style)FindResource("Muted"), Text = string.Join(" · ", facts), Margin = new Thickness(0, 1, 0, 0), TextWrapping = TextWrapping.Wrap });
        beside.Children.Add(ReadCounter(m));
        beside.Children.Add(StateChoice(MangaShelf.States, () => m.State, s => { Mangas.SetState(m, s, DateTime.Now); Mangas.Save(); RedrawCard(); }));
        beside.Children.Add(ScoreChoice(() => m.Score, n => { m.Score = n; KeepManga(); }));
        beside.Children.Add(CardNote(L.T("Свои слова: на чём остановились, кто кому кто…"), () => m.Note, t => { m.Note = t; KeepManga(); }));
        AskCover(m);
        var under = new StackPanel { Margin = new Thickness(0, 6, 0, 0), Children = { CardLink(L.T("Своя обложка…"), () => PickCover(m.Id, file => { m.Cover = file; KeepManga(); RedrawCard(); })), CardLink(L.T("Поделиться"), () => GoFun(ShareView + ":" + m.Id)) } };
        var top = new Border { Style = (Style)FindResource("Tile"), Child = CardFrame(m.Cover, CoverFace(m.Name, "", 138), under, beside) };

        // ---- where it is read
        var link = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, Text = m.Link, MaxLength = 600 };
        void KeepLink()
        {
            var l = link.Text.Trim();
            if (l.Length > 0 && !l.Contains("://")) l = "https://" + l;
            if (l == m.Link || l.Length > 0 && MangaSources.HostOf(l).Length == 0) return;
            m.News.RemoveAll(n => n.Source == MangaSources.HostOf(m.Link));   // another page: what the old one said is of no use
            m.Link = l;
            KeepManga();
        }
        link.LostKeyboardFocus += (_, _) => KeepLink();
        _funKeep += KeepLink;
        var open = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Открыть"), Margin = new Thickness(6, 0, 0, 0), Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        open.Click += (_, _) => { KeepLink(); if (m.Link.Length > 0) OpenPage(m.Link); };
        DockPanel.SetDock(open, Dock.Right);

        var end = new WrapPanel { Margin = new Thickness(4, 8, 0, 0) };
        if (CataloguePage(m) is { } page) end.Children.Add(CardLink(L.F("Страница на {0}", MangaSources.HostOf(page)), () => OpenPage(page)));
        end.Children.Add(SureButton(L.T("Убрать с полки"), L.T("Удалить с полки?"), () => { _funKeep = null; Mangas.Titles.Remove(m); CoverArt.Forget(m.Id); KeepManga(); GoFun(""); }));
        return new StackPanel
        {
            Children =
            {
                top,
                new Border
                {
                    Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 10, 0, 0),
                    Child = new StackPanel
                    {
                        Children =
                        {
                            NewsOf(m),
                            new TextBlock { Style = (Style)FindResource("Caption"), Text = L.T("Где вы читаете"), Margin = new Thickness(0, 14, 0, 6) },
                            new DockPanel { Children = { open, AtelierPlaceholder(link, L.T("Ссылка на страницу тайтла: её тоже проверит кнопка")) } },
                        },
                    },
                },
                end,
            },
        };
    }

    private static string? CataloguePage(Manga m) =>
        m.Ids.GetValueOrDefault("shiki") is { Length: > 1 } or { Length: 1 } and not "-" && m.Ids["shiki"] is var s ? "https://shikimori.io/mangas/" + s
        : m.Ids.GetValueOrDefault("dex") is { Length: > 1 } d ? "https://mangadex.org/title/" + d
        : m.Ids.GetValueOrDefault("al") is { Length: > 1 } a ? "https://anilist.co/manga/" + a : null;

    /// <summary>How far it is read: a step back, the number, a step on, and a line of how much that is.</summary>
    private StackPanel ReadCounter(Manga m)
    {
        double of = Math.Max(m.Chapters, Math.Floor(m.Newest));
        var number = new TextBox { Style = (Style)FindResource("SoftBox"), Width = 66, Height = 34, FontSize = 16, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 7, Text = MangaShelf.Number(m.Read) };
        System.Windows.Automation.AutomationProperties.SetName(number, L.T("Прочитано глав"));
        var track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 0), Visibility = of > 0 ? Visibility.Visible : Visibility.Collapsed };
        track.SetResourceReference(Border.BackgroundProperty, "TrackBg");
        var bar = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        bar.SetResourceReference(Border.BackgroundProperty, "Accent");
        track.Child = bar;
        void Paint() { number.Text = MangaShelf.Number(m.Read); bar.Width = Math.Max(0, track.ActualWidth * Math.Clamp(m.Read / Math.Max(1, of), 0, 1)); }
        track.SizeChanged += (_, _) => Paint();
        void Set(double to)
        {
            var (state, fresh) = (m.State, m.Fresh);
            Mangas.SetRead(m, to, DateTime.Now);
            Mangas.Save();
            Paint();   // the field first: what stands in it is taken as typed when the card is drawn anew
            if (m.State != state || m.Fresh != fresh) RedrawCard();
        }
        void Typed() { if (double.TryParse(number.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && Math.Abs(n - m.Read) > 0.01) { Mangas.SetRead(m, n, DateTime.Now); Mangas.Save(); } }
        number.PreviewKeyDown += (_, e) => { if (e.Key != Key.Enter) return; e.Handled = true; Typed(); RedrawCard(); };
        number.LostKeyboardFocus += (_, _) => Typed();
        _funKeep += Typed;
        Button Step(string glyph, string tip, double by)
        {
            var b = NoteTool(glyph, tip, () => { Typed(); Set(by > 0 ? Math.Floor(m.Read) + 1 : Math.Max(0, Math.Ceiling(m.Read) - 1)); }, 34);
            b.SetResourceReference(BackgroundProperty, "ChipBg");
            return b;
        }
        var words = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Text = m.Chapters > 0 ? L.F("из {0} глав", m.Chapters) : of > 0 ? L.F("вышло {0}", MangaShelf.Number(m.Newest)) : L.T("глав прочитано") };
        words.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0), Children = { Step("\uE738", L.T("На главу назад"), -1), new Border { Child = number, Margin = new Thickness(6, 0, 6, 0) }, Step("\uE710", L.T("Прочитана ещё глава"), 1), words } };
        if (m.Fresh > 0)
        {
            var upTo = Math.Floor(m.Newest);
            var all = NoteLink(L.F("Прочитано всё, до {0}", MangaShelf.Number(upTo)), () => Set(upTo), new Thickness(10, 0, 0, 0));
            all.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(all);
        }
        return new StackPanel { Children = { row, track } };
    }

    private StackPanel NewsOf(Manga m)
    {
        var said = new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        var check = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Проверить"), Focusable = false, IsEnabled = _mangaStop == null };
        check.Click += async (_, _) =>
        {
            LeaveFunCard();   // the address of a page typed a moment ago is asked too
            check.IsEnabled = false;
            said.Text = L.T("Спрашиваю…");
            await CheckManga([m], lookAgain: true);
            if (_funView == m.Id && FunPage.IsVisible) RedrawCard();
        };
        DockPanel.SetDock(check, Dock.Right);
        var all = new StackPanel { Children = { new DockPanel { Children = { check, new TextBlock { Style = (Style)FindResource("Caption"), VerticalAlignment = VerticalAlignment.Center, Text = m.Fresh > 0 ? L.F("Новых глав: {0}", m.Fresh) : L.T("Новые главы") } } } } };
        foreach (var n in m.News.OrderByDescending(n => n.Chapter))
        {
            var what = L.F("{0}: глава {1}", n.Source, MangaShelf.Number(n.Chapter)) + (n.Language switch { "" => "", "ru" => L.T(", на русском"), "en" => L.T(", на английском"), var l => ", " + l });
            var about = (n.At is { } at ? AgoWords(at, DateTime.Now) : "") + (n.By.Length > 0 ? (n.At != null ? " · " : "") + L.F("перевод: {0}", n.By) : "");
            var words = new TextBlock { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
            words.SetResourceReference(TextBlock.ForegroundProperty, Math.Floor(n.Chapter) > Math.Floor(m.Read) ? "Fg" : "Fg2");
            words.Inlines.Add(what);
            if (about.Length > 0) { var dim = new System.Windows.Documents.Run("   " + about) { FontSize = 11 }; dim.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Fg3"); words.Inlines.Add(dim); }
            var row = new Border { Child = words, Background = Brushes.Transparent, Padding = new Thickness(0, 4, 0, 4), Cursor = n.Link.Length > 0 ? Cursors.Hand : null, ToolTip = n.Link.Length > 0 ? L.T("Открыть в браузере") : null };
            var url = n.Link;
            if (url.Length > 0) row.MouseLeftButtonUp += (_, _) => { if (!_justDragged) OpenPage(url); };
            all.Children.Add(row);
        }
        said.Text = _mangaStop != null ? L.T("Идёт проверка…") : m.Checked is { } when
            ? (m.News.Count == 0 ? L.T("Ни в одном из источников главы не нашлись. Укажите ниже страницу, где читаете.") + " " : "") + L.F("Проверено {0} в {1:HH:mm}.", AgoWords(when, DateTime.Now), when) + (_mangaSilent.Count > 0 ? " " + L.F("Не ответили: {0}.", string.Join(", ", _mangaSilent)) : "")
            : L.T("Кнопка спросит MangaDex, MangaUpdates и страницу, где вы читаете.");
        said.Margin = new Thickness(0, 4, 0, 0);
        all.Children.Add(said);
        return all;
    }

    // ================================================================ finding titles

    private CancellationTokenSource? _findStop;

    private UIElement MangaAdd()
    {
        var words = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 34, MaxLength = 90, Text = _funAddWords };
        bool at_once = _funAddWords.Length > 0;
        _funAddWords = "";
        var results = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var find = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Найти"), Padding = new Thickness(18, 7, 18, 7), Margin = new Thickness(8, 0, 0, 0), Focusable = false };
        async void Find()
        {
            var q = words.Text.Trim();
            if (q.Length < 2) { words.Focus(); return; }
            _findStop?.Cancel();
            var stop = _findStop = new CancellationTokenSource();
            results.Children.Clear();
            results.Children.Add(SettingsHint(L.T("Ищу в Shikimori, MangaDex, AniList и MangaBaka…")));
            Remeasure();
            MangaSources.Answer a;
            try { a = await Task.Run(() => Catalogues.SearchAsync(q, stop.Token)); }
            catch (OperationCanceledException) { return; }
            if (stop.IsCancellationRequested || _funView != "add") return;
            results.Children.Clear();
            foreach (var f in a.Found.Take(14)) results.Children.Add(FoundRow(f, stop.Token));
            if (a.Found.Count == 0)
            {
                results.Children.Add(SettingsHint(a.Silent.Count == 4 ? L.T("Ни один каталог не ответил: проверьте интернет.") : L.T("Ничего не нашлось. Попробуйте английское или оригинальное название.")));
                results.Children.Add(ByHand(q));
            }
            else results.Children.Add(new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Children = { new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Text = L.T("Данные: Shikimori, MangaDex, AniList, MangaBaka.") + (a.Silent.Count > 0 ? " " + L.F("Не ответили: {0}.", string.Join(", ", a.Silent)) : "") }, ByHand(q) } });
            Remeasure();
        }
        find.Click += (_, _) => Find();
        words.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Find(); } };
        DockPanel.SetDock(find, Dock.Right);
        var search = SettingsTile(L.T("НАЙТИ ПО НАЗВАНИЮ"), new DockPanel { Children = { find, AtelierPlaceholder(words, L.T("Русское, английское или оригинальное название")) } }, results);

        // ---- a list kept elsewhere
        string site = "shikimori";
        var nick = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 34, MaxLength = 120 };
        var said = SettingsHint(L.T("Нужен только ник: читается открытый список, входить в аккаунт не нужно. На полку попадут тайтлы, главы и оценки. Ваш список там не меняется."));
        var take = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Взять список"), Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0), Focusable = false };
        take.Click += async (_, _) =>
        {
            if (nick.Text.Trim().Length == 0) { nick.Focus(); return; }
            take.IsEnabled = false;
            said.Text = L.T("Читаю список…");
            try
            {
                string who = nick.Text, where = site;
                var list = await Task.Run(() => Catalogues.ListAsync(where, who, CancellationToken.None));
                if (list == null) said.Text = L.T("Такого ника нет, или его список закрыт.");
                else
                {
                    int fresh = 0;
                    foreach (var one in list)
                    {
                        if (Mangas.Same(one.Title) == null) fresh++;
                        var m = Mangas.Take(one.Title, one.State);
                        m.Read = Math.Max(m.Read, one.Read);
                        if (m.State.Length == 0) m.State = one.State;
                        if (m.Score == 0) m.Score = one.Score;
                    }
                    KeepManga();
                    said.Text = list.Count == 0 ? L.T("Список есть, но манги в нём нет.") : L.F("В списке {0}, новых на полке: {1}.", list.Count, fresh);
                }
            }
            catch (Exception ex)
            {
                Log.Write("manga: list: " + ex.GetType().Name + ": " + ex.Message);
                said.Text = L.T("Сайт не ответил. Попробуйте позже.");
            }
            take.IsEnabled = true;
            Remeasure();
        };
        DockPanel.SetDock(take, Dock.Right);
        var sites = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (id, title) in new[] { ("shikimori", "Shikimori"), ("anilist", "AniList") })
        {
            var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "MangaSite", Content = title, IsChecked = id == site, Margin = new Thickness(0, 0, 4, 0) };
            chip.Checked += (_, _) => site = id;
            sites.Children.Add(chip);
        }
        var import = SettingsTile(L.T("ВЗЯТЬ СВОЙ СПИСОК"), sites, new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { take, AtelierPlaceholder(nick, L.T("Ваш ник или ссылка на профиль")) } }, said);
        Dispatcher.BeginInvoke(() => { if (IsActive) words.Focus(); if (at_once) Find(); }, DispatcherPriority.Input);
        return new StackPanel { Children = { search, import } };
    }

    /// <summary>What no catalogue knows can stand on the shelf too.</summary>
    private Button ByHand(string name) => NoteLink(L.F("Добавить «{0}» без каталога", name), () =>
    {
        var m = Mangas.Take(new MangaFound { Name = name }, "reading");
        KeepManga();
        GoFun(m.Id);
    }, new Thickness(4, 0, 0, 0));

    private FrameworkElement FoundRow(MangaFound f, CancellationToken stop)
    {
        var picture = new Image { Width = 44, Height = 62, Stretch = Stretch.UniformToFill };
        async void Bring()
        {
            foreach (var url in f.Covers.Take(3))
            {
                if (stop.IsCancellationRequested || OffLine) return;
                if (await Catalogues.PictureAsync(url, stop) is { } bytes && await Task.Run(() => CoverArt.Decode(bytes, 88)) is { } b) { picture.Source = b; return; }
            }
        }
        Bring();
        var cover = new Grid { Width = 44, Height = 62, Clip = new RectangleGeometry(new Rect(0, 0, 44, 62), 8, 8), Children = { CoverFace(f.Shown, "", 44), picture }, Margin = new Thickness(0, 0, 12, 0) };
        DockPanel.SetDock(cover, Dock.Left);

        var name = new TextBlock { Text = f.Shown, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Shown };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var facts = new[] { KindName(f.Kind), StageName(f.Stage), f.Year > 0 ? f.Year.ToString() : "", f.Chapters > 0 ? L.F("глав: {0}", f.Chapters) : "" }.Where(x => x.Length > 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (f.Russian.Length > 0 && f.Name.Length > 0 && f.Name != f.Russian) words.Children.Add(new TextBlock { Style = (Style)FindResource("Muted"), Text = f.Name, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });
        words.Children.Add(new TextBlock { Style = (Style)FindResource("Muted"), Text = string.Join(" · ", facts), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Right);
        void Paint()
        {
            buttons.Children.Clear();
            if (Mangas.Same(f) is { } there)
            {
                var open = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("На полке: открыть"), Focusable = false };
                open.Click += (_, _) => GoFun(there.Id);
                buttons.Children.Add(open);
                return;
            }
            foreach (var (state, text) in new[] { ("reading", L.T("Читаю")), ("planned", L.T("В планы")) })
            {
                var b = new Button { Style = (Style)FindResource("ToolChip"), Content = text, Margin = new Thickness(0, 0, 4, 0), Focusable = false };
                b.Click += (_, _) => { AskCover(Mangas.Take(f, state)); KeepManga(); Paint(); };
                buttons.Children.Add(b);
            }
        }
        Paint();
        return new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { cover, buttons, words } };
    }

    // ================================================================ how new chapters are looked for

    private UIElement MangaSetup()
    {
        var languages = new WrapPanel();
        foreach (var (id, name) in new[] { ("ru", L.T("Русский")), ("en", L.T("Английский")), ("uk", L.T("Украинский")), ("es-la", L.T("Испанский")), ("pt-br", L.T("Португальский")), ("vi", L.T("Вьетнамский")) })
        {
            var chip = new CheckBox { Style = (Style)FindResource("ChipToggle"), Content = name, IsChecked = _settings.MangaLanguages.Contains(id), Margin = new Thickness(0, 0, 6, 6) };
            chip.Click += (_, _) =>
            {
                if (chip.IsChecked == true) { if (!_settings.MangaLanguages.Contains(id)) _settings.MangaLanguages.Add(id); }
                else if (_settings.MangaLanguages.Count > 1) _settings.MangaLanguages.Remove(id);
                else chip.IsChecked = true;   // one at least
                _settings.Save();
            };
            languages.Children.Add(chip);
        }
        return new StackPanel
        {
            Children =
            {
                SettingsTile(L.T("ПРОВЕРКА НОВЫХ ГЛАВ"),
                    SettingsChoice(L.T("Проверять"), "MangaEvery", [("0", L.T("Только кнопкой")), ("24", L.T("Раз в день")), ("6", L.T("Каждые 6 часов"))], () => _settings.MangaEvery.ToString(), v => _settings.MangaEvery = int.Parse(v)),
                    SettingsHint(L.T("Спрашивается про то, что вы читаете, и про избранное. О новых главах остров скажет сам. Во время полноэкранной игры он молчит и ничего не проверяет.")),
                    new TextBlock { Style = (Style)FindResource("Body"), Text = L.T("На каких языках искать главы"), Margin = new Thickness(0, 4, 0, 8) }, languages),
                SettingsTile(L.T("ОТКУДА ДАННЫЕ"),
                    SettingsHint(L.T("Названия и обложки: Shikimori, MangaDex, AniList и MangaBaka. Новые главы: MangaDex, MangaUpdates и страница, где вы читаете, если вы её указали. Аккаунты и ключи не нужны.")),
                    SettingsHint(L.T("Сайты получают только название или номер тайтла и имя программы. Полка хранится на этом компьютере."))),
                ShelvesTile(manga: true),
            },
        };
    }
}
