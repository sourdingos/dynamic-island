#if DEBUG   // a look at learning words: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; study": the tab «Учёба» with a list of its own: each page, each exercise played to its end, a word that comes by itself, the reminders, the widget, the report.</summary>
public partial class MainWindow
{
    private async Task OwnStudyAsync(string folder, Action<string, bool> check)
    {
        var home = Path.Combine(folder, "study-data");
        Directory.CreateDirectory(home);
        void Press(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        static string Of(Button b) => AutomationProperties.GetName(b) is { Length: > 0 } n ? n : b.Content as string ?? (b.Content as TextBlock)?.Text ?? "";
        Button ButtonIn(DependencyObject at, string words) => FindAll<Button>(at).First(b => b.IsVisible && Of(b).Contains(words, StringComparison.Ordinal));
        bool Has(DependencyObject at, string words) => FindAll<TextBlock>(at).Any(t => t.IsVisible && t.Text.Contains(words, StringComparison.Ordinal));
        void Click(UIElement e) { foreach (var what in new[] { MouseLeftButtonDownEvent, MouseLeftButtonUpEvent }) e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what }); }
        List<Border> Plates(DependencyObject at) => [.. FindAll<Border>(at).Where(b => b.IsVisible && b.Cursor == Cursors.Hand && b.Child is Grid && AutomationProperties.GetName(b).Length > 0)];
        async Task Shot(string name, int wait = 650) { await Task.Delay(wait); Snap(folder, name); }

        var was = (Widgets: _settings.HomeWidgets, _settings.HomeActions, _settings.HomeMusic, _settings.HomeWeather, _settings.HomeApps, Hidden: _settings.HiddenTabs.ToList());
        _settings.HiddenTabs.Remove("TabStudy");
        ApplyTabLayout();
        (_settings.StudyPops, _settings.StudyNew, _settings.StudyEvery, _settings.StudyTimes) = (true, 0, 0, 6);
        _study = new StudyBook(Path.Combine(home, "study.json"));
        _studyView = "";
        _pinnedOpen = true;
        TabStudy.IsChecked = true;
        Expand();
        await Shot("study-empty", 2200);
        check("the tab stands among the others and opens empty, with a way to add words", PageTabs.Contains(TabStudy) && StudyPage.IsVisible && FindAll<Button>(_studyBody).Any(b => Of(b) == L.T("Добавить слова")));

        // ---- a list pasted
        Press(ButtonIn(StudyPage, L.T("Добавить слова")));
        await Shot("study-add-empty");
        _studyText!.Text = "# Урок 1. Поездка\ntrip - поездка\nplan - план, планировать\nочередь - queue\nline - линия, очередь\n\nfloor этаж\nbuy - покупать\nпросто заметка\n\n# Урок 2. Город\nbeach - пляж\ntrip - путешествие\nisland - остров";
        await Shot("study-add", 900);
        check("what was understood is said", Has(_studyBody, L.T("Понято:")) && Has(_studyBody, "2 урока"));
        check("a line without a translation is told of", Has(_studyBody, "просто заметка"));
        check("words that mean the same too", Has(_studyBody, "queue, line") || Has(_studyBody, "line, queue"));
        check("with lessons there is a pace to choose", ButtonIn(_studyBody, L.T("раз в неделю")).IsVisible);
        Press(ButtonIn(_studyBody, L.T("раз в неделю")));
        var called = FindAll<TextBox>(_studyBody).First(t => t != _studyText);
        called.Text = "Программа преподавателя";
        await Task.Delay(100);
        Press(ButtonIn(_studyBody, "Добавить 8 слов"));
        await Shot("study-two-lessons", 900);
        var made = Study.Sets[0];
        check($"the list is there: {made.Name}, {made.Lessons.Count} lessons, {made.Words.Count()} words, a lesson every {made.Pace} days", made is { Name: "Программа преподавателя", Lessons.Count: 2, Pace: 7 } && made.Words.Count() == 8 && _studyView == "");
        check("the first lesson is open, the second waits", made.Lessons[0].Opened != null && made.Lessons[1].Opened == null);

