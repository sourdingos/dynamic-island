using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: shelves of «Развлечения» as widgets, on Home and on the desktop: covers of the games to start or to keep an eye on, one game
/// large, covers of what is being read. What stands on each is the user's choice: titles picked by hand, or those of one kind; so is
/// what a click does and what is written under a cover. They lay themselves out in whatever room they are given.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] FunShelves = ["gameshelf", "gameone", "mangashelf"];

    /// <summary>What this widget shows: as the user chose it, or as it comes.</summary>
    private FunWidget FunOf(string id) => _settings.FunWidgets.TryGetValue(id, out var own) ? own : new FunWidget { Show = id == "mangashelf" ? "reading" : "last" };

    private void KeepFun(string id, Action<FunWidget> change)
    {
        var w = FunOf(id);
        change(w);
        _settings.FunWidgets[id] = w;
        _settings.SaveSoon();
    }

    /// <summary>The titles a widget shows, the first first. Those picked by hand that are gone since are left out.</summary>
    private List<OnShelf> FunTitles(string id)
    {
        var w = FunOf(id);
        if (id == "mangashelf")
        {
            var all = w.Show switch
            {
                "picked" => w.Picked.Select(p => Mangas.Titles.Find(m => m.Id == p)).OfType<Manga>().ToList(),
                "all" => Mangas.Show("", ""), _ => Mangas.Show(w.Show, ""),
            };
            return all.ConvertAll(OnShelfOf);
        }
        var games = w.Show switch
        {
            "picked" => w.Picked.Select(p => Games.Games.Find(g => g.Id == p && !g.Ignored)).OfType<Game>().ToList(),
            "last" => Games.Show("", "").Where(g => g.Last != null).ToList(), "all" => Games.Show("", ""), _ => Games.Show(w.Show, ""),
        };
        return games.ConvertAll(OnShelfOf);
    }

    /// <summary>The room of the widget that is being built, in its own measure.</summary>
    private Size Room() => _buildRoom ?? (SizeOf(_buildShape) is var (w, h) ? new Size(w, h) : default);

    // ================================================================ covers in rows

    /// <summary>
    /// How covers stand in this room: all of them, as large as they can be, if they can still be seen well; otherwise the way that fills the
    /// room best, with a preference for more of them. A name stands under them only where it can be read.
    /// </summary>
    /// <param name="under">the height a name takes; 0: none wanted</param>
    internal static (int Rows, int Cols, double Wide, bool Named) ShelfLayout(double w, double h, int count, double under, double gap = 8)
    {
        const double ratio = CoverHeight / CoverWidth, readable = 58, good = 64;
        count = Math.Max(1, count);
        double alone = Math.Min(w, h / ratio), least = Math.Min(46, alone);
        (int, int, double, bool) best = (1, 1, alone, false);
        (int, double) top = default;
        foreach (bool named in under > 0 ? new[] { true, false } : [false])
        {
            double worth = named || under == 0 ? 1 : 0.86;
            for (int rows = 1; rows <= Math.Min(count, 12); rows++)
            {
                double tall = (h - gap * (rows - 1)) / rows - (named ? under : 0);
                for (int cols = 1; cols <= Math.Min(count, 40); cols++)
                {
                    double wide = Math.Min((w - gap * (cols - 1)) / cols, tall / ratio);
                    if (wide < (named ? readable : least) - 0.001) break;
                    if (rows > 1 && rows * cols - count >= cols) continue;   // a row would stay empty
                    int seen = Math.Min(count, rows * cols);
                    (int, double) rank = seen == count ? (wide >= good && worth == 1 ? 2 : 1, wide * worth) : (0, Math.Pow(seen, 1.4) * wide * (wide * ratio + (named ? under : 0)) * worth);
                    if (rank.CompareTo(top) > 0) (best, top) = ((rows, cols, wide, named), rank);
                }
            }
        }
        return best;
    }

    private Action CoversWidget(Grid body, string id)
    {
        var room = Room();
        body.Margin = new Thickness(room.Height < 90 ? 8 : 11);
        double w = room.Width - body.Margin.Left * 2, h = room.Height - body.Margin.Top * 2;
        var stage = new Grid();
        body.Children.Add(stage);
        AddGear(body, id);
        string last = "-";
        return () =>
        {
            var o = FunOf(id);
            var all = FunTitles(id);
            var (rows, cols, wide, named) = ShelfLayout(w, h, all.Count, o.Under == "none" ? 0 : 18);
            var seen = all.Take(rows * cols).ToList();
            var key = o.Click + o.Under + string.Join("|", seen.Select(c => c.Id + c.Name + c.Cover + c.Badge + (o.Under == "time" ? c.Line : "") + c.Mark));
            if (key == last) return;
            last = key;
            stage.Children.Clear();
            if (seen.Count == 0) { stage.Children.Add(EmptyWidget(id)); return; }
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            for (int r = 0; r * cols < seen.Count; r++)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, r == 0 ? 0 : 8, 0, 0) };
                foreach (var c in seen.Skip(r * cols).Take(cols)) line.Children.Add(WidgetCover(id, c, o, wide, named, last: line.Children.Count == Math.Min(cols, seen.Count - r * cols) - 1));
                // a row that isn't full stands under the first ones
                if (r > 0 && seen.Count - r * cols < cols) { line.HorizontalAlignment = HorizontalAlignment.Left; line.Margin = new Thickness((w - cols * wide - (cols - 1) * 8) / 2, 8, 0, 0); }
                lines.Children.Add(line);
            }
            stage.Children.Add(lines);
        };
    }

    /// <summary>A cover in a widget: a click does what was chosen, the sign that comes under the pointer the other thing.</summary>
    private FrameworkElement WidgetCover(string id, OnShelf c, FunWidget o, double wide, bool named, bool last)
    {
        double high = wide * CoverHeight / CoverWidth, r = Math.Clamp(wide * 0.12, 6, 14);
        bool tiny = wide < 46;
        var picture = new Image { Width = wide, Height = high, Stretch = Stretch.UniformToFill };
        picture.Loaded += (_, _) => { if (picture.Source == null) CoverArt.Show(picture, c.Cover, wide); };
        var cover = new Grid { Width = wide, Height = high, Clip = new RectangleGeometry(new Rect(0, 0, wide, high), r, r), Children = { c.Face(wide), picture }, Background = Brushes.Transparent };
        if (c.Badge.Length > 0)
            cover.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(tiny ? 3 : 5), CornerRadius = new CornerRadius(8), MinWidth = 16, Height = tiny ? 14 : 16, Padding = tiny ? new Thickness(3, 0, 3, 0.5) : new Thickness(5, 0, 5, 1), Background = TintText("#30D158"), Child = new TextBlock { Text = c.Badge, FontSize = tiny ? 9 : 10.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        bool starts = o.Click == "start" && c.Start != null;
        Action open = () => OpenFun(id == "mangashelf" ? "manga" : "games", c.Id);
        var (sign, tip, other) = starts ? ("\uE946", L.T("Открыть карточку"), open) : c.Quick is { } q ? q : ("", "", open);
        if (sign.Length > 0 && wide >= 44)
        {
            bool glyph = sign[0] >= 0xE000;
            var button = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x16, 0x16, 0x1A)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(5), Opacity = 0, ToolTip = tip, Cursor = Cursors.Hand,
                Child = new TextBlock { Text = sign, FontSize = glyph ? 11 : 12, FontWeight = glyph ? FontWeights.Normal : FontWeights.SemiBold, FontFamily = glyph ? (FontFamily)FindResource("IconFont") : FontFamily, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            System.Windows.Automation.AutomationProperties.SetName(button, tip + ": " + c.Name);
            button.MouseLeftButtonDown += (_, e) => e.Handled = true;
            button.MouseLeftButtonUp += (_, e) => { e.Handled = true; other(); };
            cover.Children.Add(button);
            cover.MouseEnter += (_, _) => Fade(button, 1, 120, 0);
            cover.MouseLeave += (_, _) => Fade(button, 0, 160, 0);
        }
        var one = new StackPanel { Width = wide, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, last ? 0 : 8, 0), ToolTip = starts ? L.T("Играть") + ": " + c.Name : c.Name, Children = { cover } };
        if (named) { var words = W(o.Under == "time" ? c.Line : c.Name, 10.5, null, o.Under == "time" ? Dim : null); words.Margin = new Thickness(1, 3, 1, 0); words.Height = 15; one.Children.Add(words); }
        System.Windows.Automation.AutomationProperties.SetName(one, c.Name);
        Clickable(one, starts ? c.Start! : open);
        return one;
    }

    /// <summary>A click on it does this, and never what the widget itself does.</summary>
    private void Clickable(FrameworkElement e, Action click)
    {
        bool pressed = false;
        e.MouseLeftButtonDown += (_, a) => { a.Handled = true; pressed = true; };
        e.MouseLeave += (_, _) => pressed = false;
        e.MouseLeftButtonUp += (_, a) => { a.Handled = true; if (pressed && !_justDragged && !_widgetsEditing) click(); pressed = false; };
    }

    private FrameworkElement EmptyWidget(string id)
    {
        bool manga = id == "mangashelf", none = manga ? Mangas.Titles.Count == 0 : Games.Games.All(g => g.Ignored);
        var words = W(none ? (manga ? L.T("Здесь встанут обложки того, что вы читаете.") : L.T("Здесь встанут обложки ваших игр.")) : L.T("Пока пусто: выберите, что показывать."), 12, null, Dim);
        words.TextWrapping = TextWrapping.Wrap; words.TextAlignment = TextAlignment.Center;
        var go = Pill(none ? L.T("Добавить") : L.T("Выбрать"), () => OpenFun(manga ? "manga" : "games", none ? "add" : "widget:" + id));
        go.Padding = new Thickness(12, 0, 12, 0); go.HorizontalAlignment = HorizontalAlignment.Center; go.Margin = new Thickness(0, 8, 0, 0);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { words, go } };
    }

    /// <summary>The small wheel in a widget's corner, seen under the pointer: what it shows is chosen on a page of «Развлечения».</summary>
    private void AddGear(Grid body, string id)
    {
        var gear = WKey(Glyph("\uE713", 11), new SolidColorBrush(Color.FromArgb(0xD8, 0x16, 0x16, 0x1A)), null, () => OpenFun(id == "mangashelf" ? "manga" : "games", "widget:" + id), 24, 24, name: L.T("Что показывать"));
        ((TextBlock)gear.Tag).Foreground = Brushes.White;
        gear.HorizontalAlignment = HorizontalAlignment.Right; gear.VerticalAlignment = VerticalAlignment.Top; gear.Margin = new Thickness(0, -4, -4, 0); gear.Opacity = 0;
        Panel.SetZIndex(gear, 5);
        body.Children.Add(gear);
        body.Background = Brushes.Transparent;
        body.MouseEnter += (_, _) => Fade(gear, 1, 140, 0);
        body.MouseLeave += (_, _) => Fade(gear, 0, 200, 0);
    }

    // ================================================================ one game

    /// <summary>One game, large: its cover, how much of it there is, where one has stopped, and «Играть».</summary>
    private Action GameOneWidget(Grid body)
    {
        var room = Room();
        bool strip = room.Height < 100 && room.Width > room.Height * 1.8;                       // a low one: all in a line
        bool poster = !strip && room.Width < room.Height * 1.25 && room.Width < 260;           // no room for words beside the cover: they are on it
        body.Margin = new Thickness(poster ? 0 : strip ? 9 : 14);
        var stage = new Grid();
        body.Children.Add(stage);
        AddGear(body, "gameone");
        string last = "-";
        return () =>
        {
            var c = FunTitles("gameone").FirstOrDefault();
            var g = c == null ? null : Games.Games.Find(x => x.Id == c.Id);
            bool now = g != null && _gameClock?.Now?.Game == g;
            var key = g == null ? "" : string.Join("|", g.Id, g.Name, g.Cover, g.Icon, g.State, g.Note, g.Total() / 60, now, Games.In(DateTime.Today, 7, g) / 60);
            if (key == last) return;
            last = key;
            stage.Children.Clear();
            if (g == null || c == null) { stage.Children.Add(EmptyWidget("gameone")); return; }
            Action open = () => OpenFun("games", g.Id);
            var play = CanStart(g) && !now ? Pill(poster ? Glyph("\uE768", 12, Brushes.White) : (object)L.T("Играть"), () => StartGame(g), poster ? new SolidColorBrush(Color.FromArgb(0xD8, 0x16, 0x16, 0x1A)) : null, poster ? 34 : double.NaN, poster ? 34 : 30) : null;
            if (play != null) System.Windows.Automation.AutomationProperties.SetName(play, L.T("Играть") + ": " + g.Name);
            string time = now ? L.T("играете сейчас") : g.Total() >= 60 ? PlayShort(g.Total()) + (g.Last is { } at ? " · " + AgoShort(at, DateTime.Now) : "") : c.Line;
            if (poster)
            {
                var picture = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                picture.Loaded += (_, _) => { if (picture.Source == null) CoverArt.Show(picture, g.Cover, Math.Max(room.Width, room.Height / 1.38)); };
                var shade = new Border { Background = new LinearGradientBrush([new(Color.FromArgb(0, 0, 0, 0), 0.35), new(Color.FromArgb(0xC8, 0, 0, 0), 1)], 90) };
                var name = W(g.Name, 13, FontWeights.SemiBold, Brushes.White);
                var line = W(time, 11, null, new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)));
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, play == null ? 12 : 52, 11) };
                if (room.Width > 100) { words.Children.Add(name); words.Children.Add(line); }
                stage.Children.Add(new Grid { ClipToBounds = true, Children = { c.Face(room.Width), picture, shade, words } });
                if (play != null) { play.HorizontalAlignment = HorizontalAlignment.Right; play.VerticalAlignment = VerticalAlignment.Bottom; play.Margin = new Thickness(0, 0, 9, 9); stage.Children.Add(play); }
            }
            else
            {
                double high = room.Height - body.Margin.Top * 2, wide = Math.Min(high / 1.38, room.Width * 0.42);
                high = wide * 1.38;
                var picture = new Image { Width = wide, Height = high, Stretch = Stretch.UniformToFill };
                picture.Loaded += (_, _) => { if (picture.Source == null) CoverArt.Show(picture, g.Cover, wide); };
                var cover = new Grid { Width = wide, Height = high, Clip = new RectangleGeometry(new Rect(0, 0, wide, high), strip ? 7 : 12, strip ? 7 : 12), Children = { c.Face(wide), picture }, VerticalAlignment = VerticalAlignment.Center };
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(strip ? 10 : 14, 0, 0, 0) };
                DockPanel.SetDock(cover, Dock.Left);
                var inside = new DockPanel { Background = Brushes.Transparent, Children = { cover } };
                stage.Children.Add(inside);
                var less = new List<UIElement>();   // what goes first where there is no room for all of it
                void Say(FrameworkElement what, double over) { what.Margin = new Thickness(0, over, 0, 0); words.Children.Add(what); }
                if (!strip && StateColor(g.State) is { Length: > 0 })
                {
                    var state = StateWords(g.State, StateName(g.State));
                    state.Opacity = 0.85;
                    foreach (var t in state.Children.OfType<TextBlock>()) t.SetResourceReference(TextBlock.ForegroundProperty, "WDim");
                    Say(state, 0);
                    less.Add(state);
                }
                var name = W(g.Name, strip ? 13.5 : 16, FontWeights.SemiBold);
                if (!strip) { name.TextWrapping = TextWrapping.Wrap; name.MaxHeight = 44; }
                Say(name, words.Children.Count > 0 ? 4 : 0);
                Say(W(time, 12, null, Dim), strip ? 1 : 3);
                int week = Games.In(DateTime.Today, 7, g);
                if (week >= 60 && !strip) { var w = W(L.F("за неделю {0}", PlayTime(week)), 12, null, Dim); Say(w, 0); less.Add(w); }
                if (g.Note.Length > 0 && !strip) { var note = W(g.Note, 12); note.TextWrapping = TextWrapping.Wrap; note.MaxHeight = room.Height > 260 ? 80 : 32; Say(note, 7); less.Insert(0, note); }
                if (play != null)
                {
                    play.Padding = new Thickness(16, 0, 16, 0);
                    if (strip) { play.VerticalAlignment = VerticalAlignment.Center; play.Margin = new Thickness(10, 0, 3, 0); DockPanel.SetDock(play, Dock.Right); inside.Children.Add(play); }
                    else { play.HorizontalAlignment = HorizontalAlignment.Left; play.Margin = new Thickness(0, 9, 0, 0); words.Children.Add(play); }
                }
                double beside = room.Width - body.Margin.Left * 2 - wide;
                foreach (var one in less)
                {
                    words.Measure(new Size(Math.Max(1, beside), double.PositiveInfinity));
                    if (words.DesiredSize.Height <= high) break;
                    words.Children.Remove(one);
                }
                inside.Children.Add(words);
            }
            var all = (FrameworkElement)stage.Children[0];
            all.Cursor = Cursors.Hand; all.ToolTip = g.Name;
            Clickable(all, open);
        };
    }

    // ================================================================ choosing what stands there

    private string ShelfName(string id) => WidgetKinds.First(k => k.Id == id).Name;

    /// <summary>A page of «Развлечения» on which one of these widgets is set up.</summary>
    private UIElement WidgetSetup(string id)
    {
        bool manga = id == "mangashelf", one = id == "gameone";
        var page = new StackPanel();
        var picks = new StackPanel();
        (string, string)[] whose = manga
            ? [("reading", L.T("Читаю")), ("fresh", L.T("С новыми главами")), ("starred", L.T("Избранное")), ("loved", L.T("Любимое")), ("planned", L.T("В планах")), ("all", L.T("Все")), ("picked", L.T("Выбранные мной"))]
            : [("last", one ? L.T("Последняя") : L.T("Последние")), .. one ? Array.Empty<(string, string)>() : [("playing", L.T("Прохожу")), ("loved", L.T("Любимые")), ("planned", L.T("В планах")), ("all", L.T("Все"))], ("picked", one ? L.T("Выбранная мной") : L.T("Выбранные мной"))];
        var show = SettingsChoice(L.T("Показывать"), "FunShow", whose, () => FunOf(id).Show, v => { KeepFun(id, w => w.Show = v); Picks(); });
        page.Children.Add(SettingsTile(ShelfName(id).ToUpper(Loc.Culture), one ? [show] : [show,
            SettingsChoice(L.T("Нажатие"), "FunClick", manga ? [("", L.T("Открывает карточку")), ("start", L.T("Открывает страницу, где читаете"))] : [("", L.T("Открывает карточку")), ("start", L.T("Запускает игру"))], () => FunOf(id).Click, v => KeepFun(id, w => w.Click = v)),
            SettingsChoice(L.T("Подпись"), "FunUnder", [("", L.T("Название")), ("time", manga ? L.T("Глава") : L.T("Время в игре")), ("none", L.T("Без подписи"))], () => FunOf(id).Under, v => KeepFun(id, w => w.Under = v))]));
        page.Children.Add(picks);
        page.Children.Add(WhereTile(id));
        Picks();
        return page;

        void Picks()
        {
            picks.Children.Clear();
            Remeasure();
            if (FunOf(id).Show != "picked") return;
            var titles = manga ? Mangas.Show("", "").ConvertAll(OnShelfOf) : Games.Show("", "").ConvertAll(OnShelfOf);
            var tile = titles.Count == 0
                ? SettingsTile(manga ? L.T("ТАЙТЛЫ") : L.T("ИГРЫ"), SettingsHint(L.T("На полке пока ничего нет.")))
                : SettingsTile(manga ? L.T("ТАЙТЛЫ") : L.T("ИГРЫ"), SettingsHint(one ? L.T("Нажмите на игру, которую показывать.") : L.T("Нажимайте в том порядке, в каком они должны стоять.")), TitlePicks(titles, FunOf(id).Picked, one, () => KeepFun(id, _ => { })));
            tile.Margin = new Thickness(0, 10, 0, 0);
            picks.Children.Add(tile);
        }
    }

    /// <summary>Covers picked by a click, numbered in the order of the clicks; or a single one of them.</summary>
    private WrapPanel TitlePicks(List<OnShelf> titles, List<string> picked, bool one, Action changed)
    {
        const double wide = 64, high = 88;
        var rows = new WrapPanel { Margin = new Thickness(0, 6, -8, 0) };
        foreach (var c in titles)
        {
            var picture = new Image { Width = wide, Height = high, Stretch = Stretch.UniformToFill };
            picture.Loaded += (_, _) => { if (picture.Source == null) CoverArt.Show(picture, c.Cover, wide); };
            var front = new Grid { Width = wide, Height = high, Clip = new RectangleGeometry(new Rect(0, 0, wide, high), 9, 9), Children = { c.Face(wide), picture } };
            var number = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var mark = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4), Child = number };
            mark.SetResourceReference(Border.BackgroundProperty, "AccentBlue");
            var frame = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(2), IsHitTestVisible = false };
            frame.SetResourceReference(Border.BorderBrushProperty, "AccentBlue");
            var name = new TextBlock { Text = c.Name, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(1, 3, 1, 0) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            var item = new StackPanel { Width = wide, Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = c.Name, Children = { new Grid { Children = { front, frame, mark } }, name } };
            System.Windows.Automation.AutomationProperties.SetName(item, c.Name);
            item.MouseLeftButtonUp += (_, _) =>
            {
                if (!picked.Remove(c.Id)) { if (one) picked.Clear(); picked.Add(c.Id); }
                Paint();
                changed();
            };
            rows.Children.Add(item);
        }
        Paint();
        return rows;

        void Paint()
        {
            for (int i = 0; i < titles.Count; i++)
            {
                int at = picked.IndexOf(titles[i].Id);
                var item = (StackPanel)rows.Children[i];
                var over = (Grid)item.Children[0];
                over.Children[1].Visibility = over.Children[2].Visibility = at >= 0 ? Visibility.Visible : Visibility.Collapsed;
                item.Opacity = at >= 0 || picked.Count == 0 ? 1 : 0.62;
                ((TextBlock)((Border)over.Children[2]).Child).Text = one ? "✓" : (at + 1).ToString(Loc.Culture);
            }
        }
    }

    /// <summary>Puts the widget on Home (which opens with it chosen, to be sized and moved at once) and on the desktop.</summary>
    private Border WhereTile(string id)
    {
        var row = new WrapPanel();
        void Paint()
        {
            row.Children.Clear();
            bool onHome = _settings.HomeWidgets.ContainsKey(id), onDesk = _settings.DesktopWidgets.Contains(id);
            Add(onHome ? L.T("Показать на главной") : L.T("Поставить на главную"), () =>
            {
                EditHome(true);
                if (!_homeEditing) return;
                if (!onHome) AddToHome(TileKey(id)); else { _homeChosen = TileKey(id); RenderHomeBar(); ShowHomeChoice(); }
            });
            Add(onDesk ? L.T("Убрать с рабочего стола") : L.T("Поставить на рабочий стол"), () => { if (onDesk) RemoveWidget(id, undo: false); else AddWidget(id); Paint(); });
        }
        void Add(string words, Action click)
        {
            var b = new Button { Style = (Style)FindResource("ToolChip"), Content = words, Focusable = false, Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => click();
            row.Children.Add(b);
        }
        Paint();
        var tile = SettingsTile(L.T("ГДЕ ОН СТОИТ"), row, SettingsHint(L.T("На главной размер и место меняются карандашом, на рабочем столе — перетаскиванием и правой кнопкой.")));
        tile.Margin = new Thickness(0, 10, 0, 0);
        return tile;
    }

    /// <summary>In the settings of either half: its widgets, each with its page.</summary>
    private Border ShelvesTile(bool manga)
    {
        var rows = new List<UIElement> { SettingsHint(L.T("Обложки на главной и на рабочем столе: какие тайтлы показывать, что делает нажатие, что написано под обложкой.")) };
        foreach (var id in FunShelves.Where(i => i == "mangashelf" == manga))
        {
            var set = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Настроить"), Focusable = false };
            set.Click += (_, _) => GoFun("widget:" + id);
            DockPanel.SetDock(set, Dock.Right);
            var words = new TextBlock { Text = ShelfName(id), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            words.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            rows.Add(new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { set, words } });
        }
        var tile = SettingsTile(L.T("ВИДЖЕТЫ"), [.. rows]);
        tile.Margin = new Thickness(0, 10, 0, 0);
        return tile;
    }
}
