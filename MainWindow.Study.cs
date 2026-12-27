using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the tab «Учёба»: the words of today, four exercises with them, the lists and the teacher's programmes. What is known of a word and what
/// comes next is reckoned in Services/Study*.cs. The exercises: MainWindow.StudyPlay.cs; a list pasted or opened: MainWindow.StudyAdd.cs; the word that
/// comes by itself and the reminders: MainWindow.StudyCard.cs; the settings of all that: MainWindow.StudySetup.cs; the widget and the report for the
/// teacher: MainWindow.StudyShow.cs.
/// </summary>
public partial class MainWindow
{
    private StudyBook? _study;
    private StudyBook Study => _study ??= OpenStudy();
    private readonly Random _studyChance = new();

    /// <summary>What the page shows: "" today, "add", "edit:" and "set:" with the id of a set, "setup", "share", "play".</summary>
    private string _studyView = "";
    private readonly StackPanel _studyBody = new();
    private DockPanel? _studyTools;
    private Button? _studyBack;
    private TextBlock? _studyTitle, _studyStreak;
    private DieButton? _studyDie;
    /// <summary>Beside the title of a page: what can be done with it.</summary>
    private readonly Border _studyEnd = new() { VerticalAlignment = VerticalAlignment.Center };

    private const string StudyRight = "#30D158", StudyWrong = "#FF453A", StudyBegun = "#FF9F0A", StudyBlue = "#0A84FF";

    /// <summary>It is there: always in the edition for learning; in the island itself once the tab is switched on.</summary>
    private bool StudyHere => Edition.Study || !_settings.HiddenTabs.Contains("TabStudy");

    private static StudyBook OpenStudy()
    {
        var book = new StudyBook(StudyBook.DefaultFile);
        // the edition for learning comes with a list, so that there is something to try at once
        if (book.Empty && Edition.Study && FirstStudyList() is { } first) book.Take(first, first.Name, first.Pace, null, DateTime.Now);
        book.Open(DateTime.Now);
        return book;
    }