        // the same again, corrected
        Study.Answer(made.Words.First(w => w.Term == "plan"), true, DateTime.Now);
        GoStudy("edit:" + made.Id);
        await Task.Delay(500);
        check("it is corrected as text, just as it was written", _studyText!.Text.Contains("queue - очередь") && _studyText.Text.Contains("# Урок 2. Город"));
        _studyText.Text = _studyText.Text.Replace("beach - пляж", "beach - пляж, берег");
        await Shot("study-edit", 700);
        Press(ButtonIn(_studyBody, L.T("Обновить список")));
        await Task.Delay(400);
        check("a correction keeps what is known", Study.Sets.Count == 1 && made.Words.First(w => w.Term == "beach").Meaning == "пляж, берег" && made.Words.First(w => w.Term == "plan").Right == 1 && _studyView == "set:" + made.Id);
        await Shot("study-lessons");
        Study.Remove(made);
        GoStudy("");
        await Task.Delay(300);

        // ---- the ready list, in the middle of being learnt
        Press(ButtonIn(_studyBody, L.T("Взять пример: 41 слово")));
        await Shot("study-first", 700);
        var set = Study.Sets[0];
        check($"the ready list has {set.Words.Count()} words in {set.Words.Select(w => w.Portion).Distinct().Count()} portions", set.Words.Count() == 41 && set.Words.Select(w => w.Portion).Distinct().Count() == 7);
        check("a portion of nine for today", StudyToday(DateTime.Now) == (0, 9));

        // ---- a new word is shown, then asked for
        StartStudy("choice", 15, more: false);
        await Shot("study-new-word");
        check("a new word is shown first", _studyRun is { Left.Count: 17 } && Has(_stage, "trip") && Has(_stage, "поездка"));
        check("shown, it counts as begun", !set.Words.First().New);
        int guard = 0;
        bool showedWrong = false, showedRight = false;
        async Task Play(string kind, bool wrong)
        {
            guard = 0;
            while (_studyRun is { } run && !Has(_stage, L.F("{0} из {1}", run.Words.Count(w => !run.Bad.Contains(w)), run.Words.Count)) && guard++ < 160)
            {
                if (_studyPick != null)
                {
                    var plates = Plates(_stage);
                    var asked = FindAll<TextBlock>(_stage).Where(t => t.FontSize > 14 && t.IsVisible).Select(t => t.Text).ToList();
                    var w = Study.Words.FirstOrDefault(x => asked.Contains(x.Term) || asked.Contains(x.Meaning) && !plates.Any(p => AutomationProperties.GetName(p) == x.Meaning));
                    int at = kind == "truth" ? (w != null && Study.Words.Any(x => x == w && asked.Contains(x.Meaning)) ? 0 : 1) : plates.FindIndex(p => w != null && (AutomationProperties.GetName(p) == w.Meaning || AutomationProperties.GetName(p) == w.Term));
                    if (at < 0) { check($"{kind}: the right answer is among the others", false); return; }
                    bool slip = wrong && guard % 5 == 1;
                    int pick = slip ? (at + 1) % plates.Count : at;
                    if (slip && !showedWrong) await Shot("study-" + kind);
                    Click(plates[pick]);
                    if (slip && !showedWrong) { showedWrong = true; await Shot("study-" + kind + "-wrong", 500); }
                    else if (!slip && !showedRight) { showedRight = true; await Shot("study-" + kind + "-right", 300); }
                }
                await Task.Delay(40);
                if (_studyNext != null && _studyRun == run) _studyNext();
                await Task.Delay(30);
            }
        }
        await Play("choice", wrong: true);
        check($"nine new words shown and asked for, {_studyRun!.Bad.Count} of them more than once", _studyRun.Good.Count == 9 && _studyRun.Left.Count == 0 && set.Words.Take(9).All(w => w.Right > 0));
        await Shot("study-done");
        check("the end says how many, and what to look at again", ButtonIn(_stageDo, L.T("Ещё раз ошибки")).IsVisible);
        Press(ButtonIn(_stageDo, L.T("К словам")));
        await Shot("study-after", 700);
        check("today's portion is done", StudyToday(DateTime.Now).Fresh == 0 && Has(_studyBody, L.T("На сегодня всё")));

