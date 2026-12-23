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
    private FrameworkElement FunRow(string cover, FrameworkElement face, string name, string line, UIElement? end, string tip, Action click)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0), Children = { W(name, 12.5, FontWeights.SemiBold), W(line, 11, null, Dim) } };
        var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip };
        var thumb = Thumb(cover, face, 24, 33);
        DockPanel.SetDock(thumb, Dock.Left);
        row.Children.Add(thumb);
        if (end != null) { DockPanel.SetDock(end, Dock.Right); row.Children.Add(end); }
        row.Children.Add(words);
        row.MouseLeftButtonDown += (_, e) => e.Handled = true;   // not the widget itself: it opens the tab
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return row;
    }

    /// <summary>A head on the left (or on top), rows beside it: how both widgets are laid out.</summary>
    private static (StackPanel Rows, int Most) FunLayout(Grid body, StackPanel head, WidgetSize size, bool grand)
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
            return (rows, 3);
        }
        rows.Margin = new Thickness(0, 14, 0, 0);
        body.Children.Add(new StackPanel { Children = { head, rows } });
        return (rows, grand ? 9 : 5);
    }

    /// <summary>Time in games today; wider, the last games, a click starts one.</summary>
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
            var key = string.Join("|", top.Select(g => g.Id + g.Cover + g.Total() / 60 + (now?.Game == g)));
            if (key == last) return;
            last = key;
            rows.Children.Clear();
            if (top.Count == 0) { var empty = W(L.T("Игры появятся здесь сами, как только вы поиграете."), 12, null, Dim); empty.TextWrapping = TextWrapping.Wrap; rows.Children.Add(empty); }
            foreach (var g in top)
            {
                var one = g;
                var play = CanStart(g) && now?.Game != g ? Glyph("\uE768", 12, Dim) : null;
                var row = FunRow(g.Cover, GameFaceOf(g, 24), g.Name, PlayShort(g.Total()) + (now?.Game == g ? " · " + L.T("идёт") : g.Last is { } l ? " · " + AgoShort(l, DateTime.Now) : ""), play, CanStart(g) ? L.T("Играть") : g.Name, () => { if (CanStart(one)) StartGame(one); else OpenFun("games", one.Id); });
                row.Margin = new Thickness(0, rows.Children.Count == 0 ? 0 : 6, 0, 0);
                rows.Children.Add(row);
            }
        };
    }

    /// <summary>New chapters; wider, what is being read, and a button for one more read.</summary>
    private Action MangaWidget(Grid body)
    {
        var number = W("", _buildSize == WidgetSize.Small ? 27 : 25, FontWeights.Light, null, big: true);
        number.Margin = new Thickness(-1, 6, 0, 2);
        var under = W("", 11.5, FontWeights.SemiBold, Dim);
        under.TextWrapping = TextWrapping.Wrap;
        var head = new StackPanel { Children = { Caption("\uE736", L.T("Манга"), Acc(0x30, 0xD1, 0x58)), number, under } };
        var (rows, most) = FunLayout(body, head, _buildSize, _buildShape == WidgetSize.Grand);
        string last = "-";
        List<string> order = [];
        return () =>
        {
            int fresh = Mangas.Titles.Sum(m => m.Fresh), titles = Mangas.Titles.Count(m => m.Fresh > 0), reading = Mangas.Titles.Count(m => m.State == "reading");
            number.Text = fresh > 0 ? "+" + fresh : reading.ToString(Loc.Culture);
            under.Text = fresh > 0 ? L.F("новых глав, тайтлов:\u00A0{0}", titles) : reading > 0 ? L.T("читаете, нового нет") : L.T("пока ничего не читаете");
            if (most == 0) return;
            var all = Mangas.Show("", "").Where(m => m.State == "reading" || m.Fresh > 0).ToList();
            // under the pointer the rows stand still: a second «+1» must not go to another title
            if (body.IsMouseOver) all = [.. all.OrderBy(m => order.IndexOf(m.Id) is >= 0 and var at ? at : int.MaxValue)];
            var top = all.Take(most).ToList();
            order = all.ConvertAll(m => m.Id);
            var key = string.Join("|", top.Select(m => m.Id + m.Cover + m.Read + "/" + m.Fresh));
            if (key == last) return;
            last = key;
            rows.Children.Clear();
            if (top.Count == 0) { var empty = W(L.T("Отметьте, что читаете: «Развлечения» → «Манга»."), 12, null, Dim); empty.TextWrapping = TextWrapping.Wrap; rows.Children.Add(empty); }
            foreach (var m in top)
            {
                var one = m;
                var more = Pill(W("+1", 12, FontWeights.SemiBold), () => { Mangas.SetRead(one, Math.Floor(one.Read) + 1, DateTime.Now); Mangas.Save(); }, null, 36, 26);
                more.ToolTip = L.T("Прочитана ещё глава");
                more.VerticalAlignment = VerticalAlignment.Center;
                var row = FunRow(m.Cover, CoverFace(m.Name, "", 24), m.Name, L.F("гл. {0}", MangaShelf.Number(m.Read)) + (m.Fresh > 0 ? " · " + L.F("новых {0}", m.Fresh) : ""), more, m.Link.Length > 0 ? L.T("Открыть страницу, где читаете") : m.Name,
                    () => { if (one.Link.Length > 0) OpenPage(one.Link); else OpenFun("manga", one.Id); });
                row.Margin = new Thickness(0, rows.Children.Count == 0 ? 0 : 6, 0, 0);
                rows.Children.Add(row);
            }
        };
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