    private static StudyDraft? FirstStudyList()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("DynamicIsland.Assets.study.first.txt");
        if (s == null) return null;
        using var r = new StreamReader(s);
        return StudyText.Read(r.ReadToEnd());
    }

    private static string WordsOf(int n) => Counted(n, L.T("слово"), L.T("слова"), L.T("слов"));

    /// <summary>What waits today: words whose time has come, and new ones.</summary>
    private (int Due, int Fresh) StudyToday(DateTime now) => (Study.Due(now).Count, Study.Fresh(now, _settings.StudyNew).Count);

    // ================================================================ the head and the views

    private void BuildStudyHead()
    {
        if (_studyTools != null) return;
        _studyBack = NoteTool("\uE72B", L.T("Назад"), StudyGoBack, 30);
        _studyTitle = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        _studyTitle.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        _studyStreak = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        _studyStreak.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        _studyDie = new DieButton { Width = 30, Height = 30, ToolTip = L.T("Кубик решит, сколько слов повторить сейчас"), Margin = new Thickness(6, 0, 0, 0) };
        _studyDie.Clicked += RollForStudy;
        var share = NoteTool("\uE72D", L.T("Отчёт для преподавателя"), () => GoStudy("share"), 30);
        share.Margin = new Thickness(2, 0, 0, 0);
        var setup = NoteTool("\uE713", L.T("Когда приходят слова и напоминания"), () => GoStudy("setup"), 30);
        setup.Margin = new Thickness(2, 0, 6, 0);
        var add = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Добавить слова"), Padding = new Thickness(14, 6, 14, 6), Focusable = false };
        add.Click += (_, _) => GoStudy("add");
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Children = { _studyDie, share, setup, add } };
        DockPanel.SetDock(tools, Dock.Right);
        _studyTools = new DockPanel { Children = { tools, _studyStreak } };
        DockPanel.SetDock(_studyBack, Dock.Left);
        DockPanel.SetDock(_studyEnd, Dock.Right);
        StudyPage.Children.Add(new Grid { Height = 32, Children = { _studyTools, new DockPanel { Children = { _studyBack, _studyEnd, _studyTitle } } } });
        StudyPage.Children.Add(_studyBody);
        StudyPage.PreviewKeyDown += StudyKey;
    }

    private void StudyGoBack() => GoStudy(_studyView.StartsWith("edit:", StringComparison.Ordinal) ? "set:" + _studyView[5..] : "");

    /// <summary>The island is open at the tab: what was being done stands as it was, today's page is drawn anew.</summary>
    private void ShowStudyPage()
    {
        if (_studyMade) { Remeasure(); return; }
        if (_studyBody.Children.Count > 0 && (_studyView is "add" or "play" || _studyView.StartsWith("edit:", StringComparison.Ordinal))) { Remeasure(); if (_studyView == "play") StudyKeys(); return; }
        RenderStudy();
    }

    private bool _studyMade;

    private void OpenStudyTab(string view = "")
    {
        _studyView = view;
        RenderStudy();
        _studyMade = true;
        if (_mode == Mode.Expanded) TabStudy.IsChecked = true; else OpenTab(TabStudy);
        _studyMade = false;
    }

    /// <summary>Another view of the page, coming in from its side.</summary>
    private void GoStudy(string view)
    {
        bool deeper = view.Length > 0 && _studyView.Length == 0;
        _studyView = view;
        RenderStudy();
        if (StudyPage.IsVisible) Reveal(_studyBody, 0.985, deeper ? 22 : -22, 0);
    }

    private StudySet? StudySetOf(string view) => Study.Sets.Find(s => view.EndsWith(":" + s.Id, StringComparison.Ordinal));

    private void RenderStudy()
    {
        BuildStudyHead();
        if (_studyView != "play") _studyRun = null;
        bool today = _studyView.Length == 0;
        _studyTools!.Visibility = today ? Visibility.Visible : Visibility.Collapsed;
        ((UIElement)_studyBack!.Parent).Visibility = today ? Visibility.Collapsed : Visibility.Visible;
        _studyBody.Children.Clear();
        _studyEnd.Child = null;
        UIElement body;
        if (today) body = StudyTodayPage();
        else if (_studyView == "add") { _studyTitle!.Text = L.T("Добавить слова"); body = StudyAddPage(null); }
        else if (_studyView == "setup") { _studyTitle!.Text = L.T("Когда приходят слова и напоминания"); body = StudySetupPage(); }
        else if (_studyView == "share") { _studyTitle!.Text = L.T("Отчёт для преподавателя"); body = StudyReportPage(); }
        else if (_studyView == "play" && _studyRun is { } run) { _studyTitle!.Text = run.Name; body = StudyStage(run); }
        else if (StudySetOf(_studyView) is { } set)
        {
            bool edit = _studyView.StartsWith("edit:", StringComparison.Ordinal);
            _studyTitle!.Text = edit ? L.F("Исправить: {0}", Shorten(set.Name, 40)) : Shorten(set.Name, 52);
            body = edit ? StudyAddPage(set) : StudySetPage(set);
        }
        else { _studyView = ""; RenderStudy(); return; }   // it is there no more
        _studyBody.Children.Add(today || _studyView == "play" ? body
            : new ScrollViewer { MaxHeight = 470, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new Thickness(0, 10, 0, 0), Content = body });
        Remeasure();
    }

    /// <summary>Something has changed that the page and what stands elsewhere show.</summary>
    private void StudyChanged(bool save = true)
    {
        if (save) Study.Save();
        if (StudyPage.IsVisible && _studyView.Length == 0) RenderStudy();
        if (_homeWidgets.TryGetValue("study", out var w)) UpdateHomeWidget("study", w.Update);
    }

    // ================================================================ today

    private TextBlock StudyWords(string text, double size, bool strong = false, string ink = "Fg") => Inked(new TextBlock
    {
        Text = text, FontSize = size, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
    }, ink);

    private static TextBlock Inked(TextBlock t, string ink) { t.SetResourceReference(TextBlock.ForegroundProperty, ink); return t; }

    private UIElement StudyTodayPage()
    {
        var now = DateTime.Now;
        if (Study.Open(now)) Study.Save();
        int streak = Study.Streak(now), said = Study.Today(now).Answers;
        _studyStreak!.Text = string.Join(" · ", new[]
        {
            streak > 1 ? L.F("{0} подряд", Counted(streak, L.T("день"), L.T("дня"), L.T("дней"))) : "",
            said > 0 ? L.F("сегодня {0}", Counted(said, L.T("ответ"), L.T("ответа"), L.T("ответов"))) : streak > 0 ? L.T("сегодня ещё не занимались") : "",
        }.Where(s => s.Length > 0));
        var page = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (Study.Sets.Count == 0) { page.Children.Add(StudyEmpty()); return page; }

        var (due, fresh) = StudyToday(now);
        page.Children.Add(StudyNowTile(due, fresh, now));

        var four = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(-4, 6, -4, 0) };
        foreach (var (kind, glyph, name, about, colour) in StudyKinds)
            four.Children.Add(StudyKindTile(glyph, name, about, colour, () => StartStudy(kind, StudyAtOnce, more: true)));
        page.Children.Add(four);
        page.Children.Add(StudyPopsLine(now));

        var sets = new StackPanel();
        foreach (var set in Study.Sets) sets.Children.Add(StudySetRow(set));
        page.Children.Add(new ScrollViewer { MaxHeight = 196, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new Thickness(0, 8, 0, 0), Content = sets });
        return page;
    }

    /// <summary>So many words in an exercise.</summary>
    private const int StudyAtOnce = 10;

    private Border StudyNowTile(int due, int fresh, DateTime now)
    {
        int all = due + fresh;
        var number = new TextBlock { Text = all.ToString(Loc.Culture), FontSize = 38, FontFamily = (FontFamily)FindResource("DisplayFont"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, -4, 14, 0), MinWidth = 34, TextAlignment = TextAlignment.Center };
        Inked(number, all > 0 ? "Fg" : "Accent");
        if (all == 0) { number.Text = "\uE73E"; number.FontFamily = (FontFamily)FindResource("IconFont"); number.FontSize = 26; number.Margin = new Thickness(4, 0, 14, 0); }
        string more;
        if (all > 0) more = string.Join(", ", new[] { due > 0 ? L.F("на повторение {0}", due) : "", fresh > 0 ? L.F("новых {0}", fresh) : "" }.Where(s => s.Length > 0));
        else
        {
            var next = Study.Asked.Where(w => w.Due > now).Select(w => w.Due!.Value).DefaultIfEmpty().Min();
            more = next == default ? L.T("Добавьте слова или откройте отложенный список") : L.F("Следующее слово вернётся {0}", StudySoon(next, now));
        }
        var start = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Button Do(string text, string style, Action click)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = text, Padding = new Thickness(18, 9, 18, 9), Margin = new Thickness(6, 0, 0, 0), Focusable = false };
            b.Click += (_, _) => click();
            start.Children.Add(b);
            return b;
        }
        if (all > 0) Do(L.T("Начать"), "AccentPill", () => StartStudy("choice", 15, more: false)).FontSize = 13;
        else
        {
            if (Study.Fresh(now, _settings.StudyNew, another: true).Count > 0) Do(L.T("Ещё порцию новых"), "Pill", () => StartStudy("choice", 15, more: false, another: true));
            if (Study.Asked.Any(w => !w.New)) Do(L.T("Повторить ещё"), "AccentPill", () => StartStudy("choice", StudyAtOnce, more: true));
        }
        DockPanel.SetDock(number, Dock.Left);
        DockPanel.SetDock(start, Dock.Right);
        var words = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { StudyWords(all > 0 ? L.F("{0} на сегодня", Counted(all, L.T("слово"), L.T("слова"), L.T("слов")).Split(' ')[1]) : L.T("На сегодня всё"), 15, strong: true), StudyWords(more, 12, ink: "Fg2") },
        };
        return new Border { Style = (Style)FindResource("Tile"), Child = new DockPanel { Children = { number, start, words } } };
    }

    /// <summary>The exercises: their names, what is done, their colours.</summary>
    private static readonly (string Kind, string Glyph, string Name, string About, string Colour)[] StudyKinds =
    [
        ("choice", "\uE762", L.T("Четыре варианта"), L.T("выбрать перевод"), StudyBlue),
        ("pairs", "\uE8AB", L.T("Пары"), L.T("соединить на время"), "#BF5AF2"),
        ("build", "\uE8D2", L.T("Собери слово"), L.T("из букв и слов"), StudyBegun),
        ("truth", "\uE8E1", L.T("Верно или нет"), L.T("десять подряд"), StudyRight),
    ];

    private FrameworkElement StudyKindTile(string glyph, string name, string about, string colour, Action click)
    {
        var sign = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(10), Background = TintText(colour), HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var title = StudyWords(name, 12.5, strong: true);
        title.Margin = new Thickness(0, 8, 0, 0);
        var b = new Button { Style = (Style)FindResource("Pill"), Margin = new Thickness(4), Padding = new Thickness(12, 11, 6, 11), Focusable = false };
        b.Content = new StackPanel { Width = 129, Children = { sign, title, StudyWords(about, 11, ink: "Fg2") } };   // (a pill puts what is in it in the middle)
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>The word by itself: when the next one comes, on or off, one now.</summary>
    private Border StudyPopsLine(DateTime now)
    {
        var on = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = _settings.StudyPops, Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        var line = StudyWords("", 11.5, ink: "Fg2");
        void Tell() => line.Text = StudyPopsWords(DateTime.Now);
        Tell();
        on.Content = new StackPanel { Children = { StudyWords(L.T("Слово само приходит на экран"), 12.5, strong: true), line } };
        AutomationProperties.SetName(on, L.T("Слово само приходит на экран"));
        on.Click += (_, _) => { _settings.StudyPops = on.IsChecked == true; _settings.StudyQuietOn = default; _settings.StudyMissed = 0; _settings.Save(); Tell(); };
        var show = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Показать сейчас"), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        show.Click += (_, _) => PopWordNow();
        DockPanel.SetDock(show, Dock.Left);
        return new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(12, 9, 14, 9), Margin = new Thickness(0, 6, 0, 0), Child = new DockPanel { Children = { show, on } } };
    }

    private Border StudyEmpty()
    {
        var text = StudyWords(L.T("Здесь будут ваши слова. Вставьте список из чата, откройте файл от преподавателя или начните с готового примера."), 13);
        text.TextAlignment = TextAlignment.Center;
        text.MaxWidth = 400;
        var add = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Добавить слова"), Focusable = false };
        add.Click += (_, _) => GoStudy("add");
        var first = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Взять пример: 41 слово"), Margin = new Thickness(6, 0, 0, 0), Focusable = false };
        first.Click += (_, _) => { if (FirstStudyList() is { } d) { Study.Take(d, d.Name, d.Pace, null, DateTime.Now); StudyChanged(); } };
        return new Border
        {
            Style = (Style)FindResource("Tile"), Padding = new Thickness(20, 34, 20, 34),
            Child = new StackPanel { Children = { text, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0), Children = { add, first } } } },
        };
    }

    // ================================================================ the lists

    /// <summary>How much of it is known: green known, orange begun, the rest not yet.</summary>
    private Border StudyBar(StudyBook.Far far, double high = 5)
    {
        var bar = new Grid { ClipToBounds = true };
        int at = 0;
        void Part(int n, string? colour)
        {
            if (n == 0) return;
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(n, GridUnitType.Star) });
            if (colour != null) { var p = new Border { Background = TintText(colour), CornerRadius = new CornerRadius(high / 2), Margin = new Thickness(at > 0 ? 1.5 : 0, 0, 0, 0) }; Grid.SetColumn(p, at); bar.Children.Add(p); }
            at++;
        }
        Part(far.Known, StudyRight);
        Part(far.Begun, StudyBegun);
        Part(far.New, null);
        var track = new Border { Height = high, CornerRadius = new CornerRadius(high / 2), Child = bar };
        track.SetResourceReference(Border.BackgroundProperty, "TrackBg");
        return track;
    }

    private static string StudyFar(StudyBook.Far far) => far.Known == far.All ? L.F("{0}, все почти выучены", WordsOf(far.All))
        : far.Known + far.Begun == 0 ? L.F("{0}, ещё не начаты", WordsOf(far.All)) : L.F("{0}: выучено {1}, учится {2}", WordsOf(far.All), far.Known, far.Begun);

    private FrameworkElement StudySetRow(StudySet set)
    {
        var far = StudyBook.How(set.Words);
        int open = set.Lessons.Count(l => l.Opened != null);
        var name = StudyWords(set.Name.Length > 0 ? set.Name : L.T("Без названия"), 13, strong: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var line = StudyWords((set.On ? "" : L.T("отложен") + " · ") + (set.Lessons.Count > 1 ? L.F("урок {0} из {1}", open, set.Lessons.Count) + " · " : "") + StudyFar(far), 11.5, ink: "Fg2");
        line.TextWrapping = TextWrapping.NoWrap;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        var bar = StudyBar(far);
        bar.Margin = new Thickness(0, 6, 0, 1);
        Button more = null!;
        more = NoteTool("\uE712", L.T("Что сделать с этим списком"), () => StudySetMenu(set, more), 30);
        DockPanel.SetDock(more, Dock.Right);
        var light = Hovered(14);
        light.Opacity = 0;
        var row = new Grid
        {
            Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 2), Opacity = set.On ? 1 : 0.55,
            Children = { light, new DockPanel { Margin = new Thickness(12, 8, 6, 8), Children = { more, new StackPanel { Margin = new Thickness(0, 0, 10, 0), Children = { name, line, bar } } } } },
        };
        AutomationProperties.SetName(row, name.Text);
        row.MouseEnter += (_, _) => light.Opacity = 1;
        row.MouseLeave += (_, _) => light.Opacity = 0;
        row.MouseLeftButtonUp += (_, e) => { if (_justDragged) return; e.Handled = true; GoStudy("set:" + set.Id); };
        row.MouseRightButtonUp += (_, e) => { e.Handled = true; StudySetMenu(set, null); };
        return row;
    }

    private void StudySetMenu(StudySet set, FrameworkElement? at)
    {
        var menu = new ContextMenu();
        if (at != null) { menu.PlacementTarget = at; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; }
        void Item(string text, Action click)
        {
            var i = new MenuItem { Header = new TextBlock { Text = text } };
            i.Click += (_, _) => click();
            menu.Items.Add(i);
        }
        if (!_studyView.StartsWith("set:", StringComparison.Ordinal)) Item(L.T("Открыть"), () => GoStudy("set:" + set.Id));
        Item(L.T("Исправить слова…"), () => GoStudy("edit:" + set.Id));
        if (Study.Sets.Count > 1 && Study.Sets[0] != set) Item(L.T("Новые слова сначала отсюда"), () => { Study.First(set); StudyChanged(); });
        Item(set.On ? L.T("Отложить: слова не спрашивать") : L.T("Вернуть: снова спрашивать"), () => { set.On = !set.On; Study.Changed(); Study.Open(DateTime.Now); StudyChanged(); if (_studyView.Length > 0) RenderStudy(); });
        Item(L.T("Скопировать как текст"), () =>
        {
            try { Clipboard.SetText(StudyText.Write(set)); ShowToast("\uE8C8", L.T("Список скопирован"), L.T("Вставьте его в чат: Ctrl+V")); }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException) { Log.Write("study: copy: " + ex.Message); ShowToast("\uE783", L.T("Не получилось скопировать"), L.T("Буфер обмена занят другой программой")); }
        });
        menu.Items.Add(new Separator());
        Item(L.T("Начать заново…"), () => StudySure(L.F("Забыть всё, что известно о словах списка «{0}», и начать с начала?", set.Name), () => { Study.Anew(set, DateTime.Now); StudyChanged(); if (_studyView.Length > 0) RenderStudy(); }));
        Item(L.T("Удалить…"), () => StudySure(L.F("Удалить список «{0}» вместе с тем, что по нему выучено?", set.Name), () => { Study.Remove(set); Study.Save(); GoStudy(""); }));
        menu.IsOpen = true;
    }

    private void StudySure(string question, Action act)
    {
#if DEBUG
        if (App.TestRun) { act(); return; }
#endif
        if (MessageBox.Show(this, question, Edition.Name, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK) act();
    }

    // ================================================================ one list, word by word

    /// <summary>"сейчас", "через 25 мин", "сегодня в 18:40", "завтра", "через 5 дней".</summary>
    private string StudySoon(DateTime when, DateTime now)
    {
        if (when <= now) return L.T("сейчас");
        if (when - now < TimeSpan.FromHours(1)) return L.F("через {0} мин", Math.Max(1, (int)Math.Ceiling((when - now).TotalMinutes)));
        int days = (when.Date - now.Date).Days;
        return days == 0 ? L.F("сегодня в {0}", when.ToString(_settings.Clock12 ? "h:mm" : "HH:mm", CultureInfo.InvariantCulture)) : days == 1 ? L.T("завтра") : L.F("через {0}", Counted(days, L.T("день"), L.T("дня"), L.T("дней")));
    }

    private static string StudyColour(StudyWord w) => w.New ? "" : w.Known ? StudyRight : w.Wrong > w.Right ? StudyWrong : StudyBegun;

    private int _studyRows = 60;

    private UIElement StudySetPage(StudySet set)
    {
        var now = DateTime.Now;
        var edit = NoteTool("\uE70F", L.T("Исправить слова"), () => GoStudy("edit:" + set.Id), 30);
        Button more = null!;
        more = NoteTool("\uE712", L.T("Что сделать с этим списком"), () => StudySetMenu(set, more), 30);
        _studyEnd.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { edit, more } };

        var page = new StackPanel { Margin = new Thickness(0, 0, 2, 0) };
        int made = 0, all = set.Words.Count();
        for (int i = 0; i < set.Lessons.Count && made < _studyRows; i++)
        {
            var l = set.Lessons[i];
            var far = StudyBook.How(l.Words);
            var bar = StudyBar(far);
            bar.Margin = new Thickness(0, 6, 0, 4);
            string opens = l.Opened != null ? "" : set.Pace > 0 && i > 0 && set.Lessons[i - 1].Opened is { } was ? L.F("откроется {0}", StudySoon(was.Date.AddDays(set.Pace), now)) : L.T("откроется, когда прошлый будет почти выучен");
            var head = new StackPanel { Margin = new Thickness(0, i > 0 ? 14 : 0, 0, 4), Children = { StudyWords(l.Name.Length > 0 ? l.Name : set.Lessons.Count > 1 ? L.F("Урок {0}", i + 1) : L.T("Все слова"), 13, strong: true), StudyWords(opens.Length > 0 ? opens + " · " + WordsOf(l.Words.Count) : StudyFar(far), 11.5, ink: "Fg2"), bar } };
            if (opens.Length > 0)
            {
                var now1 = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Открыть сейчас"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Focusable = false };
                now1.Click += (_, _) => { foreach (var before in set.Lessons.TakeWhile(x => x != l).Append(l)) before.Opened ??= DateTime.Now; Study.Changed(); Study.Save(); RenderStudy(); };
                DockPanel.SetDock(now1, Dock.Right);
                page.Children.Add(new DockPanel { Children = { now1, head } });
            }
            else page.Children.Add(head);
            var first = StudyPlan.Portions(l).Skip(1).Select(p => p[0]).ToHashSet();
            foreach (var w in l.Words)
            {
                if (made++ >= _studyRows) break;
                page.Children.Add(StudyWordRow(w, now, gap: first.Contains(w)));
            }
        }
        if (all > _studyRows)
        {
            var rest = new Button { Style = (Style)FindResource("GhostPill"), Content = L.F("Показать ещё {0}", WordsOf(all - _studyRows)), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), Focusable = false };
            rest.Click += (_, _) => { _studyRows += 400; RenderStudy(); };
            page.Children.Add(rest);
        }
        page.Unloaded += (_, _) => { if (_studyView != "set:" + set.Id) _studyRows = 60; };
        return page;
    }

    private FrameworkElement StudyWordRow(StudyWord w, DateTime now, bool gap)
    {
        var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 1, 10, 0) };
        if (StudyColour(w) is { Length: > 0 } c) dot.Fill = TintText(c); else dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TrackBg");
        var term = StudyWords(w.Term, 13, strong: true);
        term.Width = 220;
        var when = StudyWords(w.New ? L.T("новое") : StudySoon(w.Due!.Value, now), 11, ink: "Fg3");
        when.Width = 96;
        when.TextAlignment = TextAlignment.Right;
        var meaning = StudyWords(w.Meaning + (w.Note.Length > 0 ? "  (" + w.Note + ")" : ""), 12.5, ink: "Fg2");
        DockPanel.SetDock(dot, Dock.Left);
        DockPanel.SetDock(term, Dock.Left);
        DockPanel.SetDock(when, Dock.Right);
        return new DockPanel
        {
            Margin = new Thickness(0, gap ? 10 : 2, 0, 2), Background = Brushes.Transparent, Children = { dot, term, when, meaning },
            ToolTip = w.New ? L.T("Ещё не показывалось") : L.F("Верно {0}, ошибок {1}. Забыто на {2} из 5", w.Right, w.Wrong, w.Score),
        };
    }

    // ================================================================ the die

    /// <summary>The die says how many words there will be now.</summary>
    private void RollForStudy()
    {
        if (!Study.Asked.Any()) { ShowToast("\uE897", L.T("Кубику не из чего выбирать"), L.T("Сначала добавьте слова")); return; }
        int n = _studyChance.Next(1, 21);
        _studyDie!.Roll(() =>
        {
            if (_studyView.Length > 0 || !StudyPage.IsVisible) return;
            ShowStudyRoll(n);
        });
    }
}
