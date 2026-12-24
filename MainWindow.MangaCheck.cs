using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: «Развлечения» → Манга, what comes from outside: covers, how many chapters there are (every source is asked, the largest number
/// is taken: <see cref="MangaSources"/>), the check by itself and the one notice after it. The internet is asked only for what the
/// reader has just asked for or put on the shelf, or as often as he has said.
/// </summary>
public partial class MainWindow
{
    // ================================================================ covers

    private int _coversAsked;
    private readonly Queue<Manga> _coversWanted = new();
    /// <summary>Those whose cover is on its way, or waits for its turn.</summary>
    private readonly HashSet<string> _coversComing = [];
    /// <summary>When one was last tried: a site that doesn't answer isn't asked at every look at the shelf.</summary>
    private readonly Dictionary<string, DateTime> _coversTried = [];

    /// <summary>A title seen for the first time brings its cover from where it was found, a few at a time. Only while the shelf is looked at.</summary>
    private void AskCover(Manga m)
    {
        if (m.Cover.Length > 0 || m.CoverFrom.Count == 0 || OffLine || !FunPage.IsVisible && !HomePage.IsVisible) return;
        if (_coversTried.TryGetValue(m.Id, out var at) && DateTime.Now - at < TimeSpan.FromMinutes(10) || !_coversComing.Add(m.Id)) return;
        _coversWanted.Enqueue(m);
        while (_coversAsked < 3 && _coversWanted.Count > 0) _ = BringCover(_coversWanted.Dequeue());
    }

    private async Task BringCover(Manga m)
    {
        _coversAsked++;
        _coversTried[m.Id] = DateTime.Now;
        string got = "";
        try
        {
            foreach (var url in m.CoverFrom.ToList())
                if (await Catalogues.PictureAsync(url, CancellationToken.None) is { Length: > 0 } bytes && await Task.Run(() => CoverArt.Keep(m.Id, bytes)) is { Length: > 0 } file) { got = file; break; }
        }
        catch (Exception ex) { Log.Write("manga: cover: " + ex.GetType().Name); }
        _coversAsked--;
        _coversComing.Remove(m.Id);
        // (had none: where to look stays with it, for another time)
        if (got.Length > 0 && Mangas.Titles.Contains(m)) { m.Cover = got; m.CoverFrom = []; KeepManga(); }
        if (FunPage.IsVisible && !GamesOpen) { if (_funView == m.Id && got.Length > 0) RedrawCard(); else RedrawOnShelf(m.Id); }
        if (_coversWanted.Count > 0) _ = BringCover(_coversWanted.Dequeue());
    }

    // ================================================================ how many chapters there are

    private CancellationTokenSource? _mangaStop;
    private (int Done, int Of) _mangaGoes;
    private readonly List<Manga> _mangaNext = [];
    /// <summary>Those being asked about, or waiting for it, and how long ago is long enough to look for one again where it wasn't found.</summary>
    private readonly Dictionary<string, TimeSpan> _mangaAsking = [];
    private List<string> _mangaSilent = [];

    /// <summary>
    /// Asks about these titles, a few at once (each site is still asked one thing after another, at its own pace). Those that come while
    /// others are being asked about go along with them.
    /// </summary>
    /// <param name="again">where a title was not found, it is looked for once more if that was longer ago than this</param>
    /// <param name="first">before those that wait already</param>
    /// <returns>titles with more to read than was known, and how many chapters more (nothing, if they went along with others)</returns>
    private async Task<List<(Manga Title, int More)>> CheckManga(IReadOnlyList<Manga> titles, TimeSpan again, bool first = false)
    {
        var wanted = titles.Where(m => _mangaAsking.TryAdd(m.Id, again)).ToList();
        if (wanted.Count == 0) return [];
        _mangaNext.InsertRange(first ? 0 : _mangaNext.Count, wanted);
        _mangaGoes.Of += wanted.Count;
        if (_mangaStop != null) { MangaMoved(); return []; }
        var stop = _mangaStop = new CancellationTokenSource();
        _mangaSilent = [];
        MangaMoved();
        var news = new List<(Manga, int)>();
        Dictionary<string, MangaFound> anew = [];
        // is it over, how many are there in all: what was found a moment ago needs no second asking
        var old = wanted.Where(m => DateTime.Now - m.Added > TimeSpan.FromMinutes(10)).ToList();
        try { if (old.Count > 0) anew = await Task.Run(() => Catalogues.AnewAsync(old, stop.Token)); } catch (OperationCanceledException) { }
        async Task Ask()
        {
            while (!stop.IsCancellationRequested && _mangaNext.Count > 0)
            {
                var m = _mangaNext[0];
                _mangaNext.RemoveAt(0);
                try { if (await AskAbout(m, anew.GetValueOrDefault(m.Id), stop.Token) is > 0 and var more) news.Add((m, more)); }
                catch (OperationCanceledException) { /* stopped */ }
                catch (Exception ex) { Log.Write("manga: check: " + ex.GetType().Name + ": " + ex.Message); }
                _mangaAsking.Remove(m.Id);
                _mangaGoes.Done++;
                MangaMoved(m);
            }
        }
        await Task.WhenAll(Ask(), Ask(), Ask());
        while (!stop.IsCancellationRequested && _mangaNext.Count > 0) await Ask();   // one that came as the last was done
        _mangaStop = null;
        _mangaNext.Clear();
        _mangaAsking.Clear();
        _mangaGoes = default;
        if (titles.Count > 1 && !stop.IsCancellationRequested) { _settings.MangaAsked = DateTime.Now; _settings.Save(); }
        Mangas.Save();
        MangaMoved();
        return news;
    }

    /// <returns>how many chapters have come out since it was last asked about (that are not read yet)</returns>
    private async Task<int> AskAbout(Manga m, MangaFound? anew, CancellationToken stop)
    {
        double before = Math.Max(m.Newest, m.Read);
        bool known = m.Checked != null;   // asked about for the first time: what it has isn't news
        List<string> languages = [.. _settings.MangaLanguages], off = [.. _settings.MangaOff];
        bool look = m.Looked is not { } last || DateTime.Now - last >= _mangaAsking.GetValueOrDefault(m.Id);
        var c = await Task.Run(() => Catalogues.CheckAsync(m, languages, look, stop, off));   // a page read whole is not for the island's own thread
        if (look && c.Asked.Count > 0) m.Looked = DateTime.Now;   // (one that didn't answer is asked again anyway)
        // whether it is over: a catalogue's word is worth more than MangaUpdates', which means that it is translated to the end
        if (c.More is { } more) Mangas.Learn(m, anew is { Stage.Length: > 0 } ? more with { Stage = "", Chapters = 0 } : more);
        if (anew != null) Mangas.Learn(m, anew);
        // who did not answer now, or knows nothing of it now, is believed as of the last time
        m.News = [.. m.News.Where(n => !off.Contains(n.Source) && (n.Language.Length == 0 || languages.Contains(n.Language)) && c.News.All(x => x.Source != n.Source || x.Language != n.Language)), .. c.News];
        if (c.Asked.Count > 0) m.Checked = DateTime.Now;
        _mangaSilent = [.. _mangaSilent.Union(c.Silent)];
        Mangas.Changed();
        return m.Fresh == 0 || !known ? 0 : Math.Max(0, (int)(Math.Floor(m.Newest) - Math.Floor(before)));
    }

    /// <summary>The check has gone a step on: the line over the shelf, and this title where it stands.</summary>
    private void MangaMoved(Manga? m = null)
    {
        if (GamesOpen || !FunPage.IsVisible) return;
        RefreshFunHead();
        if (m != null) RedrawOnShelf(m.Id);
    }

    /// <summary>Is there anything new in this one? Before those that wait.</summary>
    /// <param name="tell">say at the shelf's foot what came of it</param>
    private async Task AskChapters(Manga m, bool tell = false)
    {
        if (OffLine) return;
        var going = CheckManga([m], TimeSpan.Zero, first: true);
        if (FunPage.IsVisible && !GamesOpen) RedrawOnShelf(m.Id);
        await going;
        while (_mangaAsking.ContainsKey(m.Id)) await Task.Delay(120);   // it went along with others
        if (!FunPage.IsVisible || GamesOpen) return;
        RedrawOnShelf(m.Id);
        if (tell) ShelfSays(L.F("«{0}»: ", m.Name) + (m.Out == 0 ? L.T("главы нигде не нашлись") : L.F("вышло {0}", m.Out) + ", " + (m.Fresh > 0 ? L.F("не прочитано {0}", m.Fresh) : L.T("нового нет"))), null);
    }

    private async void CheckAllManga()
    {
        var titles = Mangas.ToCheck();
        if (titles.Count == 0) { ShowToast("\uE736", L.T("Проверять пока нечего"), L.T("Отметьте то, что читаете, словом «Читаю» или звёздочкой"), ms: 3500); return; }
        await CheckManga(titles, TimeSpan.FromDays(1));
        // those with new chapters come first; unless the reader is down among the others already
        if (FunPage.IsVisible && !GamesOpen && _funView.Length == 0) FillShelf(sameOrder: _shelfScroll?.VerticalOffset > 0);
    }

    /// <summary>
    /// A title was put on the shelf a moment ago: it is seen there whatever part of the shelf was chosen to be shown, its cover comes,
    /// and it is asked at once how many chapters it has.
    /// </summary>
    private void NewOnShelf(Manga m)
    {
        KeepManga();
        ShowNew("manga", m.Id, MangaShelf.Fits(m, _funFilter["manga"]));
        AskCover(m);
        _ = AskChapters(m);
    }

    /// <param name="fits">it belongs to the part of the shelf that is shown</param>
    private void ShowNew(string half, string id, bool fits)
    {
        _funNew.Add(id);
        if (!fits) _funFilter[half] = "";
        if (half == FunHalf && _funWords.Length > 0) _funSearch?.Clear();
    }

    // ================================================================ by itself, and what is said of it

    /// <summary>Every second (from SlowTick): the check by itself, if the reader has asked for it. Never beside a game.</summary>
    private async void WatchManga()
    {
        if (_settings.MangaEvery <= 0 || _slowCount % 60 != 40 || Settings.ReadOnly || App.TestRun || _liveDemo || _gameFront || _mangaStop != null) return;
        if (_settings.MangaAsked is { } last && DateTime.Now - last < TimeSpan.FromHours(_settings.MangaEvery)) return;
        var titles = Mangas.ToCheck();
        if (titles.Count == 0) return;
        _settings.MangaAsked = DateTime.Now;   // without the internet too: again after as many hours, not every minute
        var news = await CheckManga(titles, TimeSpan.FromDays(14));
        if (_shutDown) return;
        if (news.Count > 0) TellOfManga(news);
    }

    /// <summary>What the last notice told of, as long as nobody has looked at it: the next one takes it along.</summary>
    private readonly List<(Manga Title, int More)> _mangaTold = [];
    private NotificationStack.Item? _mangaKept;

    /// <summary>One notice for all of it: how many chapters in how many titles, and under it, unfolded, which ones.</summary>
    private void TellOfManga(List<(Manga Title, int More)> news)
    {
        if (!_settings.MangaNotify) return;
        if (_mangaKept is { } had && HomeMissed.Has(had)) HomeMissed.Forget(had); else _mangaTold.Clear();
        foreach (var (m, more) in news)
        {
            int at = _mangaTold.FindIndex(t => t.Title == m);
            if (at < 0) _mangaTold.Add((m, more)); else _mangaTold[at] = (m, _mangaTold[at].More + more);
        }
        _mangaTold.RemoveAll(t => t.Title.Fresh == 0 || !Mangas.Titles.Contains(t.Title));   // read meanwhile
        if (_mangaTold.Count == 0) return;
        var told = _mangaTold.Select(t => (t.Title, More: Math.Min(t.More, t.Title.Fresh))).OrderByDescending(t => t.Title.Starred).ThenByDescending(t => t.Title.Last ?? t.Title.Added).ToList();
        int chapters = told.Sum(t => t.More);
        var one = told[0].Title;
        string title = told.Count == 1 ? one.Name : L.F("Новых глав: {0}", chapters),
            text = told.Count == 1 ? (chapters == 1 ? L.F("вышла глава {0}", MangaShelf.Number(one.Newest)) : L.F("новых глав: {0}, вышла {1}", chapters, MangaShelf.Number(one.Newest)))
                : L.F("тайтлов: {0} · ", told.Count) + string.Join(", ", told.Take(2).Select(t => t.Title.Name)) + (told.Count > 2 ? " " + L.F("и ещё {0}", told.Count - 2) : "");
        void Seen() { if (_mangaKept is { } kept) HomeMissed.Forget(kept); _mangaKept = null; _mangaTold.Clear(); }
        void Open()
        {
            Seen();
            if (told.Count > 1) { _funFilter["manga"] = "fresh"; _funSearch?.Clear(); }
            OpenFun("manga", told.Count == 1 ? one.Id : "");
        }
        var green = TintText("#30D158");
        _mangaKept = new("\uE736", green, title, text, DateTime.Now, Open);
        HomeMissed.Add(_mangaKept);
        Chime("manga");
        ShowToast("\uE736", title, text, Open, green, ms: 9000, list: () => MangaNewsList(told, Open, Seen));
    }

    /// <summary>The titles of a notice, one under another: a click opens the page it is read on (or the new chapter where it was found).</summary>
    private FrameworkElement MangaNewsList(List<(Manga Title, int More)> told, Action shelf, Action seen)
    {
        var rows = new StackPanel();
        foreach (var (m, more) in told)
        {
            var best = m.News.Where(m.Counts).MaxBy(n => n.Chapter);
            var to = m.Link.Length > 0 ? m.Link : best?.Link ?? "";
            var name = new TextBlock { Text = m.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var line = new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11, Text = L.F("вышла {0}, прочитано {1}", MangaShelf.Number(m.Newest), MangaShelf.Number(m.Read)), TextTrimming = TextTrimming.CharacterEllipsis };
            var cover = Thumb(m.Cover, CoverFace(m.Name, "", 28), 28, 39, 6);
            DockPanel.SetDock(cover, Dock.Left);
            var badge = new Border { CornerRadius = new CornerRadius(9), Height = 18, MinWidth = 24, Padding = new Thickness(6, 0, 6, 1), Background = TintText("#30D158"), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "+" + more, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            DockPanel.SetDock(badge, Dock.Right);
            var light = Hovered(9);
            var row = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = to.Length > 0 ? L.F("Открыть {0}", MangaSources.HostOf(to)) : L.T("Открыть карточку"), Children = { light, new DockPanel { Margin = new Thickness(6, 4, 8, 4), Children = { cover, badge, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0), Children = { name, line } } } } } };
            System.Windows.Automation.AutomationProperties.SetName(row, m.Name + ", +" + more);
            UnderPointer(row, light);
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (_justDragged) return;
                seen();
                SetMode(Mode.Compact);
                if (to.Length > 0) OpenPage(to); else OpenFun("manga", m.Id);
            };
            rows.Children.Add(row);
        }
        var all = NoteLink(L.T("Открыть на полке"), () => { SetMode(Mode.Compact); shelf(); });
        var off = NoteLink(L.T("Больше не сообщать"), () => { _settings.MangaNotify = false; _settings.Save(); seen(); SetMode(Mode.Compact); });
        off.ToolTip = L.T("Вернуть можно в настройках: «Уведомления» или шестерёнка на полке манги");
        DockPanel.SetDock(off, Dock.Right);
        off.HorizontalAlignment = HorizontalAlignment.Right;
        return new StackPanel { Children = { new ScrollViewer { MaxHeight = 47 * 5 + 20, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = rows }, new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { off, all } } } };
    }

    // ================================================================ settings: the same rows in «Уведомления» and on the shelf's own page

    /// <param name="where">the page they are for (chips of one group would switch each other off)</param>
    private UIElement[] MangaCheckRows(string where) =>
    [
        SettingsChoice(L.T("Проверять"), "MangaEvery" + where, [("0", L.T("Только кнопкой")), ("24", L.T("Раз в день")), ("6", L.T("Каждые 6 часов"))], () => _settings.MangaEvery.ToString(), v => _settings.MangaEvery = int.Parse(v)),
        SettingsSwitch(L.T("Сообщать о новых главах"), () => _settings.MangaNotify, v => _settings.MangaNotify = v),
        SettingsHint(L.T("Проверяется то, что вы читаете, и избранное. После проверки приходит одно уведомление на всё: сколько новых глав и в скольких тайтлах; нажмите на него, и развернётся список. Во время полноэкранной игры остров молчит и ничего не проверяет.")),
    ];
}