        // some days of it, for the rest of the pages
        var rnd = new Random(4);
        int i = 0;
        var now = DateTime.Now;
        foreach (var w in set.Words.Take(28))
        {
            i++;
            (w.Begun, w.Right, w.Wrong) = (now.AddDays(-9 + i / 5), 2 + rnd.Next(5), rnd.Next(4) == 0 ? 2 + rnd.Next(3) : 0);
            w.Score = w.Wrong > 0 ? 4 : rnd.Next(4);
            w.Last = now.AddDays(-1);
            w.Due = i % 3 == 0 ? now.AddMinutes(-20 * i) : now + StudyPlan.When[w.Score] * (0.2 + rnd.NextDouble() * 0.7);
        }
        for (int d = 1; d < 13; d++) if (d != 9) Study.Days[DateOnly.FromDateTime(now).AddDays(-d)] = new StudyDay { Right = 8 + rnd.Next(22), Wrong = rnd.Next(8) };
        Take2(Study);
        static void Take2(StudyBook b) { var irregular = b.Take(StudyText.Read("arise - arose - arisen - возникать\nbegin - began - begun - начинать\nchoose - chose - chosen - выбирать\nfall - fell - fallen - падать"), "Неправильные глаголы", 0, null, DateTime.Now); b.Sets.Remove(irregular); b.Sets.Add(irregular); }
        Study.Changed();
        GoStudy("");
        await Shot("study-today", 700);
        GoStudy("set:" + set.Id);
        await Shot("study-set", 700);
        check("every word of the list with when it comes again", Has(_studyBody, "Central Park") && Has(_studyBody, L.T("сейчас")));

        // ---- the other exercises
        showedWrong = showedRight = false;
        StartStudy("truth", 10, more: true);
        await Task.Delay(400);
        await Play("truth", wrong: true);
        check($"ten right-or-wrong in a row ({_studyRun!.Good.Count})", _studyRun.Good.Count == 10);
        StartStudy("build", [.. set.Words.Where(w => w.Term is "queue" or "slow down" or "Statue of Liberty").Concat(Study.Sets[1].Words.Take(1))], () => { });
        await Task.Delay(400);
        foreach (var name in new[] { "study-build", "study-build-phrase", "study-build-words", "study-build-forms" })
        {
            if (name == "study-build-forms") { _studyNext!(); await Task.Delay(150); }   // a new one: shown first
            var w = Study.Words.First(x => FindAll<TextBlock>(_stage).Any(t => t.IsVisible && t.FontSize > 14 && t.Text == x.Meaning));
            await Shot(name, 350);
            var parts = StudyAsk.Build(w, rnd)!;
            for (int n = 0; n < parts.Parts.Length; n++)
            {
                if (parts.Parts[n] == " ") continue;
                if (name == "study-build" && n < 3) { _studyLetter!(char.ToLowerInvariant(parts.Parts[n][0])); continue; }   // the keys
                Click(Plates(_stage).First(p => p.IsEnabled && AutomationProperties.GetName(p) == parts.Parts[n]));
            }
            if (name == "study-build") await Shot("study-build-right", 300);
            check($"{w.Term}: put together again", Has(_studyBody, L.T("Верно.")));
            _studyNext!();
            await Task.Delay(200);
        }
        check("and that was all of them", _studyRun!.Good.Count == 4 && _studyRun.Bad.Count == 0);
        StartStudy("pairs", 5, more: true);
        await Shot("study-pairs");
        var five = Plates(_stage);
        check($"five words and five meanings ({five.Count})", five.Count == 10);
        string MeansOf(Border p) => Study.Words.First(w => w.Term == AutomationProperties.GetName(p)).Meaning;
        var left = five.Where((_, n) => n % 2 == 0).ToList();
        var other = five.Where((_, n) => n % 2 == 1).ToList();
        Click(left[0]);
        Click(other.First(p => AutomationProperties.GetName(p) != MeansOf(left[0])));
        await Shot("study-pairs-wrong", 200);
        await Task.Delay(600);
        foreach (var p in left.Take(3)) { Click(p); Click(other.First(o => AutomationProperties.GetName(o) == MeansOf(p))); }
        await Shot("study-pairs-half", 900);
        foreach (var p in left.Skip(3)) { Click(other.First(o => AutomationProperties.GetName(o) == MeansOf(p))); Click(p); }
        await Task.Delay(300);
        check($"all five joined, one slip counted ({_studyRun!.Bad.Count})", _studyRun.Good.Count == 5 && _studyRun.Bad.Count == 1 && Has(_studyBody, "ошибок 1"));
        GoStudy("");
        await Task.Delay(300);

