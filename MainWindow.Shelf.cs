using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: the shelf itself, whichever half of «Развлечения» is open: covers of three sizes, a list, two lists side by side or a column
/// for each state, in the order the user chose. What is on it stays where it is while something about it changes: only what looks
/// otherwise is drawn anew, so nothing blinks or goes away for a moment. And the menu of a title (the right button), on the shelf and
/// in the widgets.
/// </summary>
public partial class MainWindow
{
    /// <summary>What is seen of a title on the shelf, whichever half it is of.</summary>
    /// <param name="Face">what stands in place of a cover that isn't there</param>
    /// <param name="Share">how far it is read, 0…1 (below 0: no line)</param>
    /// <param name="Quick">what the button on it does under the pointer, and its sign</param>
    private sealed record OnShelf(string Id, string Name, string Line, string Cover, Func<double, FrameworkElement> Face, string State, bool Loved, bool Starred, string Badge, double Share, (string Sign, string Tip, Action Do)? Quick)
    {
        /// <summary>What it is there for: the game started, the page it is read on opened (null: there is no such thing).</summary>
        public Action? Start { get; init; }
        /// <summary>What else would change its look.</summary>
        public string Mark { get; init; } = "";
        /// <summary>Its cover is on the way, or it is being asked how many chapters there are.</summary>
        public bool Coming { get; init; }
        public int Score { get; init; }
        /// <summary>All that is seen of it: as long as this stays the same it needn't be drawn anew.</summary>
        public string Looks => string.Join('\n', Name, Line, Cover, State, Loved, Starred, Badge, Share.ToString("0.###", CultureInfo.InvariantCulture), Quick?.Sign, Start != null, Mark, Coming, Score);
    }

    private static string StateColor(string state) => state switch { "playing" or "reading" => "#30D158", "planned" => "#64D2FF", "finished" => "#FFD60A", "dropped" => "#8E8E93", _ => "" };

    private static string StateName(string state) => state switch
    {
        "playing" => L.T("В процессе"), "reading" => L.T("Читаю"), "planned" => L.T("В планах"), "finished" => L.T("Готово"), "dropped" => L.T("Заброшено"), _ => "",
    };

    private string FinishedName => GamesOpen ? L.T("Пройдено") : L.T("Прочитано");

    // ================================================================ how it is laid out

    /// <summary>One way of showing the shelf: how many stand side by side, how wide and how high each is, what is between them, and how many are made at first (more come with a button).</summary>
    private sealed record Rack(string Id, int Columns, double Wide, double High, double Gap, int First);

    // (the page is 640 wide)
    private static readonly Rack[] Racks =
    [
        new("covers", 6, 100, 138, 8, 24), new("large", 4, 151, 208, 12, 12), new("small", 9, 64, 88, 8, 54), new("list", 1, 640, 58, 6, 24), new("pairs", 2, 317, 58, 6, 36), new("states", 4, 154, 0, 8, 12),
    ];

    private static string RackName(string id) => id switch
    {
        "large" => L.T("Крупные обложки"), "small" => L.T("Мелкие обложки"), "list" => L.T("Список"), "pairs" => L.T("Список в две колонки"), "states" => L.T("Колонки по состояниям"), _ => L.T("Обложки"),
    };

    private string FunHalf => GamesOpen ? "games" : "manga";
    private Rack RackNow => Racks.FirstOrDefault(r => r.Id == _settings.ShelfLook.GetValueOrDefault(FunHalf)) ?? Racks[0];
    private string OrderNow => _settings.ShelfOrder.GetValueOrDefault(FunHalf, "");

    private (string Id, string Name)[] Orders => GamesOpen
        ? [("", L.T("Сначала последние")), ("name", L.T("По названию")), ("time", L.T("Больше наиграно")), ("score", L.T("Выше оценка")), ("added", L.T("Недавно добавленные"))]
        : [("", L.T("Сначала последние")), ("name", L.T("По названию")), ("fresh", L.T("Больше новых глав")), ("score", L.T("Выше оценка")), ("added", L.T("Недавно добавленные"))];

    private StackPanel? _shelfHost;
    private ScrollViewer? _shelfScroll;
    /// <summary>What stands on it now: how it looks, and the thing itself.</summary>
    private Dictionary<string, (string Looks, FrameworkElement View)> _onShelf = [];
    private readonly List<Panel> _shelfRows = [];
    /// <summary>How they stand now: one that was just marked read doesn't run away from under the pointer.</summary>
    private List<string> _shelfOrder = [];
    /// <summary>Put on the shelf since it was last seen: they stand first, with a light round them, whatever the order.</summary>
    private readonly HashSet<string> _funNew = [];

    private sealed record Standing(string Id, string State, Func<OnShelf> Make);

    /// <summary>What goes over the shelf, drawn anew: the shelf under it stays where it is.</summary>
    private void RefreshFunHead()
    {
        if (_mode == Mode.Expanded && FunPage.IsVisible && _shelfHost != null && _funBody.Children[0] is Border head) head.Child = GamesOpen ? GamesHead() : MangaHead();
    }

