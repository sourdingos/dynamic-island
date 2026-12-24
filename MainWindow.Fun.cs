using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the tab «Развлечения», a shelf of games and one of manga. What both have alike is here: the head with the search, the
/// filters, the covers in rows, and the parts of an opened card (its state, a score out of ten, a note). Games:
/// MainWindow.GameTime.cs (the counting) and MainWindow.GamesPage.cs; manga: MainWindow.MangaPage.cs.
/// </summary>
public partial class MainWindow
{
    private const double CoverWidth = 100, CoverHeight = 138;
    private const int ShelfRows = 4;

    /// <summary>What the page shows: "" the shelf, "add", "setup", or the id of an opened card.</summary>
    private string _funView = "";
    private readonly Dictionary<string, string> _funFilter = new() { ["games"] = "", ["manga"] = "" };
    private string _funWords = "";
    /// <summary>Rows of covers made so far: the rest come with a button.</summary>
    private int _funRows = ShelfRows;

    private bool GamesOpen => _settings.FunPart != "manga";

    // the head stays the same through all of it: what is typed in the search is not lost with each letter
    private readonly StackPanel _funBody = new();
    private TextBox? _funSearch;
    private Button? _funBack;
    private DockPanel? _funTools;
    private TextBlock? _funTitle;
    private StackPanel? _funParts;
    private DieButton? _funDie;
    private Button? _funLook, _funStats, _funAdded;
    /// <summary>Beside the title of a page: what can be done with it.</summary>
    private readonly Border _funEnd = new() { VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Beside the title of the page where titles are added: how many there are now, and a way to them.</summary>
    private void CountAdded()
    {
        if (_funAdded == null) return;
        _funAdded.Visibility = _funView == "add" && _funNew.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _funAdded.Content = L.F("К полке · новых: {0}", _funNew.Count);
    }

    private void OpenFun(string part, string view = "")
    {
        _settings.FunPart = part;
        _funView = view;
        RenderFun();
        _funMade = true;
        // from the open island itself: the pointer is on it, it needn't take the keyboard (with that it wouldn't fold as the pointer leaves)
        if (_mode == Mode.Expanded) TabFun.IsChecked = true; else OpenTab(TabFun);
        _funMade = false;
    }

    /// <summary>The page has just been made: it needn't be made again as it is shown.</summary>
    private bool _funMade;

    private void BuildFunHead()
    {
        if (_funSearch != null) return;
        _funParts = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, name) in new[] { ("games", L.T("Игры")), ("manga", L.T("Манга")) })
        {
            var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "FunPart", Content = name, Tag = id, FontSize = 13, Margin = new Thickness(0, 0, 4, 0) };
            chip.Checked += (_, _) =>
            {
                if (_settings.FunPart == id) return;
                _settings.FunPart = id;
                _settings.Save();
                _funRows = ShelfRows;
                _funSearch!.Clear();
                GoFun("");
            };
            _funParts.Children.Add(chip);
        }
        // from a picture of one title back to its card, from one of the statistics back to them, from those of one game to all of it
        void Back() => GoFun(IsShare(_funView) ? ShareOne.Length > 0 ? ShareOne : !_shareStats ? "" : _shareStatsOne.Length > 0 ? StatsView + ":" + _shareStatsOne : StatsView : StatsOne.Length > 0 ? StatsView : "");
        _funBack = NoteTool("\uE72B", L.T("Назад"), Back, 30);
        _funTitle = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        _funTitle.SetResourceReference(TextBlock.ForegroundProperty, "Fg");

        _funSearch = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, Width = 150, MaxLength = 60 };
        _funSearch.TextChanged += (_, _) => { _funWords = _funSearch.Text.Trim(); _funRows = ShelfRows; if (_funView.Length == 0) FillShelf(); };
        _funDie = new DieButton { Width = 30, Height = 30, ToolTip = L.T("Пусть решит кубик"), Margin = new Thickness(6, 0, 0, 0) };
        _funDie.Clicked += RollForOne;
        _funLook = NoteTool("", L.T("Как показывать полку"), () => ShelfMenu(_funLook!), 30);
        _funLook.Margin = new Thickness(2, 0, 0, 0);
        _funStats = NoteTool("\uE9D2", L.T("Статистика по играм"), () => GoFun(StatsView), 30);
        _funStats.Margin = new Thickness(2, 0, 0, 0);
        var share = NoteTool("\uE72D", L.T("Поделиться картинкой"), () => ShareFrom(_funFilter[GamesOpen ? "games" : "manga"]), 30);
        share.Margin = new Thickness(2, 0, 0, 0);
        var setup = NoteTool("\uE713", L.T("Настройки вкладки"), () => GoFun("setup"), 30);
        setup.Margin = new Thickness(0, 0, 6, 0);
        var add = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Добавить"), Padding = new Thickness(14, 6, 14, 6), Focusable = false };
        add.Click += (_, _) => GoFun("add");
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { AtelierPlaceholder(_funSearch, L.T("Поиск на полке")), _funDie, _funLook, _funStats, share, setup, add } };
        DockPanel.SetDock(tools, Dock.Right);
        _funTools = new DockPanel { Children = { tools, _funParts } };
        DockPanel.SetDock(_funBack, Dock.Left);
        _funAdded = new Button { Style = (Style)FindResource("ToolChip"), Focusable = false, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
        _funAdded.Click += (_, _) => GoFun("");
        DockPanel.SetDock(_funAdded, Dock.Right);
        DockPanel.SetDock(_funEnd, Dock.Right);
        var head = new Grid { Height = 32, Children = { _funTools, new DockPanel { Children = { _funBack, _funAdded, _funEnd, _funTitle } } } };
        FunPage.Children.Add(head);
        FunPage.Children.Add(_funBody);
        FunPage.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (_funView.Length > 0) { e.Handled = true; Back(); }
            else if (_funWords.Length > 0) { e.Handled = true; _funSearch.Clear(); }
        };
    }

    /// <summary>The island was folded and is open again: what was being searched for or read stands as it was; a card and the shelf are drawn anew.</summary>
    private void ShowFunPage()
    {
        if (_funMade) { Remeasure(); return; }
        bool there = _funBody.Children.Count > 0;
        if (there && (_funView is "add" or "setup" || IsShare(_funView) || IsStats(_funView))) { Remeasure(); return; }
        if (there && _funView.Length > 0) RedrawCard(); else RenderFun();
    }

    /// <summary>Another view of the page, coming in from its side.</summary>
    private void GoFun(string view)
    {
        bool deeper = view.Length > 0 && _funView.Length == 0;
        _funView = view;
        RenderFun();
        if (FunPage.IsVisible) Reveal(_funBody, 0.985, deeper ? 22 : -22, 0);
    }

    private void RenderFun()
    {
        LeaveFunCard();
        BuildFunHead();
        bool shelf = _funView.Length == 0;
        CountAdded();
        _funLook!.Content = RackSign(RackNow.Id, null);
        _funStats!.Visibility = GamesOpen ? Visibility.Visible : Visibility.Collapsed;
        _funTools!.Visibility = shelf ? Visibility.Visible : Visibility.Collapsed;
        ((UIElement)_funBack!.Parent).Visibility = shelf ? Visibility.Collapsed : Visibility.Visible;
        foreach (RadioButton chip in _funParts!.Children) chip.IsChecked = (string)chip.Tag == (GamesOpen ? "games" : "manga");
        _funBody.Children.Clear();
        _shelfHost = null;
        _funEnd.Child = GamesOpen && IsStats(_funView) ? StatsTools(StatsOne) : null;
        if (!IsShare(_funView)) _shareStats = false;
        UIElement body;
        if (_funView.StartsWith("widget:", StringComparison.Ordinal) && FunShelves.Contains(_funView[7..])) { _funTitle!.Text = L.T("Виджет"); body = WidgetSetup(_funView[7..]); }
        else if (IsShare(_funView)) { _funTitle!.Text = L.T("Поделиться"); body = SharePage(); }
        else if (GamesOpen && IsStats(_funView) && (StatsOne.Length == 0 || Games.Games.Exists(g => g.Id == StatsOne)))
        {
            _funTitle!.Text = StatsOne.Length > 0 ? L.F("Статистика: {0}", Shorten(Games.Games.Find(g => g.Id == StatsOne)!.Name, 34)) : L.T("Статистика по играм");
            body = StatsPage(StatsOne);
        }
        else if (_funView == "setup") { _funTitle!.Text = GamesOpen ? L.T("Как считаются игры") : L.T("Как проверяется манга"); body = GamesOpen ? GamesSetup() : MangaSetup(); }
        else if (_funView == "add") { _funTitle!.Text = GamesOpen ? L.T("Добавить игру") : L.T("Добавить мангу, манхву, книгу"); body = GamesOpen ? GamesAdd() : MangaAdd(); }
        else if (!shelf && GamesOpen && Games.Games.Find(g => g.Id == _funView) is { } game) { _funTitle!.Text = L.T("Игры"); body = GameCard(game); }
        else if (!shelf && !GamesOpen && Mangas.Titles.Find(m => m.Id == _funView) is { } manga) { _funTitle!.Text = L.T("Манга"); body = MangaCard(manga); }
        else if (!shelf) { _funView = ""; RenderFun(); return; }   // it is there no more
        else
        {
            _shelfHost = new StackPanel();
            _funBody.Children.Add(new Border { Margin = new Thickness(0, 10, 0, 0), Child = GamesOpen ? GamesHead() : MangaHead() });
            _funBody.Children.Add(_shelfHost);
            FillShelf();
            return;
        }
        // a long card scrolls, the head stays
        var scroll = new ScrollViewer { MaxHeight = 500, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new Thickness(0, 10, 0, 0), Content = body };
        _funBody.Children.Add(scroll);
        Remeasure();
    }

    /// <summary>Typed in the shelf's search and not found there: what the search for a new one begins with.</summary>
    private string _funAddWords = "";

    /// <summary>In place of a cover: the program's icon on a colour of its own, or the first letters of the name.</summary>
    private FrameworkElement CoverFace(string name, string iconOf, double width = CoverWidth)
    {
        int size = width > 40 ? 256 : 96;
        if (iconOf.Length == 0 || ShellIcons.Known(iconOf, size)) return FaceOf(name, iconOf, width);
        // the letters stand there till Windows has found the icon
        var place = new Grid { Children = { FaceOf(name, "", width) } };
        async void Look()
        {
            if (place.Children.Count == 1 && await ShellIcons.GetAsync(iconOf, size) != null && place.Children.Count == 1) place.Children.Add(FaceOf(name, iconOf, width));
        }
        place.Loaded += (_, _) => Look();
        return place;
    }

    private Border FaceOf(string name, string iconOf, double width)
    {
        var icon = iconOf.Length > 0 ? ShellIcons.Get(iconOf, width > 40 ? 256 : 96) as BitmapSource : null;
        Color main;
        if (icon != null) main = IconArt.Of(icon).Main;
        else
        {
            // the same name has the same colour each time
            int n = 17;
            foreach (char ch in name) n = unchecked(n * 31 + ch);
            main = ColorTools.FromHsv((n & 0x7fffffff) % 360, 0.5, 0.75);
        }
        var (h, s, _) = ColorTools.ToHsv(main);
        var ground = new LinearGradientBrush(ColorTools.FromHsv(h, Math.Min(0.75, s), 0.46), ColorTools.FromHsv(h, Math.Min(0.8, s), 0.17), 90);
        ground.Freeze();
        FrameworkElement inside = icon != null ? new Image { Source = icon, Width = width * 0.52, Height = width * 0.52 }
            : new TextBlock { Text = Letters(name), FontSize = width * 0.3, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("DisplayFont"), Foreground = new SolidColorBrush(Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF)) };
        inside.HorizontalAlignment = HorizontalAlignment.Center;
        inside.VerticalAlignment = VerticalAlignment.Center;
        if (icon == null) return new Border { Background = ground, Child = inside };
        // the icon's own colours behind it, out of focus: a copy of a few points, stretched
        RenderOptions.SetBitmapScalingMode(inside, BitmapScalingMode.HighQuality);
        var haze = new Image { Source = new TransformedBitmap(icon, new ScaleTransform(9.0 / icon.PixelWidth, 9.0 / icon.PixelHeight)), Stretch = Stretch.Fill, Opacity = 0.75, Margin = new Thickness(-width * 0.2) };
        RenderOptions.SetBitmapScalingMode(haze, BitmapScalingMode.HighQuality);
        return new Border { Background = ground, ClipToBounds = true, Child = new Grid { Children = { haze, inside } } };
    }

    /// <summary>"Hollow Knight" → "HK", "Ведьмак 3" → "В3", "Hades" → "Ha".</summary>
    internal static string Letters(string name)
    {
        var words = name.Split([' ', ':', '-', '–', '—', '_', '.', ','], StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).ToList();
        return words.Count == 0 ? "?" : words.Count > 1 ? char.ToUpper(words[0][0]).ToString() + char.ToUpper(words[1][0]) : words[0].Length > 1 ? char.ToUpper(words[0][0]).ToString() + char.ToLower(words[0][1]) : words[0].ToUpper();
    }

    // ================================================================ parts of an opened card

    /// <summary>What was typed in the card that is being left is kept.</summary>
    private Action? _funKeep;

    private void LeaveFunCard()
    {
        _funKeep?.Invoke();
        _funKeep = null;
    }

    /// <summary>The cover on the left, all the rest beside it.</summary>
    private Grid CardFrame(string cover, FrameworkElement face, UIElement under, UIElement beside)
    {
        const double w = 138, h = 190;
        var left = new StackPanel { Width = w, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top, Children = { Thumb(cover, face, w, h, 14), under } };
        var frame = new Grid();
        frame.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        frame.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        frame.Children.Add(left);
        Grid.SetColumn(beside, 1);
        frame.Children.Add(beside);
        return frame;
    }

    /// <summary>The states in a row, one of them on; the one that is on, clicked again, goes off.</summary>
    private WrapPanel StateChoice(string[] states, Func<string> now, Action<string> set)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        void Paint()
        {
            foreach (Button b in row.Children)
            {
                var id = (string)b.Tag;
                bool on = id == now();
                var c = Theme.Parse(StateColor(id)) ?? Colors.Gray;
                b.Background = on ? new SolidColorBrush(Color.FromArgb(0x40, c.R, c.G, c.B)) : Brushes.Transparent;
                if (on) b.BorderBrush = new SolidColorBrush(Color.FromArgb(0xA0, c.R, c.G, c.B)); else b.SetResourceReference(Button.BorderBrushProperty, "TrackBg");
            }
        }
        foreach (var id in states)
        {
            var name = id == "finished" ? FinishedName : StateName(id);
            var b = new Button { Style = (Style)FindResource("ToolChip"), Content = StateWords(id, name), Tag = id, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(11, 5, 12, 6), Focusable = false };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => { set(now() == id ? "" : id); Paint(); };
            row.Children.Add(b);
        }
        Paint();
        return row;
    }

    /// <summary>Ten small stars; the last one that is on, clicked again, takes the score away.</summary>
    private FrameworkElement ScoreChoice(Func<int> now, Action<int> set)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
        var number = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), MinWidth = 90 };
        number.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var stars = new List<TextBlock>();
        void Paint(int upTo)
        {
            for (int i = 0; i < stars.Count; i++)
            {
                stars[i].Text = i < upTo ? "\uE735" : "\uE734";
                if (i < upTo) stars[i].Foreground = TintText("#FFD60A"); else stars[i].SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
            }
            number.Text = upTo == 0 ? L.T("без оценки") : L.F("{0} из 10", upTo);
        }
        for (int i = 1; i <= 10; i++)
        {
            int n = i;
            var star = new TextBlock { FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14, Padding = new Thickness(1.5, 4, 1.5, 4), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            star.MouseEnter += (_, _) => Paint(n);
            star.MouseLeftButtonUp += (_, _) => { set(now() == n ? 0 : n); Paint(now()); };
            stars.Add(star);
            row.Children.Add(star);
        }
        row.MouseLeave += (_, _) => Paint(now());
        row.Children.Add(number);
        System.Windows.Automation.AutomationProperties.SetName(row, L.T("Оценка"));
        Paint(now());
        return row;
    }

    /// <summary>A sign that is on or off: a heart, a star.</summary>
    private Button MarkButton(string on, string off, string hex, string tip, Func<bool> now, Action<bool> set)
    {
        Button b = null!;
        void Paint() { b.Content = now() ? on : off; if (now()) b.Foreground = TintText(hex); else b.SetResourceReference(ForegroundProperty, "Fg2"); }
        b = NoteTool(off, tip, () => { set(!now()); Paint(); }, 30);
        b.FontSize = 15;
        Paint();
        return b;
    }

    /// <summary>Words of the user's own on a card. Kept as the field or the card is left.</summary>
    private FrameworkElement CardNote(string hint, Func<string> now, Action<string> set)
    {
        var box = new TextBox { Style = (Style)FindResource("SoftBox"), Text = now(), MinHeight = 34, MaxHeight = 96, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 2000, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
        void Keep() { if (box.Text != now()) set(box.Text.Trim()); }
        box.LostKeyboardFocus += (_, _) => Keep();
        box.TextChanged += (_, _) => Remeasure();
        _funKeep += Keep;
        var field = AtelierPlaceholder(box, hint);
        field.Margin = new Thickness(0, 10, 0, 0);
        return field;
    }

    /// <summary>A button that asks once more before it does what can't be taken back.</summary>
    private Button SureButton(string text, string sure, Action click)
    {
        var b = new Button { Style = (Style)FindResource("GhostPill"), Content = text, Padding = new Thickness(10, 4, 10, 4), FontSize = 11.5, Focusable = false };
        bool asked = false;
        b.Click += (_, _) =>
        {
            if (asked) { click(); return; }
            asked = true;
            b.Content = sure;
            b.Foreground = TintText("#FF6961");
            var back = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            back.Tick += (_, _) => { back.Stop(); asked = false; b.Content = text; b.ClearValue(ForegroundProperty); };
            back.Start();
        };
        return b;
    }

    /// <summary>"сегодня", "вчера", "5 дней назад", "12 марта", "12 марта 2025".</summary>
    internal static string AgoWords(DateTime then, DateTime now)
    {
        int days = (now.Date - then.Date).Days;
        return days <= 0 ? L.T("сегодня") : days == 1 ? L.T("вчера") : days < 7 ? L.F("{0} дн. назад", days) : then.ToString(then.Year == now.Year ? "d MMMM" : "d MMMM yyyy", Loc.Culture);
    }

    /// <summary>The same for a narrow place: "12 мар.", "мар. 2025".</summary>
    private static string AgoShort(DateTime then, DateTime now) => (now.Date - then.Date).Days < 7 ? AgoWords(then, now) : then.ToString(then.Year == now.Year ? "d MMM" : "MM.yyyy", Loc.Culture);

    /// <summary>"45 мин", "2 ч 05 мин", "34 ч": minutes mean nothing beside tens of hours.</summary>
    internal static string PlayTime(long seconds) => seconds >= 36000 ? L.F("{0}\u00A0ч", (seconds + 1800) / 3600) : DayUsage.Spell((int)seconds);

    /// <summary>The same for a narrow place: "2,5 ч".</summary>
    internal static string PlayShort(long seconds) => seconds is >= 3600 and < 36000 ? L.F("{0}\u00A0ч", Math.Round(seconds / 3600.0, 1).ToString("0.#", Loc.Culture)) : PlayTime(seconds);

    // ================================================================ let the die choose

    /// <summary>One of those planned or begun, by chance: the die rolls, its card opens.</summary>
    private void RollForOne()
    {
        string filter = _funFilter[GamesOpen ? "games" : "manga"];
        // what is shown, if the user has chosen a part of the shelf; else what one may want to begin or go on with
        var from = GamesOpen
            ? Games.Show(filter, _funWords).Where(g => filter.Length > 0 || g.State is "planned" or "playing").Select(g => g.Id).ToList()
            : Mangas.Show(filter, _funWords).Where(m => filter.Length > 0 || m.State is "planned" or "reading").Select(m => m.Id).ToList();
        if (from.Count == 0) { ShowToast("\uE897", L.T("Кубику не из чего выбирать"), GamesOpen ? L.T("Отметьте несколько игр «В планах»") : L.T("Отметьте что-нибудь «В планах»"), ms: 3200); return; }
        var id = from[Random.Shared.Next(from.Count)];
        _funDie!.Roll(() => { if (_funView.Length == 0 && FunPage.IsVisible) GoFun(id); });
    }
}