        // ---- the die
        RollForStudy();
        await Task.Delay(2600);
        check($"the die begins an exercise ({_studyRun?.Name})", _studyView == "play" && _studyRun?.Name.StartsWith("Кубик решил", StringComparison.Ordinal) == true);
        GoStudy("");

        // ---- settings, the report
        _settings.StudyLessons.Clear();
        _settings.StudyLessons.Add(new StudyHour { Day = DayOfWeek.Wednesday, At = 17 * 60 });
        GoStudy("setup");
        await Shot("study-setup", 700);
        FindAll<ScrollViewer>(_studyBody).First().ScrollToEnd();
        await Shot("study-setup-2", 300);
        _settings.StudyPupil = "Ваня";
        GoStudy("share");
        await Shot("study-share", 1500);
        if (_shared is var (picture, _)) File.WriteAllBytes(Path.Combine(folder, "study-report.png"), SharePicture.Png(picture));
        check("a report is drawn, and says the same in words", _shared is { Picture.PixelWidth: 1080 } && StudyReport().Text().Contains("Ваня"));
        Log.Write("own: the report in words: " + StudyReport().Text().ReplaceLineEndings(" / "));
        GoStudy("");

        // ---- the word by itself
        SetMode(Mode.Compact);
        _pinnedOpen = false;
        await Task.Delay(800);
        var due = set.Words.First(w => !w.New && w.Facts.Kind == 'v');
        (due.Score, due.Due) = (4, DateTime.Now.AddMinutes(-5));   // asked for from English: its answers are Russian
        PopWord(due, came: true);
        await Task.Delay(700);
        check("a card under the capsule with four answers", _wordCard is { IsVisible: true } && Plates(_wordCard).Count == 4 && _wordCard.Top > 0);
        SnapWindow(folder, "study-card", _wordCard!);
        int score = due.Score, wrong = due.Wrong;
        var answers = Plates(_wordCard!);
        Click(answers.First(p => AutomationProperties.GetName(p) != due.Meaning));
        await Task.Delay(500);
        SnapWindow(folder, "study-card-wrong", _wordCard!);
        check($"a wrong answer counts ({score} → {due.Score})", due.Wrong == wrong + 1 && _wordCard!.IsVisible);
        Press(ButtonIn(_wordCard!, L.T("Это тоже верно")));
        await Task.Delay(300);
        check("unless it is right too: then the mistake was none, and the two never meet again", due.Wrong == wrong && due.Score == Math.Max(0, score - 1) && Study.Alike.Count == 1);
        Press(ButtonIn(_wordCard!, L.T("Ещё слово")));
        await Task.Delay(500);
        check("another one on the same card", _wordAsked && _wordCard!.IsVisible);
        PopWord(Study.Words.First(w => w.New), came: true);
        await Task.Delay(500);
        SnapWindow(folder, "study-card-new", _wordCard!);
        // three without an answer: quiet
        (_settings.StudyMissed, _settings.StudyQuietOn) = (0, default);
        for (int n = 0; n < 3; n++) { PopWord(due, came: true); await Task.Delay(120); _wordCard!.Hide(animate: false); await Task.Delay(120); }
        check("three without an answer: quiet till tomorrow", StudyNotices.Quiet(_settings, DateTime.Now));
        (_settings.StudyMissed, _settings.StudyQuietOn) = (0, default);