    /// <param name="sameOrder">nothing was chosen anew, only something on it has changed: all stays in its place</param>
    private void FillShelf(bool sameOrder = false)
    {
        if (_shelfHost == null) return;
        var rack = RackNow;
        double seenFrom = sameOrder ? _shelfScroll?.VerticalOffset ?? 0 : 0;
        string filter = _funFilter[FunHalf];
        // only those that are seen are made (a title that is seen may bring its cover from the internet)
        List<Standing> all = GamesOpen
            ? GameShelf.Sorted(Games.Show(filter, _funWords), OrderNow).ConvertAll(g => new Standing(g.Id, g.State, () => OnShelfOf(g)))
            : MangaShelf.Sorted(Mangas.Show(filter, _funWords), OrderNow).ConvertAll(m => new Standing(m.Id, m.State, () => OnShelfOf(m)));
        if (sameOrder)
        {
            var stood = new Dictionary<string, int>();
            foreach (var id in _shelfOrder) stood.TryAdd(id, stood.Count);
            all = [.. all.OrderBy(c => stood.GetValueOrDefault(c.Id, int.MaxValue))];
        }
        else if (_funNew.Count > 0) all = [.. all.OrderByDescending(c => _funNew.Contains(c.Id))];
        _shelfOrder = all.ConvertAll(c => c.Id);

        // those that look as they did are taken over as they are
        foreach (var p in _shelfRows) p.Children.Clear();
        _shelfRows.Clear();
        var before = _onShelf;
        _onShelf = [];
        FrameworkElement View(Standing s)
        {
            var c = s.Make();
            var looks = rack.Id + "\n" + c.Looks;
            var view = before.TryGetValue(s.Id, out var had) && had.Looks == looks ? had.View : Drawn(c, rack);
            _onShelf[s.Id] = (looks, view);
            return view;
        }

        _shelfHost.Children.Clear();
        _shelfHost.Children.Add(ShelfFilters(filter));
        if (all.Count == 0) { _shelfScroll = null; _shelfHost.Children.Add(EmptyShelf()); Remeasure(); return; }
        int most = rack.First + rack.First / ShelfRows * (_funRows - ShelfRows), left = all.Count - most;
        var inside = new StackPanel();
        Panel columns;
        if (rack.Id == "states") (left, columns) = StateColumns(all, most, View);
        else
        {
            columns = new WrapPanel { Margin = new Thickness(0, 0, -rack.Gap, 0) };
            _shelfRows.Add(columns);
            foreach (var s in all.Take(most)) columns.Children.Add(View(s));
        }
        inside.Children.Add(columns);
        if (left > 0)
            inside.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8), Child = NoteLink(L.F("Показать ещё ({0})", left), () => { _funRows += ShelfRows * 2; FillShelf(sameOrder: true); }) });
        _shelfScroll = new ScrollViewer { MaxHeight = 384, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = inside, Margin = new Thickness(0, 2, 0, 0) };
        _shelfHost.Children.Add(new Grid { Children = { _shelfScroll, ShelfWord } });
        if (seenFrom > 0) _shelfScroll.ScrollToVerticalOffset(seenFrom);
        if (_funNew.Count > 0 && FunPage.IsVisible)
        {
            foreach (var id in _funNew) if (_onShelf.TryGetValue(id, out var one)) LightRound(one.View);
            _funNew.RemoveWhere(_onShelf.ContainsKey);
        }
        Remeasure();
    }

    /// <summary>One of them has changed (its cover has come, it was asked about): it alone is drawn anew, where it stands.</summary>
    private void RedrawOnShelf(string id)
    {
        if (_shelfHost == null || _funView.Length > 0 || !_onShelf.TryGetValue(id, out var had) || had.View.Parent is not Panel row) return;
        OnShelf? c = GamesOpen ? Games.Games.Find(g => g.Id == id) is { } g ? OnShelfOf(g) : null : Mangas.Titles.Find(m => m.Id == id) is { } m ? OnShelfOf(m) : null;
        if (c == null) return;
        var rack = RackNow;
        var looks = rack.Id + "\n" + c.Looks;
        if (looks == had.Looks) return;
        var view = Drawn(c, rack);
        int at = row.Children.IndexOf(had.View);
        row.Children.RemoveAt(at);
        row.Children.Insert(at, view);
        _onShelf[id] = (looks, view);
    }

    /// <summary>A light round what has just come, going out.</summary>
    private static void LightRound(FrameworkElement view)
    {
        if (view.Tag is not Border ring) return;
        var a = new DoubleAnimationUsingKeyFrames { KeyFrames = { new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(180)), new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(1400)), new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(2400)) } };
        ring.BeginAnimation(OpacityProperty, a);
    }

    private Border Ring(double round)
    {
        var ring = new Border { CornerRadius = new CornerRadius(round), BorderThickness = new Thickness(2.5), IsHitTestVisible = false, Opacity = 0 };
        ring.SetResourceReference(Border.BorderBrushProperty, "Accent");
        return ring;
    }

    private FrameworkElement Drawn(OnShelf c, Rack rack)
    {
        var view = rack.Id switch { "list" or "pairs" => ShelfRow(c, rack), "states" => ShelfCard(c, rack), _ => ShelfCover(c, rack) };
        System.Windows.Automation.AutomationProperties.SetName(view, c.Name);
        view.Uid = c.Id;
        view.Cursor = Cursors.Hand;
        view.MouseLeftButtonUp += (_, _) => { if (!_justDragged) GoFun(c.Id); };
        GiveTitleMenu(view, c.Id);
        return view;
    }

    // ================================================================ a title, in each of the ways

    /// <summary>A narrow light going to and fro along the foot of a cover: something is on its way.</summary>
    private static Border ComingBar(double width)
    {
        var light = new Border { Width = width * 0.42, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(1.5) };
        light.SetResourceReference(Border.BackgroundProperty, "Accent");
        var move = new TranslateTransform(Services.Motion.Reduced ? width * 0.29 : -width * 0.42, 0);
        light.RenderTransform = move;
        var bar = new Border { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, ClipToBounds = true, Background = new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), Child = light, IsHitTestVisible = false, Uid = "coming" };
        if (Services.Motion.Reduced) return bar;
        // only while it is seen: on a page that is put away it would go on and keep the whole island awake
        bar.IsVisibleChanged += (_, _) =>
        {
            if (!bar.IsVisible) { move.BeginAnimation(TranslateTransform.XProperty, null); return; }
            var a = new DoubleAnimation(-width * 0.42, width, TimeSpan.FromMilliseconds(1100)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(a, 30);
            move.BeginAnimation(TranslateTransform.XProperty, a);
        };
        return bar;
    }

    /// <summary>The cover with what lies on it: how far it is read, or that something is coming; new chapters or the state; a star and a heart.</summary>
    private Grid CoverOf(OnShelf c, double w, double h, double round, bool signs)
    {
        var picture = new Image { Width = w, Height = h, Stretch = Stretch.UniformToFill };
        picture.Loaded += (_, _) => { if (picture.Source == null) Services.CoverArt.Show(picture, c.Cover, w); };
        var front = new Grid { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), round, round), Children = { c.Face(w), picture } };
        if (c.Coming) front.Children.Add(ComingBar(w));
        else if (c.Share >= 0 && signs)
        {
            var line = new Border { Height = 3, Background = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), VerticalAlignment = VerticalAlignment.Bottom };
            line.Child = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = w * Math.Clamp(c.Share, 0, 1), Background = TintText(StateColor(c.State) is { Length: > 0 } s ? s : "#30D158") };
            front.Children.Add(line);
        }
        var rim = new Border { CornerRadius = new CornerRadius(round), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)), IsHitTestVisible = false };
        var cover = new Grid { Width = w, Height = h, Children = { front, rim }, Background = Brushes.Transparent };
        if (!signs) return cover;
        double off = w < 80 ? 4 : 6;
        if (c.Badge.Length > 0) { var b = BadgeOf(c); b.HorizontalAlignment = HorizontalAlignment.Left; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(off); cover.Children.Add(b); }
        else if (StateColor(c.State) is { Length: > 0 } dot)
            cover.Children.Add(new Border { Width = 11, Height = 11, CornerRadius = new CornerRadius(5.5), Background = TintText(dot), BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0x12, 0x12, 0x16)), BorderThickness = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(off), ToolTip = c.State == "finished" ? FinishedName : StateName(c.State) });
        var marks = MarksOf(c, onCover: true);
        marks.HorizontalAlignment = HorizontalAlignment.Right; marks.VerticalAlignment = VerticalAlignment.Top; marks.Margin = new Thickness(0, off, off, 0);
        cover.Children.Add(marks);
        return cover;
    }

    /// <summary>"+3": chapters out and not read.</summary>
    private Border BadgeOf(OnShelf c) => new()
    {
        CornerRadius = new CornerRadius(9), MinWidth = 18, Height = 18, Padding = new Thickness(6, 0, 6, 1), Background = TintText("#30D158"), ToolTip = L.T("Вышли новые главы"),
        Child = new TextBlock { Text = c.Badge, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };

    /// <summary>A star and a heart, if it has them.</summary>
    private StackPanel MarksOf(OnShelf c, bool onCover)
    {
        var marks = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (on, glyph, hex, tip) in new[] { (c.Starred, "\uE735", "#FFD60A", L.T("Избранное")), (c.Loved, "\uEB52", "#FF5C8A", L.T("Любимое")) })
        {
            if (!on) continue;
            var sign = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = onCover ? 9.5 : 12, Foreground = TintText(hex), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            marks.Children.Add(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Margin = new Thickness(marks.Children.Count > 0 ? 2 : 0, 0, 0, 0), Background = onCover ? new SolidColorBrush(Color.FromArgb(0xB0, 0x12, 0x12, 0x16)) : Brushes.Transparent, ToolTip = tip, Child = sign });
        }
        return marks;
    }

    /// <summary>The button that does the usual thing with it: one more chapter is read, the game starts.</summary>
    private Border? QuickOf(OnShelf c, double size, bool onCover)
    {
        if (c.Quick is not { } quick) return null;
        bool glyph = quick.Sign[0] >= 0xE000;
        var sign = new TextBlock { Text = quick.Sign, FontSize = glyph ? 12 : 12.5, FontWeight = glyph ? FontWeights.Normal : FontWeights.SemiBold, FontFamily = glyph ? (FontFamily)FindResource("IconFont") : FontFamily, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var button = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(1), Child = sign, ToolTip = quick.Tip, Cursor = Cursors.Hand };
        if (onCover)
        {
            sign.Foreground = Brushes.White;
            button.Background = new SolidColorBrush(Color.FromArgb(0xD0, 0x16, 0x16, 0x1A));
            button.BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
        }
        else
        {
            sign.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            button.SetResourceReference(Border.BackgroundProperty, "ChipBg");
            button.SetResourceReference(Border.BorderBrushProperty, "TileStroke");
        }
        System.Windows.Automation.AutomationProperties.SetName(button, quick.Tip + ": " + c.Name);
        button.MouseLeftButtonDown += (_, e) => e.Handled = true;
        button.MouseLeftButtonUp += (_, e) => { e.Handled = true; quick.Do(); };
        return button;
    }

    /// <summary>It shows under the pointer only.</summary>
    private static void UnderPointer(FrameworkElement host, UIElement what)
    {
        what.Opacity = 0;
        host.MouseEnter += (_, _) => Fade(what, 1, 120, 0);
        host.MouseLeave += (_, _) => Fade(what, 0, 160, 0);
        host.Unloaded += (_, _) => { what.BeginAnimation(OpacityProperty, null); what.Opacity = 0; };   // it may come back later: not with the button on it
    }

    private FrameworkElement ShelfCover(OnShelf c, Rack r)
    {
        double w = r.Wide, h = r.High, round = Math.Clamp(w * 0.12, 8, 16);
        bool small = w < 80, large = w > 120;
        var cover = CoverOf(c, w, h, round, signs: true);
        cover.RenderTransformOrigin = new Point(0.5, 0.5);
        if (QuickOf(c, small ? 26 : 32, onCover: true) is { } button)
        {
            button.HorizontalAlignment = HorizontalAlignment.Right; button.VerticalAlignment = VerticalAlignment.Bottom; button.Margin = new Thickness(small ? 4 : 6, 0, small ? 4 : 6, small ? 7 : 9);
            cover.Children.Add(button);
            UnderPointer(cover, button);
        }
        var ring = Ring(round);
        cover.Children.Add(ring);
        var card = new StackPanel { Width = w, Margin = new Thickness(0, 0, r.Gap, small ? r.Gap : 12), Background = Brushes.Transparent, Children = { cover }, Tag = ring };
        if (small) card.ToolTip = c.Line.Length > 0 ? c.Name + "\n" + c.Line : c.Name;
        else
        {
            var name = new TextBlock { Text = c.Name, FontSize = large ? 12.5 : 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 6, 2, 0), ToolTip = c.Name };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            card.Children.Add(name);
            card.Children.Add(new TextBlock { Text = c.Line, Style = (Style)FindResource("Muted"), FontSize = large ? 11.5 : 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 1, 2, 0) });
        }
        var lift = new ScaleTransform(1, 1);
        cover.RenderTransform = lift;
        void Lift(double to) { if (Services.Motion.Reduced) return; var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(150)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; lift.BeginAnimation(ScaleTransform.ScaleXProperty, a); lift.BeginAnimation(ScaleTransform.ScaleYProperty, a); }
        card.MouseEnter += (_, _) => Lift(1.035);
        card.MouseLeave += (_, _) => Lift(1);
        card.Unloaded += (_, _) => { lift.BeginAnimation(ScaleTransform.ScaleXProperty, null); lift.BeginAnimation(ScaleTransform.ScaleYProperty, null); };
        return card;
    }

    /// <summary>A light over it under the pointer.</summary>
    private Border Hovered(double round)
    {
        var light = new Border { CornerRadius = new CornerRadius(round), IsHitTestVisible = false };
        light.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        return light;
    }

    /// <summary>One line of the list: the cover, the name and how things stand with it, what may be done.</summary>
    private FrameworkElement ShelfRow(OnShelf c, Rack r)
    {
        bool wide = r.Wide > 400;
        var cover = CoverOf(c, 32, 44, 6, signs: false);
        DockPanel.SetDock(cover, Dock.Left);

        var name = new TextBlock { Text = c.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var state = c.State == "finished" ? FinishedName : StateName(c.State);
        var line = StateWords(c.State, c.Line.Length == 0 ? state : wide && state.Length > 0 && !string.Equals(state, c.Line, StringComparison.CurrentCultureIgnoreCase) ? state + " · " + c.Line : c.Line);
        foreach (var t in line.Children.OfType<TextBlock>()) { t.FontSize = 11.5; t.SetResourceReference(TextBlock.ForegroundProperty, "Fg2"); }
        line.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 8, 0), Children = { name, line } };

        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(end, Dock.Right);
        // in the wide list each of these has a column of its own, so they stand under one another
        void Say(FrameworkElement? what, double column, HorizontalAlignment side = HorizontalAlignment.Center)
        {
            if (what == null && !wide) return;
            if (what != null) { what.VerticalAlignment = VerticalAlignment.Center; what.HorizontalAlignment = side; }
            end.Children.Add(wide ? new Border { Width = column, Child = what } : new Border { Margin = new Thickness(0, 0, 7, 0), Child = what });
        }
        if (wide)
        {
            Border? track = null;
            if (c.Share >= 0)
            {
                track = new Border { Width = 96, Height = 4, CornerRadius = new CornerRadius(2), ToolTip = L.F("{0} %", Math.Round(c.Share * 100)) };
                track.SetResourceReference(Border.BackgroundProperty, "TrackBg");
                track.Child = new Border { HorizontalAlignment = HorizontalAlignment.Left, Width = 96 * Math.Clamp(c.Share, 0, 1), CornerRadius = new CornerRadius(2), Background = TintText(StateColor(c.State) is { Length: > 0 } s ? s : "#30D158") };
            }
            if (!GamesOpen) Say(track, 108, HorizontalAlignment.Left);
            var score = c.Score == 0 ? null : new TextBlock { Text = c.Score + "/10", FontSize = 11.5, ToolTip = L.T("Оценка") };
            score?.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
            Say(score, 40);
        }
        var marks = MarksOf(c, onCover: false);
        Say(marks.Children.Count > 0 ? marks : null, 44);
        if (!GamesOpen || !wide) Say(c.Badge.Length > 0 ? BadgeOf(c) : null, 42);
        if (QuickOf(c, 30, onCover: false) is { } button) end.Children.Add(button); else if (wide) end.Children.Add(new Border { Width = 30 });

        var ring = Ring(12);
        var light = Hovered(12);
        var ground = new Border { CornerRadius = new CornerRadius(12), IsHitTestVisible = false };
        ground.SetResourceReference(Border.BackgroundProperty, "TileBg");
        var row = new Grid { Width = r.Wide, Height = r.High, Margin = new Thickness(0, 0, r.Gap, r.Gap), Background = Brushes.Transparent, ToolTip = c.Name, Tag = ring, Children = { ground, light, new DockPanel { Margin = new Thickness(8, 0, 10, 0), Children = { cover, end, words } }, ring } };
        UnderPointer(row, light);
        return row;
    }

    /// <summary>One in a state's column: a small cover and beside it all that has room there.</summary>
    private FrameworkElement ShelfCard(OnShelf c, Rack r)
    {
        var cover = CoverOf(c, 38, 52, 6, signs: false);
        DockPanel.SetDock(cover, Dock.Left);
        var name = new TextBlock { Text = c.Name, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 31, LineHeight = 15.5, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        if (c.Badge.Length > 0)
        {
            var badge = BadgeOf(c);
            (badge.Height, badge.MinWidth, badge.Padding, badge.CornerRadius) = (14, 14, new Thickness(4, 0, 4, 1), new CornerRadius(7));
            ((TextBlock)badge.Child).FontSize = 9.5;
            badge.HorizontalAlignment = HorizontalAlignment.Left; badge.VerticalAlignment = VerticalAlignment.Top; badge.Margin = new Thickness(3);
            cover.Children.Add(badge);
        }
        var line = new TextBlock { Text = c.Line, Style = (Style)FindResource("Muted"), FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Children = { name, line } };
        var ring = Ring(9);
        var light = Hovered(9);
        var card = new Grid { Margin = new Thickness(0, 0, 0, 2), Background = Brushes.Transparent, ToolTip = c.Name, Tag = ring, Children = { light, new DockPanel { Margin = new Thickness(5), Children = { cover, words } }, ring } };
        UnderPointer(card, light);
        if (QuickOf(c, 26, onCover: true) is { } button)
        {
            button.HorizontalAlignment = HorizontalAlignment.Right; button.VerticalAlignment = VerticalAlignment.Bottom; button.Margin = new Thickness(5);
            card.Children.Add(button);
            UnderPointer(card, button);
        }
        return card;
    }

    /// <summary>A column for each state, side by side.</summary>
    /// <returns>how many are not shown yet, and the columns</returns>
    private (int Left, Panel Columns) StateColumns(List<Standing> all, int most, Func<Standing, FrameworkElement> view)
    {
        var states = (GamesOpen ? GameShelf.States : MangaShelf.States).ToList();
        if (all.Exists(s => !states.Contains(s.State))) states.Add("");
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, -8, 8) };
        int left = 0;
        foreach (var state in states)
        {
            var mine = all.FindAll(s => state.Length > 0 ? s.State == state : !states.Contains(s.State) || s.State.Length == 0);
            left += Math.Max(0, mine.Count - most);
            var head = StateWords(state, state.Length == 0 ? L.T("Без отметки") : state == "finished" ? FinishedName : StateName(state));
            foreach (var t in head.Children.OfType<TextBlock>()) { t.FontWeight = FontWeights.SemiBold; t.SetResourceReference(TextBlock.ForegroundProperty, "Fg"); }
            var number = new TextBlock { Text = mine.Count.ToString(Loc.Culture), FontSize = 11, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            number.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
            head.Children.Add(number);
            head.Margin = new Thickness(5, 2, 5, 6);
            var cards = new StackPanel();
            _shelfRows.Add(cards);
            foreach (var s in mine.Take(most)) cards.Children.Add(view(s));
            var column = new StackPanel { Children = { head, cards } };
            if (mine.Count == 0) column.Children.Add(new TextBlock { Style = (Style)FindResource("Muted"), Text = L.T("пусто"), FontSize = 11, Margin = new Thickness(5, 0, 0, 4) });
            var ground = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(5, 6, 5, 5), Margin = new Thickness(0, 0, 8, 0), Child = column };
            ground.SetResourceReference(Border.BackgroundProperty, "TileBg");
            grid.Children.Add(ground);
        }
        return (left, grid);
    }

    // ================================================================ what is chosen to be seen

    private WrapPanel ShelfFilters(string now)
    {
        bool columns = RackNow.Id == "states";   // the states stand there as columns
        (string Id, string Name, int Count)[] all = GamesOpen
            ? [("", L.T("Все"), Games.Games.Count(g => !g.Ignored)), .. GameShelf.States.Select(s => (s, s == "finished" ? FinishedName : StateName(s), Games.Games.Count(g => !g.Ignored && g.State == s))), ("loved", L.T("Любимые"), Games.Games.Count(g => !g.Ignored && g.Loved))]
            : [("", L.T("Все"), Mangas.Titles.Count), ("fresh", L.T("Новые"), Mangas.Titles.Count(m => m.Fresh > 0)), .. MangaShelf.States.Select(s => (s, s == "finished" ? FinishedName : StateName(s), Mangas.Titles.Count(m => m.State == s))),
                ("starred", L.T("Избранное"), Mangas.Titles.Count(m => m.Starred)), ("loved", L.T("Любимое"), Mangas.Titles.Count(m => m.Loved))];
        var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 8) };
        foreach (var (id, name, count) in all)
        {
            if (id != now && (count == 0 && id.Length > 0 || columns && StateName(id).Length > 0)) continue;   // nothing there: nothing to choose
            var words = StateWords(id, id is "loved" or "starred" ? "" : name);
            if (id is "loved" or "starred") words.Children.Insert(0, new TextBlock { Text = id == "loved" ? "\uEB52" : "\uE735", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 11, Foreground = TintText(id == "loved" ? "#FF5C8A" : "#FFD60A"), VerticalAlignment = VerticalAlignment.Center });
            var number = new TextBlock { Text = count.ToString(), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 1, 0, 0) };
            number.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
            words.Children.Add(number);
            words.Margin = new Thickness(-5, 0, -5, 0);   // all of them stand in one line
            var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "FunFilter", Content = words, IsChecked = id == now, Margin = new Thickness(0, 0, 0, 2), Tag = id, ToolTip = id is "loved" or "starred" ? name : null };
            System.Windows.Automation.AutomationProperties.SetName(chip, $"{name}, {count}");
            chip.Checked += (_, _) => { _funFilter[FunHalf] = id; _funRows = ShelfRows; Dispatcher.BeginInvoke(() => FillShelf(), DispatcherPriority.Input); };
            row.Children.Add(chip);
        }
        return row;
    }

    /// <summary>A state's dot and its name.</summary>
    private static StackPanel StateWords(string id, string name)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (StateColor(id) is { Length: > 0 } hex) row.Children.Add(StateDot(hex, 7, new Thickness(0, 1, 6, 0)));
        row.Children.Add(new TextBlock { Text = name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private static Ellipse StateDot(string hex, double size, Thickness margin) => new() { Width = size, Height = size, Fill = TintText(hex), VerticalAlignment = VerticalAlignment.Center, Margin = margin };

    private Border EmptyShelf()
    {
        bool none = GamesOpen ? Games.Games.All(g => g.Ignored) : Mangas.Titles.Count == 0, looked = _funWords.Length > 0, narrowed = _funFilter[FunHalf].Length > 0;
        var words = new TextBlock
        {
            Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Center,
            Text = !none && looked ? L.F("По словам «{0}» на полке ничего нет.", _funWords) : !none ? L.T("Здесь пока пусто: выбрана только часть полки.")
                : GamesOpen ? L.T("Просто играйте: остров сам узнает игру из любого магазина, поставит её сюда и посчитает время. Или добавьте игры сейчас.")
                : L.T("Найдите мангу, манхву, маньхуа или книгу по названию, отметьте, докуда дочитали, и остров подскажет, когда выйдет новая глава."),
        };
        var inside = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { words } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        if (none || looked)
        {
            var add = new Button { Style = (Style)FindResource("AccentPill"), Content = GamesOpen ? L.T("Добавить игры") : L.T("Найти в каталогах"), Padding = new Thickness(16, 7, 16, 7), Focusable = false };
            add.Click += (_, _) => { _funAddWords = _funWords; GoFun("add"); };
            buttons.Children.Add(add);
        }
        if (!none && (looked || narrowed))
        {
            // what is there is only not shown now: a click brings it back
            var whole = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Показать всю полку"), Margin = new Thickness(buttons.Children.Count > 0 ? 8 : 0, 0, 0, 0), Focusable = false };
            whole.Click += (_, _) => ShowWholeShelf();
            buttons.Children.Add(whole);
        }
        if (buttons.Children.Count > 0) inside.Children.Add(buttons);
        return new Border { Style = (Style)FindResource("Tile"), MinHeight = 150, Child = inside };
    }

    /// <summary>No filter and no words: all of it.</summary>
    private void ShowWholeShelf()
    {
        _funFilter[FunHalf] = "";
        if (_funWords.Length > 0) _funSearch!.Clear();   // (it fills the shelf itself)
        else if (_funView.Length == 0) FillShelf();
    }

    /// <summary>The way it is shown and in what order: a menu under the button.</summary>
    private ContextMenu ShelfMenu(FrameworkElement at)
    {
        var menu = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.Bottom };
        void Keep(Dictionary<string, string> where, string what)
        {
            if (what.Length == 0) where.Remove(FunHalf); else where[FunHalf] = what;
            _settings.SaveSoon();
            _funRows = ShelfRows;
            FillShelf();
        }
        foreach (var r in Racks)
        {
            var one = MenuRow(RackName(r.Id), "", () => Keep(_settings.ShelfLook, r.Id == Racks[0].Id ? "" : r.Id), r == RackNow);
            one.Icon = RackSign(r.Id, Brushes.White);
            menu.Items.Add(one);
        }
        menu.Items.Add(new Separator());
        foreach (var (id, name) in Orders) menu.Items.Add(MenuRow(name, "", () => Keep(_settings.ShelfOrder, id), id == OrderNow));
        menu.IsOpen = true;
        return menu;
    }

    /// <summary>The sign of a way of showing the shelf, 16 by 16.</summary>
    private static Path RackSign(string id, Brush? ink)
    {
        (double X, double Y, double W, double H)[] parts = id switch
        {
            "large" => [(0, 1, 7, 14), (9, 1, 7, 14)],
            "small" => [.. from y in new[] { 0.5, 5.9, 11.3 } from x in new[] { 0.0, 4.3, 8.6, 12.9 } select (x, y, 3.1, 4.2)],
            "list" => [.. from y in new[] { 1.0, 6.5, 12.0 } from p in new[] { (0.0, 3.0), (5.0, 11.0) } select (p.Item1, y, p.Item2, 3.0)],
            "pairs" => [.. from y in new[] { 1.0, 6.5, 12.0 } from x in new[] { 0.0, 8.8 } select (x, y, 7.2, 3.0)],
            "states" => [(0, 1, 4.4, 14), (5.8, 1, 4.4, 9), (11.6, 1, 4.4, 5)],
            _ => [.. from y in new[] { 0.5, 8.6 } from x in new[] { 0.0, 5.8, 11.6 } select (x, y, 4.4, 6.9)],
        };
        var shape = new GeometryGroup();
        foreach (var (x, y, w, h) in parts) shape.Children.Add(new RectangleGeometry(new Rect(x, y, w, h), 1, 1));
        shape.Freeze();
        var sign = new Path { Data = shape, Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        if (ink != null) sign.Fill = ink; else { sign.SetResourceReference(Shape.FillProperty, "Fg2"); sign.LayoutTransform = new ScaleTransform(0.86, 0.86); }
        return sign;
    }

    // ================================================================ the menu of a title

    private MenuItem MenuRow(string text, string glyph, Action? click, bool? on = null)
    {
        var item = new MenuItem { Header = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 }, IsCheckable = on != null, IsChecked = on == true };
        if (glyph.Length > 0) item.Icon = new TextBlock { FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14, Text = glyph };
        if (click != null) item.Click += (_, _) => click();
        return item;
    }

    /// <summary>The right button on a title: what is done with it most often. Filled as it opens.</summary>
    private void GiveTitleMenu(FrameworkElement on, string id)
    {
        on.ContextMenu = new ContextMenu();
        on.ContextMenuOpening += (_, e) => { if (!FillTitleMenu(on.ContextMenu, id)) e.Handled = true; };
    }

    /// <returns>false: it is there no more</returns>
    private bool FillTitleMenu(ContextMenu menu, string id)
    {
        menu.Items.Clear();
        var manga = Mangas.Titles.Find(m => m.Id == id);
        var game = manga == null ? Games.Games.Find(g => g.Id == id) : null;
        if (manga == null && game == null) return false;
        void Line() => menu.Items.Add(new Separator());
        var name = MenuRow(manga?.Name ?? game!.Name, manga != null ? "\uE736" : "\uE7FC", null);
        name.IsEnabled = false;
        menu.Items.Add(name);
        if (manga is { } m)
        {
            Line();
            void Read(double to)
            {
                double was = m.Read; string state = m.State; var (last, finished) = (m.Last, m.Finished);
                Mangas.SetRead(m, to, DateTime.Now);
                TitleChanged(L.F("«{0}»: прочитано {1}", m.Name, MangaShelf.Number(m.Read)), () => { m.Read = was; m.State = state; m.Last = last; m.Finished = finished; Mangas.Changed(); });
            }
            menu.Items.Add(MenuRow(L.F("Прочитана глава {0}", MangaShelf.Number(Math.Floor(m.Read) + 1)), "\uE710", () => Read(Math.Floor(m.Read) + 1)));
            if (m.Fresh > 1) menu.Items.Add(MenuRow(L.F("Прочитано всё, до {0}", MangaShelf.Number(Math.Floor(m.Newest))), "\uE73E", () => Read(Math.Floor(m.Newest))));
            menu.Items.Add(CounterRow(L.T("Прочитано глав"), () => MangaShelf.Number(m.Read), by => { Mangas.SetRead(m, by > 0 ? Math.Floor(m.Read) + by : Math.Ceiling(m.Read) + by, DateTime.Now); TitleChanged(); }));
        }
        else if (CanStart(game!)) { Line(); menu.Items.Add(MenuRow(L.T("Играть"), "\uE768", () => StartGame(game!))); }
        Line();
        string now = manga?.State ?? game!.State;
        foreach (var state in manga != null ? MangaShelf.States : GameShelf.States)
        {
            var called = state != "finished" ? StateName(state) : manga != null ? L.T("Прочитано") : L.T("Пройдено");
            var one = MenuRow(called, "", () =>
            {
                string to = now == state ? "" : state, word = to.Length > 0 ? called : L.T("без отметки");
                if (manga is { } t)
                {
                    var (read, last, finished) = (t.Read, t.Last, t.Finished);
                    Mangas.SetState(t, to, DateTime.Now);
                    TitleChanged(L.F("«{0}»: {1}", t.Name, word), () => { t.State = now; t.Read = read; t.Last = last; t.Finished = finished; Mangas.Changed(); });
                }
                else
                {
                    var g = game!; var finished = g.Finished;
                    Games.SetState(g, to, DateTime.Now);
                    TitleChanged(L.F("«{0}»: {1}", g.Name, word), () => { g.State = now; g.Finished = finished; Games.Changed(); });
                }
            }, now == state);
            one.Icon = StateDot(StateColor(state), 9, new Thickness(2.5, 0, 0, 0));
            ((Ellipse)one.Icon).HorizontalAlignment = HorizontalAlignment.Left;
            menu.Items.Add(one);
        }
        Line();
        if (manga != null) menu.Items.Add(MenuRow(L.T("Избранное"), "\uE734", () => { manga.Starred = !manga.Starred; Mangas.Changed(); TitleChanged(); }, manga.Starred));
        menu.Items.Add(manga != null ? MenuRow(L.T("Любимое"), "\uEB51", () => { manga.Loved = !manga.Loved; Mangas.Changed(); TitleChanged(); }, manga.Loved)
            : MenuRow(L.T("Любимая"), "\uEB51", () => { game!.Loved = !game.Loved; Games.Changed(); TitleChanged(); }, game!.Loved));
        Line();
        if (manga is { Link.Length: > 0 }) menu.Items.Add(MenuRow(L.T("Открыть страницу, где читаете"), "\uE774", () => OpenPage(manga.Link)));
        if (manga != null) menu.Items.Add(MenuRow(L.T("Проверить новые главы"), "\uE72C", () => _ = AskChapters(manga, tell: true)));
        menu.Items.Add(MenuRow(L.T("Открыть карточку"), "\uE8A0", () => OpenFun(manga != null ? "manga" : "games", id)));
        // what can't be taken back is a step further away
        var off = MenuRow(L.T("Убрать с полки"), "\uE74D", null);
        off.Items.Add(MenuRow(manga != null ? L.T("Да, убрать") : L.T("Да, вместе со временем"), "\uE74D", () =>
        {
            if (manga != null) { Mangas.Titles.Remove(manga); Mangas.Changed(); } else { Games.Games.Remove(game!); _lastFront = ("", null); Games.Changed(); }
            CoverArt.Forget(id);
            TitleChanged();
        }));
        menu.Items.Add(off);
        return true;
    }

    /// <summary>In a menu: a number with a step back and a step on; the menu stays open, held down it runs.</summary>
    private MenuItem CounterRow(string text, Func<string> now, Action<int> step)
    {
        var number = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, MinWidth = 38, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Text = now() };
        RepeatButton Step(string glyph, string tip, int by)
        {
            var b = new RepeatButton { Delay = 420, Interval = 90, Width = 26, Height = 26, Focusable = false, ToolTip = tip, Cursor = Cursors.Hand };
            // (its own plain look: the usual one of Windows is a grey box)
            var ground = new FrameworkElementFactory(typeof(Border));
            ground.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
            ground.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)));
            var sign = new FrameworkElementFactory(typeof(TextBlock));
            sign.SetValue(TextBlock.TextProperty, glyph);
            sign.SetValue(TextBlock.FontFamilyProperty, (FontFamily)FindResource("IconFont"));
            sign.SetValue(TextBlock.FontSizeProperty, 10.0);
            sign.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            sign.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            ground.AppendChild(sign);
            b.Template = new ControlTemplate(typeof(RepeatButton)) { VisualTree = ground };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => { step(by); number.Text = now(); };
            return b;
        }
        var words = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        return new MenuItem
        {
            StaysOpenOnClick = true, Icon = new TextBlock { FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14, Text = "\uE70F" },
            Header = new StackPanel { Orientation = Orientation.Horizontal, Children = { words, Step("\uE738", L.T("На главу назад"), -1), number, Step("\uE710", L.T("Прочитана ещё глава"), 1) } },
        };
    }

    /// <summary>A title was changed from its menu: it is kept, what shows it is drawn anew, and a word says what was done, with a way back.</summary>
    private void TitleChanged(string said = "", Action? back = null)
    {
        Mangas.Save();
        Games.Save();
        if (HomePage.IsVisible) TickHome();
        if (!FunPage.IsVisible) return;   // (widgets on the desktop see to it themselves)
        if (_funView.Length > 0) { if (_funView is not ("add" or "setup") && !IsShare(_funView)) RedrawCard(); return; }   // (the statistics too)
        RefreshFunHead();
        FillShelf(sameOrder: true);
        if (said.Length > 0) ShelfSays(said, back == null ? null : () => { back(); TitleChanged(); });
    }

    // ---------------------------------------------------------------- a word at the shelf's foot

    private Border? _shelfWord;
    private DispatcherTimer? _shelfWordOff;

    /// <summary>It lies over the shelf's foot, wherever the shelf is now.</summary>
    private Border ShelfWord
    {
        get
        {
            if (_shelfWord == null)
            {
                _shelfWord = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(17), Padding = new Thickness(16, 7, 8, 7), Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(1), Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x24, 0x24, 0x2A)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)) };
                _shelfWordOff = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
                _shelfWordOff.Tick += (_, _) => { if (_shelfWord.IsMouseOver) return; _shelfWordOff.Stop(); Fade(_shelfWord, 0, 200, 0, () => { if (!_shelfWordOff.IsEnabled) _shelfWord.Visibility = Visibility.Collapsed; }); };
            }
            (_shelfWord.Parent as Panel)?.Children.Remove(_shelfWord);
            return _shelfWord;
        }
    }

    private void ShelfSays(string text, Action? back)
    {
        if (_shelfWord is not { } word) return;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = text, FontSize = 12.5, Foreground = Brushes.White, MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) } } };
        if (back != null)
        {
            var undo = new Button { Style = (Style)FindResource("GhostPill"), Content = new TextBlock { Text = L.T("Вернуть"), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = TintText("#64D2FF") }, Padding = new Thickness(10, 2, 10, 3), Focusable = false };
            undo.Click += (_, _) => { word.Visibility = Visibility.Collapsed; _shelfWordOff!.Stop(); back(); };
            row.Children.Add(undo);
        }
        word.Child = row;
        word.Visibility = Visibility.Visible;
        Fade(word, 1, 140, 0);
        _shelfWordOff!.Stop();
        _shelfWordOff.Start();
    }
}
