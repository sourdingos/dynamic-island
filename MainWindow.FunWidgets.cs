using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>Own: «Развлечения» outside its tab: two widgets (Home, the desktop) and two small parts for the capsule and its circles.</summary>
public partial class MainWindow
{
    /// <summary>A row of a widget: a small cover, a name, a line under it, something at its end. A click on it does what it is there for.</summary>
    /// <param name="id">the title it is of: the right button opens its menu</param>
    /// <param name="coming">something of it is on its way: a light runs along its cover</param>
    private FrameworkElement FunRow(string cover, FrameworkElement face, string name, string line, UIElement? end, string tip, Action click, string id = "", bool coming = false)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0), Children = { W(name, 12.5, FontWeights.SemiBold), W(line, 11, null, Dim) } };
        var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip };
        var thumb = Thumb(cover, face, 24, 33);
        if (coming) thumb.Children.Add(ComingBar(24));
        if (id.Length > 0) GiveTitleMenu(row, id);
        DockPanel.SetDock(thumb, Dock.Left);
        row.Children.Add(thumb);
        if (end != null) { DockPanel.SetDock(end, Dock.Right); row.Children.Add(end); }
        row.Children.Add(words);
        Clickable(row, click);
        return row;
    }

    /// <summary>A head on the left (or on top), rows beside it: how both widgets are laid out.</summary>
    private (StackPanel Rows, int Most) FunLayout(Grid body, StackPanel head, WidgetSize size, bool grand)
    {
        var rows = new StackPanel();
        if (size == WidgetSize.Small) { body.Children.Add(head); return (rows, 0); }
        if (size == WidgetSize.Medium)
        {
            head.Width = 122;
            rows.VerticalAlignment = VerticalAlignment.Center;
            rows.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(head, Dock.Left);
            body.Children.Add(new DockPanel { Children = { head, rows } });
            return (rows, MoreRows(3, 40));
        }
        rows.Margin = new Thickness(0, 14, 0, 0);
        body.Children.Add(new StackPanel { Children = { head, rows } });
        return (rows, MoreRows(grand ? 9 : 5, 40));
    }

    /// <summary>Time in games today; wider, the last games: a click opens one's card, the sign at its end starts it.</summary>
    private Action GamesWidget(Grid body)
    {
        var total = W("", _buildSize == WidgetSize.Small ? 25 : 22, FontWeights.Light, null, big: true);
        total.Margin = new Thickness(-1, 6, 0, 2);
        var under = W("", 11.5, FontWeights.SemiBold, Dim);
        under.TextWrapping = TextWrapping.Wrap;
        var head = new StackPanel { Children = { Caption("\uE7FC", L.T("Игры"), Acc(0x8E, 0x8C, 0xFF)), total, under } };
        var (rows, most) = FunLayout(body, head, _buildSize, _buildShape == WidgetSize.Grand);
        string last = "-";
        return () =>
        {
            var today = DateTime.Today;
            var now = _gameClock?.Now;
            int day = Games.On(today);
            total.Text = now != null ? DayUsage.Spell((int)now.Seconds) : day < 60 ? L.T("0 мин") : DayUsage.Spell(day);
            under.Text = now != null ? now.Game.Name : day >= 60 ? L.F("сегодня, за неделю {0}", PlayTime(Games.In(today, 7))) : L.T("сегодня не играли");
            if (most == 0) return;
            var top = Games.Show("", "").Where(g => g.Last != null).Take(most).ToList();
            var key = string.Join("|", top.Select(g => g.Id + g.Cover + g.Icon + g.Total() / 60 + (now?.Game == g)));
            if (key == last) return;
            last = key;
            rows.Children.Clear();
            if (top.Count == 0) { var empty = W(L.T("Игры появятся здесь сами, как только вы поиграете."), 12, null, Dim); empty.TextWrapping = TextWrapping.Wrap; rows.Children.Add(empty); }
            foreach (var g in top)
            {
                var one = g;
                FrameworkElement? play = null;
                if (CanStart(g) && now?.Game != g)
                {
                    play = WKey(Glyph("\uE768", 11), null, null, () => StartGame(one), 26, 26, name: L.T("Играть"));
                    play.VerticalAlignment = VerticalAlignment.Center;
                }
                var row = FunRow(g.Cover, GameFaceOf(g, 24), g.Name, PlayShort(g.Total()) + (now?.Game == g ? " · " + L.T("идёт") : g.Last is { } l ? " · " + AgoShort(l, DateTime.Now) : ""), play, g.Name, () => OpenFun("games", one.Id), g.Id);
                row.Margin = new Thickness(0, rows.Children.Count == 0 ? 0 : 6, 0, 0);
                rows.Children.Add(row);
            }
        };
    }

    /// <summary>New chapters and a button that asks for them; wider, what is being read, a button for one more read, and a search for another title.</summary>
    private Action MangaWidget(Grid body)
    {
        bool small = _buildSize == WidgetSize.Small, large = !small && _buildSize != WidgetSize.Medium;
        var number = W("", small ? 27 : 25, FontWeights.Light, null, big: true);
        number.Margin = new Thickness(-1, 6, 0, 2);
        var under = W("", 11.5, FontWeights.SemiBold, Dim);
        under.TextWrapping = TextWrapping.Wrap;
        var again = WKey(Glyph("\uE72C", 12), null, null, () => { if (_mangaStop is { } stop) stop.Cancel(); else CheckAllManga(); }, 28, 28, name: L.T("Обновить всё: спросить о новых главах"));
        Action? turn = null;
        var look = WKey(Glyph("\uE721", 12), null, null, () => turn?.Invoke(), 28, 28, name: L.T("Найти мангу, манхву, книгу"));
        look.Margin = new Thickness(6, 0, 0, 0);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { again } };
        if (!small) tools.Children.Add(look);
        var caption = Caption("\uE736", L.T("Манга"), Acc(0x30, 0xD1, 0x58));
        StackPanel head;
        if (large)
        {
            DockPanel.SetDock(tools, Dock.Right);
            head = new StackPanel { Children = { new DockPanel { Children = { tools, caption } }, number, under } };
        }
        else
        {
            tools.Margin = new Thickness(0, small ? 6 : 9, 0, 0);
            head = new StackPanel { Children = { caption, number, under, tools } };
        }
        var (rows, most) = FunLayout(body, head, _buildSize, _buildShape == WidgetSize.Grand);
        string last = "-";
        List<string> order = [];

        if (small) return Tell;
        // ---- the search, in the place of the rows
        var field = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, MaxLength = 120, FontSize = 12.5 };
        System.Windows.Automation.AutomationProperties.SetName(field, L.T("Название"));
        var results = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var searches = new StackPanel { Children = { AtelierPlaceholder(field, L.T("Название и Enter")), results }, Visibility = Visibility.Collapsed };
        ((Panel)rows.Parent).Children.Add(searches);
        if (rows.Parent is DockPanel) { searches.VerticalAlignment = VerticalAlignment.Center; searches.Margin = rows.Margin; }
        else searches.Margin = rows.Margin;
        CancellationTokenSource? asked = null;
        Action type = () => { };
        field.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Find(); } else if (e.Key == Key.Escape) Search(false); };   // (TypingOn lets go of the keyboard then)
        type = TypingOn(body, field);
        turn = () => Search(searches.Visibility != Visibility.Visible);
        void Search(bool on)
        {
            asked?.Cancel();
            searches.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            rows.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)look.Tag).Text = on ? "\uE711" : "\uE721";
            if (on) { type(); return; }
            field.Clear();
            results.Children.Clear();
        }
        async void Find()
        {
            asked?.Cancel();
            var stop = asked = new CancellationTokenSource();
            var words = field.Text.Trim();
            results.Children.Clear();
            if (words.Length < 2) return;
            // on the shelf already: at once
            foreach (var m in Mangas.Show("", words).Take(Math.Max(1, most / 3)))
            {
                var one = m;
                AddResult(FunRow(m.Cover, CoverFace(m.Name, "", 24), m.Name, L.T("на полке") + " · " + L.F("гл. {0}", MangaShelf.Number(m.Read)), null, m.Name, () => OpenFun("manga", one.Id), m.Id));
            }
            var says = W(L.T("Ищу…"), 11.5, null, Dim);
            says.Margin = new Thickness(0, 6, 0, 0); says.TextWrapping = TextWrapping.Wrap;
            results.Children.Add(says);
            MangaSources.Answer a;
            try { a = OffLine ? new([], []) : await Catalogues.SearchAsync(words, stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Log.Write("manga: search: " + ex.GetType().Name + ": " + ex.Message); a = new([], ["?"]); }
            if (stop.IsCancellationRequested) return;
            results.Children.Remove(says);
            foreach (var f in a.Found.Where(f => Mangas.Same(f) == null).Take(Math.Max(1, most - 1 - results.Children.Count))) AddResult(Offered(f, stop.Token));
            if (results.Children.Count > 0) return;
            says.Text = a.Found.Count == 0 && a.Silent.Count > 0 ? L.T("Каталоги не ответили.") : L.T("Ничего не нашлось.");
            results.Children.Add(says);
        }
        void AddResult(FrameworkElement row)
        {
            row.Margin = new Thickness(0, results.Children.Count == 0 ? 0 : 6, 0, 0);
            results.Children.Add(row);
        }
        FrameworkElement Offered(MangaFound f, CancellationToken stop)
        {
            var face = new Grid { Children = { CoverFace(f.Shown, "", 24) } };
            var facts = string.Join(" · ", new[] { KindName(f.Kind), f.Year > 0 ? f.Year.ToString() : "", f.Chapters > 0 ? L.F("глав: {0}", f.Chapters) : "" }.Where(x => x.Length > 0));
            Border add = null!;
            add = WKey(Glyph("\uE710", 11), null, null, () =>
            {
                if (((TextBlock)add.Tag).Text == "\uE73E") return;
                if (Mangas.Same(f) == null) NewOnShelf(Mangas.Take(f, "reading"));
                ((TextBlock)add.Tag).Text = "\uE73E";
                // the titles come back, the new one first among them: it was put there, and that is what one looks for
                var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
                back.Tick += (_, _) => { back.Stop(); if (asked == null || asked.Token == stop) { Search(false); Tell(); } };
                back.Start();
            }, 26, 26, name: L.T("Поставить на полку: читаю"));
            add.VerticalAlignment = VerticalAlignment.Center;
            var row = FunRow("", face, f.Shown, facts, add, f.Shown, () => { if (Mangas.Same(f) is { } there) OpenFun("manga", there.Id); else { _funAddWords = f.Shown; OpenFun("manga", "add"); } });
            Bring();
            return row;
            async void Bring()
            {
                foreach (var url in f.Covers.Take(2))
                {
                    if (stop.IsCancellationRequested || OffLine) return;
                    byte[]? bytes;
                    try { bytes = await Catalogues.PictureAsync(url, stop); } catch (OperationCanceledException) { return; }
                    if (bytes != null && await Task.Run(() => CoverArt.Decode(bytes, 60)) is { } b) { face.Children.Add(new Image { Source = b, Stretch = Stretch.UniformToFill }); return; }
                }
            }
        }
        return Tell;

        bool Coming(Manga m) => _coversComing.Contains(m.Id) || m.Checked == null && _mangaAsking.ContainsKey(m.Id);

        void Tell()
        {
            int fresh = Mangas.Titles.Sum(m => m.Fresh), titles = Mangas.Titles.Count(m => m.Fresh > 0), reading = Mangas.Titles.Count(m => m.State == "reading");
            bool going = _mangaStop != null;
            number.Text = fresh > 0 ? "+" + fresh : reading.ToString(Loc.Culture);
            under.Text = going ? L.F("проверяю: {0} из {1}", Math.Min(_mangaGoes.Done + 1, _mangaGoes.Of), _mangaGoes.Of) : fresh > 0 ? L.F("новых глав, тайтлов:\u00A0{0}", titles) : reading > 0 ? L.T("читаете, нового нет") : L.T("пока ничего не читаете");
            ((TextBlock)again.Tag).Text = going ? "\uE711" : "\uE72C";
            again.ToolTip = going ? L.T("Остановить проверку") : L.T("Обновить всё: спросить о новых главах");
            if (most == 0) return;
            // one that was put there a moment ago stands first: it is looked for
            var all = Mangas.Show("", "").Where(m => m.State == "reading" || m.Fresh > 0).OrderByDescending(m => DateTime.Now - m.Added < TimeSpan.FromMinutes(5) ? m.Added : DateTime.MinValue).ToList();
            // under the pointer the rows stand still: a second «+1» must not go to another title
            if (body.IsMouseOver) all = [.. all.OrderBy(m => order.IndexOf(m.Id) is >= 0 and var at ? at : int.MaxValue)];
            var top = all.Take(most).ToList();
            order = all.ConvertAll(m => m.Id);
            var key = string.Join("|", top.Select(m => m.Id + m.Cover + m.Read + "/" + m.Fresh + (Coming(m) ? "…" : "")));
            if (key == last) return;
            last = key;
            rows.Children.Clear();
            if (top.Count == 0) { var empty = W(L.T("Отметьте, что читаете: «Развлечения» → «Манга»."), 12, null, Dim); empty.TextWrapping = TextWrapping.Wrap; rows.Children.Add(empty); }
            foreach (var m in top)
            {
                var one = m;
                AskCover(m);
                var more = Pill(W("+1", 12, FontWeights.SemiBold), () => { Mangas.SetRead(one, Math.Floor(one.Read) + 1, DateTime.Now); Mangas.Save(); }, null, 36, 26);
                more.ToolTip = L.T("Прочитана ещё глава");
                more.VerticalAlignment = VerticalAlignment.Center;
                bool asking = m.Checked == null && _mangaAsking.ContainsKey(m.Id);
                var line = asking ? L.T("считаю главы…") : L.F("гл. {0}", MangaShelf.Number(m.Read)) + (m.Fresh > 0 ? " · " + L.F("новых {0}", m.Fresh) : m.Out > m.Read ? " " + L.F("из {0}", m.Out) : "");
                var row = FunRow(m.Cover, CoverFace(m.Name, "", 24), m.Name, line, more, m.Link.Length > 0 ? L.T("Открыть страницу, где читаете") : m.Name,
                    () => { if (one.Link.Length > 0) OpenPage(one.Link); else OpenFun("manga", one.Id); }, m.Id, Coming(m));
                row.Margin = new Thickness(0, rows.Children.Count == 0 ? 0 : 6, 0, 0);
                rows.Children.Add(row);
            }
        }
    }

    // ================================================================ on the capsule and in its circles

    /// <summary>How long the game goes on now; with none, how much there was today.</summary>
    private MiniView.Face GameFace()
    {
        int seconds = _gameClock?.Now is { } s ? (int)s.Seconds : Games.On(DateTime.Today);
        bool now = _gameClock?.Now != null;
        var text = seconds < 60 ? "0" : seconds >= 3600 ? $"{seconds / 3600}:{seconds / 60 % 60:00}" : L.F("{0} м", seconds / 60);
        return new("\uE7FC", text, Dim: seconds < 60, Ink: now ? Color.FromRgb(0x8E, 0x8C, 0xFF) : null);
    }

    private MiniView.Face MangaFace()
    {
        int fresh = Mangas.Titles.Sum(m => m.Fresh);
        return new("\uE736", fresh.ToString(Loc.Culture), fresh == 0 ? "" : fresh > 99 ? "99+" : fresh.ToString(Loc.Culture), Dim: fresh == 0);
    }
}