        // ---- the reminders, each as it looks
        foreach (var kind in new[] { StudyNotices.Kind.Repeat, StudyNotices.Kind.LessonTomorrow, StudyNotices.Kind.LongAgo })
        {
            RemindStudy(kind, DateTime.Now);
            await Task.Delay(500);
            check($"a reminder: {kind}", _asked.Count == 1 && _asked[0].Card.IsVisible);
            SnapWindow(folder, "study-remind-" + kind.ToString().ToLowerInvariant(), _asked[0].Card);
        }
        _asked[0].Card.TestPress(0);
        await Task.Delay(1200);
        check("its button begins at once", _studyView == "play" && _mode == Mode.Expanded);
        GoStudy("");

        // ---- Home and the capsule
        _pinnedOpen = true;
        _settings.HomeWidgets = new() { ["study"] = "M", ["clock"] = "S", ["todo"] = "M", ["timer"] = "S" };
        _settings.HomeActions = _settings.HomeMusic = _settings.HomeWeather = _settings.HomeApps = false;
        _settings.Parts.InRight.Add(new MiniPart { Id = "study" });
        BuildMinis();
        BuildHome();
        TabHome.IsChecked = true;
        await Shot("study-home", 1400);
        var tile = _homeWidgets["study"].Tile;
        var choices = FindAll<Border>(tile).Where(b => b.IsVisible && b.Cursor == Cursors.Hand && b != tile && AutomationProperties.GetName(b).Length > 0).ToList();
        check($"the widget asks a word ({choices.Count} answers)", choices.Count is 4 or 0);
        if (choices.Count == 4)
        {
            int answers0 = Study.Today(DateTime.Now).Answers;
            Click(choices[1]);
            await Shot("study-home-answered", 400);
            check("and takes an answer without leaving Home", Study.Today(DateTime.Now).Answers == answers0 + 1 && TabHome.IsChecked == true);
        }
        SetMode(Mode.Compact);
        await Shot("study-capsule", 1200);
        _settings.Parts.InRight.Clear();
        BuildMinis();
        _settings.StudyLessons.Clear();

        // ---- the same in a light theme
        _pinnedOpen = true;
        _settings.DarkTheme = false;
        ApplyTheme();
        GoStudy("");
        TabStudy.IsChecked = true;
        Expand();
        await Shot("study-light", 1400);
        StartStudy("choice", 10, more: true);
        await Task.Delay(400);
        _studyPick!(0);
        await Shot("study-light-choice");
        GoStudy("set:" + set.Id);
        await Shot("study-light-set");
        GoStudy("add");
        _studyText!.Text = "queue - очередь\nfloor этаж\nбез перевода";
        await Shot("study-light-add", 900);
        SetMode(Mode.Compact);
        await Task.Delay(500);
        PopWord(due, came: true);
        await Task.Delay(600);
        SnapWindow(folder, "study-light-card", _wordCard!);
        _wordCard!.Hide(animate: false);
        _settings.DarkTheme = true;
        ApplyTheme();

        // ---- a whole base out of a file, in the old encoding: three thousand words, and the island doesn't stand still
        _study = new StudyBook(Path.Combine(home, "base.json"));
        _studyView = "";
        string[] en = ["ba", "de", "fi", "go", "hu", "ka", "le", "mi", "no", "pu", "ra", "se", "ti", "vo", "wu"], ru = ["ба", "де", "жи", "зо", "ку", "ла", "ме", "ни", "по", "ру", "са", "те", "фи", "хо", "чу"];
        var text = new System.Text.StringBuilder("Программа: База\r\n");
        for (int n = 0; n < 3000; n++)
        {
            if (n % 100 == 0) text.Append("\r\n# Урок ").Append(n / 100 + 1).Append("\r\n");
            text.Append(en[n / 225 % 15] + en[n / 15 % 15] + en[n % 15]).Append(" - ").Append(ru[n % 15] + ru[n / 225 % 15] + ru[n / 15 % 15]).Append("\r\n");
        }
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var base_ = Path.Combine(home, "База.txt");
        File.WriteAllText(base_, text.ToString(), System.Text.Encoding.GetEncoding(1251));
        async Task<int> Longest(Func<Task> act)   // the longest time nothing moved, ms
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double last = 0, most = 0;
            void Beat() { most = Math.Max(most, clock.Elapsed.TotalMilliseconds - last); last = clock.Elapsed.TotalMilliseconds; }
            var beat = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(5) };
            beat.Tick += (_, _) => Beat();
            beat.Start();
            await act();
            beat.Stop();
            Beat();
            return (int)most;
        }
        int still = await Longest(async () => await Task.Delay(4000));   // with nothing done (in Wine something waits two seconds now and then)
        Log.Write($"own: with nothing done it stands still {still} ms");
        bool Quick(int took, int most) => took < most || took < still + 200;
        int read = await Longest(async () => { OpenStudyFile(base_); await Task.Delay(2500); });
        check($"a base of 3000 words is read in one go of {read} ms", Has(_studyBody, "3000 слов, 30 уроков") && Quick(read, 1500));
        Snap(folder, "study-base-add");
        int kept = await Longest(async () => { Press(ButtonIn(_studyBody, "Добавить 3000 слов")); await Task.Delay(900); });
        check($"kept in {kept} ms", Study.Words.Count() == 3000 && Quick(kept, 1500));
        int asks = await Longest(async () => { StartStudy("choice", 15, more: false); await Task.Delay(500); for (int n = 0; n < 6; n++) { _studyNext?.Invoke(); await Task.Delay(120); _studyPick?.Invoke(1); await Task.Delay(120); } });
        check($"a question takes {asks} ms at most", Quick(asks, 700));
        int shows = await Longest(async () => { GoStudy("set:" + Study.Sets[0].Id); await Task.Delay(900); });
        check($"its page opens in {shows} ms", Quick(shows, 1200));
        Snap(folder, "study-base-set");
        GoStudy("");
        SetMode(Mode.Compact);
        _pinnedOpen = false;
        _study = new StudyBook(Path.Combine(home, "none.json"));
        // Home as the parts after this one know it
        (_settings.HomeWidgets, _settings.HomeActions, _settings.HomeMusic, _settings.HomeWeather, _settings.HomeApps, _settings.HiddenTabs) = was;
        TabHome.IsChecked = true;
        ApplyTabLayout();
        BuildHome();
    }

    /// <summary>"--run own &lt;folder&gt; edition --study": the edition for learning as it comes: what is in it, and that the rest isn't.</summary>
    private async Task OwnEditionAsync(string folder, Action<string, bool> check)
    {
        if (!Edition.Study) { check("this is the edition for learning (--study)", false); return; }
        async Task Shot(string name, int wait = 700) { await Task.Delay(wait); Snap(folder, name); }
        _settings.ForStudy();
        _settings.HomeButtons.Clear(); _settings.HomeMinis.Clear(); _settings.HomePlaces.Clear(); _settings.TileOrder.Clear();
        _study = new StudyBook(Path.Combine(folder, "edition-study.json"));
        if (FirstStudyList() is { } first) _study.Take(first, first.Name, first.Pace, null, DateTime.Now);
        ApplyTabLayout(); BuildMinis(); BuildHome(); UpdatePillRight();
        SetMode(Mode.Compact);
        await Shot("edition-capsule", 1500);
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        Expand();
        await Shot("edition-home", 1600);
        check($"five tabs: {string.Join(", ", PageTabs.Select(t => t.Content))}", PageTabs.Select(t => t.Name).SequenceEqual(StudyTabs));
        check("no other tab is seen, whatever the settings say", Tabs.Where(t => t != TabSettings && !StudyTabs.Contains(t.Name)).All(t => t.Visibility == Visibility.Collapsed));
        var offers = HomeOffers().Select(o => o.Key).ToList();
        check($"Home offers {offers.Count} things, none of them power, clean-up, music or a clipboard", offers.Count > 10 && !offers.Any(o => o.Contains("power") || o.Contains("sweep") || o.Contains("music", StringComparison.OrdinalIgnoreCase) || o.Contains("clip") || o.Contains("shutdown") || o.Contains("mic") || o.Contains("Weather")));
        check($"the parts of the capsule: {string.Join(", ", MiniKinds.Select(k => k.Id))}", MiniKinds.All(k => PartHere(k.Id)) && MiniKinds.Exists(k => k.Id == "study"));
        TabStudy.IsChecked = true;
        await Shot("edition-study", 1000);
        TabSettings.IsChecked = true;
        await Task.Delay(900);
        var names = new List<string>();
        for (int i = 0; i < SettingsNav.Children.Count; i++)
        {
            var nav = (RadioButton)SettingsNav.Children[i];
            if (nav.Visibility != Visibility.Visible) continue;
            nav.IsChecked = true;
            await Task.Delay(500);
            var captions = FindTiles(SettingsSections.Children[i]).Where(t => t.IsVisible).Select(CaptionOf).ToList();
            names.Add($"{nav.Content}: {string.Join(", ", captions.Select(c => c.Length > 0 ? c : "—"))}");
            Snap(folder, "edition-settings-" + i);
            SettingsScroll.ScrollToEnd();
            await Task.Delay(250);
            Snap(folder, "edition-settings-" + i + "-end");
        }
        foreach (var n in names) Log.Write("own: settings: " + n);
        string all = string.Join(" ", names);
        check("the settings say nothing of agents, clean-up, games or messages", !new[] { "CLAUDE", "Claude", "Очистка", "Сообщения", "Discord", "манг", "Снимки", "Команда" }.Any(all.Contains) && all.Contains("Звуки"));
        SetMode(Mode.Compact);
        await Task.Delay(700);
        _settings.CenterX = SystemParameters.PrimaryScreenWidth - 60;
        PlaceWindow();
        ShowStudyWelcome();
        await Task.Delay(500);
        check($"the island at the side of the screen: the welcome is seen whole ({_card!.Left:0} … {_card.Left + _card.ActualWidth:0} of {SystemParameters.PrimaryScreenWidth:0})", _card.Left >= 0 && _card.Left + _card.ActualWidth <= SystemParameters.PrimaryScreenWidth + 1);
        _settings.CenterX = null;
        PlaceWindow();
        ShowStudyWelcome();
        await Task.Delay(700);
        SnapWindow(folder, "edition-welcome", _card!);
        FindAll<Button>(_card!).Last(b => b.IsVisible && b.Content as string == L.T("Далее")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Task.Delay(500);
        SnapWindow(folder, "edition-welcome-2", _card!);
        FindAll<Button>(_card!).Last(b => b.IsVisible && b.Content as string == L.T("Начать")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Task.Delay(1200);
        check("the welcome ends at the words", _card == null && TabStudy.IsChecked == true && _mode == Mode.Expanded);
        check("nothing asks the internet or follows the computer", !_settings.MirrorNotifications && !_settings.TrackUsage && !_settings.TrackGames && _settings.CommandHotkey.Length == 0 && _lastWeather == null);
    }

    /// <summary>A picture of another window of ours, on a ground of its own.</summary>
    private static void SnapWindow(string folder, string name, Window w)
    {
        const double more = 2;
        int wide = (int)(w.ActualWidth * more), high = (int)(w.ActualHeight * more);
        var ground = new DrawingVisual();
        using (var dc = ground.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x5B, 0x6C, 0x8F)), null, new Rect(0, 0, w.ActualWidth, w.ActualHeight));
        var b = new RenderTargetBitmap(wide, high, 96 * more, 96 * more, PixelFormats.Pbgra32);
        b.Render(ground);
        b.Render((Visual)w.Content);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(b) } };
        using var s = File.Create(Path.Combine(folder, name + ".png"));
        png.Save(s);
    }
}
#endif
