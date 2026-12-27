using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: a word comes by itself, a small card under the capsule with four answers, at moments chosen by chance (the word is not: the most forgotten one).
/// It keeps quiet in a game or a film, on a call, and when nobody is there; what was missed doesn't pile up. And the reminders: it is time to repeat, there is
/// a lesson soon, the computer has been switched on, it has been long. When each is due: Services/StudyNotices.cs.
/// </summary>
public partial class MainWindow
{
    private SideToast? _wordCard;
    /// <summary>The word on the card waits for an answer.</summary>
    private bool _wordAsked;
    /// <summary>It came by itself: one that is left without an answer counts.</summary>
    private bool _wordCame;
    private DateTime? _studyStartedDue;
    private const string AboutStudy = "study";
    private const int WordWaits = 120_000;
    /// <summary>Nothing comes in the first two minutes: the computer has just been switched on, everything is still starting.</summary>
    private readonly long _studyFrom = Environment.TickCount64 + 120_000;

    /// <summary>Each computer has moments of its own.</summary>
    private static readonly int StudySeed = Environment.MachineName.Aggregate(17, (n, c) => unchecked(n * 31 + c)) & 0xFFFF;

    /// <summary>Every second (from SlowTick).</summary>
    private void WatchStudy()
    {
        if (!StudyHere || Settings.ReadOnly || IsToolRun || _liveDemo) return;
        if (_slowCount % 10 == 3) _study?.Save();
        if (_slowCount % 3 != 1 || _wordCard is { IsVisible: true } || Environment.TickCount64 < _studyFrom) return;
        var now = DateTime.Now;
        int moment = StudyNotices.Reached(_settings, now, StudySeed);
        bool pops = moment >= 0 && Study.Sets.Count > 0;
        if (pops && StudyGoodTime(calm: true))
        {
            StudyNotices.Done(_settings, now, moment);
            _settings.Save();
            if (Study.Next(1, Study.Fresh(now, _settings.StudyNew), more: false, now).FirstOrDefault() is { } w) { PopWord(w, came: true); return; }
        }
        if (_asked.Any(a => a.About is AboutStudy) || !StudyGoodTime(calm: false)) return;
        var kind = StudyNotices.Due(_settings, now, Study.Sets.Count == 0 ? 0 : StudyWaiting(now), Study.LastDay?.ToDateTime(default) ?? (Study.Sets.Count > 0 ? Study.Sets.Min(s => s.Added) : null), _studyStartedDue);
        if (kind != StudyNotices.Kind.None) RemindStudy(kind, now);
    }

    private int StudyWaiting(DateTime now) => StudyToday(now) is var (due, fresh) ? due + fresh : 0;

    /// <summary>Somebody is there, and nothing is in the way: no game, no film, no call. <paramref name="calm"/>: nor is anything being typed, clicked or read in the island.</summary>
    private bool StudyGoodTime(bool calm)
    {
        double idle = Native.IdleSeconds();
        if (idle > 90 || _fullscreenHidden || _fullscreenFront || _gameMode || _recording.IsRecording || FocusMode.IsOn || _privacy.Mic.Count > 0 || _privacy.Camera.Count > 0 || Displaced) return false;
        return !calm || idle >= 1.5 && !_hidden && _mode == Mode.Compact && _cards.Count == 0 && !Typing;
    }

    /// <summary>The island is being arranged.</summary>
    private bool Displaced => _dragging || _editMode || _atelier;

    /// <summary>The computer was switched on or woke: a reminder after so many minutes, if it was asked for.</summary>
    private void StudyStarted(DateTime at) => _studyStartedDue = _settings.StudyAfterStart > 0 ? at.AddMinutes(_settings.StudyAfterStart) : null;

    // ================================================================ the word on a card

    /// <summary>Asked for by hand: whichever comes soonest.</summary>
    private void PopWordNow()
    {
        var now = DateTime.Now;
        if (Study.Next(1, Study.Fresh(now, _settings.StudyNew), more: true, now).FirstOrDefault() is not { } w)
        {
            ShowToast("\uE7BE", L.T("Слов пока нет"), L.T("Добавьте список, и слово будет приходить само"), () => OpenStudyTab("add"));
            return;
        }
        PopWord(w, came: false);
    }

    private void PopWord(StudyWord w, bool came)
    {
        if (_wordCard == null)
        {
            _wordCard = new SideToast { HideFromCapture = HideFromCapture };
            _wordCard.Gone += WordGone;
        }
        _wordCard.HideFromCapture = HideFromCapture;
        _wordCame = came;
        _wordAsked = true;
        _wordCard.Inside = w.New ? NewWordCard(w) : WordCard(w);
        if (came) Chime("study");
        _wordCard.Show(AlarmCardPlace(), "", null, "", null, null, WordWaits, under: true, sticky: true, counts: true);
        Stand(_wordCard);
        if (came) Character.Cheer();
        Log.Write("study: a word " + (came ? "came by itself" : "was asked for"));
    }

    private void WordGone()
    {
        if (_wordAsked && _wordCame)
        {
            if (StudyNotices.Missed(_settings, DateTime.Now)) Log.Write("study: three words without an answer, quiet till tomorrow");
            _settings.Save();
        }
        _wordAsked = false;
        StudyChanged();
    }

    private void WordAnswered()
    {
        _wordAsked = false;
        if (_settings.StudyMissed == 0) return;
        _settings.StudyMissed = 0;
        _settings.Save();
    }

    private void NoMoreWordsToday()
    {
        WordAnswered();
        _settings.StudyQuietOn = StudyNotices.Clock(_settings, DateTime.Now).Day;
        _settings.Save();
        _wordCard?.Hide(animate: true);
        ShowToast("\uE708", L.T("До завтра"), L.T("Сегодня слова больше не придут"), () => OpenStudyTab("setup"));
    }

    /// <summary>The frame of the card: a line above, the word, what is under it, and a line of small buttons.</summary>
    private (StackPanel All, StackPanel Middle, TextBlock Said, StackPanel Do) WordFrame(string above, string word, string note)
    {
        var sign = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(7), Background = TintText(StudyBlue), Margin = new Thickness(0, 0, 8, 0),
            Child = new TextBlock { Text = "\uE7BE", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var top = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, StudyWords(above, 11.5, ink: "Fg2") } };
        var big = StudyWords(word, StudySize(word, 22), strong: true);
        big.FontFamily = (FontFamily)FindResource("DisplayFont");
        big.Margin = new Thickness(0, 7, 0, 0);
        var middle = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var said = StudyWords("", 12, ink: "Fg2");
        var doing = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(doing, Dock.Right);
        var all = new StackPanel { Width = 344, Children = { top, big } };
        if (note.Length > 0) all.Children.Add(StudyWords(note, 12, ink: "Fg2"));
        all.Children.Add(middle);
        all.Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 1), MinHeight = 34, Children = { doing, said } });
        return (all, middle, said, doing);
    }

    private void WordButtons(StackPanel host, params (string Text, string Style, Action Click)[] buttons)
    {
        host.Children.Clear();
        foreach (var (text, style, click) in buttons)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = text, FontSize = 12, Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(4, 0, 0, 0), Focusable = false };
            b.Click += (_, _) => click();
            host.Children.Add(b);
        }
    }

    private (string, string, Action) NoMore => (L.T("Сегодня хватит"), "GhostPill", NoMoreWordsToday);

    /// <summary>After an answer: another one, if there is one to ask.</summary>
    private (string, string, Action)? OneMoreWord(StudyWord w)
    {
        var now = DateTime.Now;
        if (Study.Next(2, Study.Fresh(now, _settings.StudyNew), more: true, now).FirstOrDefault(x => x != w) is not { } next) return null;
        return (L.T("Ещё слово"), "Pill", () => PopWord(next, came: false));
    }

    private FrameworkElement NewWordCard(StudyWord w)
    {
        var (all, middle, said, doing) = WordFrame(L.T("новое слово"), w.Term, "");
        var means = StudyWords(w.Meaning, 16);
        middle.Margin = new Thickness(0, 3, 0, 4);
        middle.Children.Add(means);
        if (w.Note.Length > 0) middle.Children.Add(StudyWords(w.Note, 12, ink: "Fg2"));
        void After(string text)
        {
            WordAnswered();
            Study.Save();
            said.Text = text;
            WordButtons(doing, [.. new[] { OneMoreWord(w) }.OfType<(string, string, Action)>()]);
            _wordCard!.Stay(3500, counts: false);
        }
        WordButtons(doing, NoMore, (L.T("Уже знаю"), "Pill", () => { Study.Knows(w, DateTime.Now); After(L.T("Проверим через неделю.")); }),
            (L.T("Запомню"), "AccentPill", () => { Study.Begin(w, DateTime.Now); After(L.T("В следующий раз спросим.")); }));
        AutomationProperties.SetName(all, L.T("новое слово") + ": " + w.Term + ", " + w.Meaning);
        return all;
    }

    private FrameworkElement WordCard(StudyWord w)
    {
        var q = StudyAsk.Choice(w, StudyAskBack(w), Study.Near(w), Study.Words.ToList(), Study.Alike, _studyChance);
        if (q == null) return NewWordCard(w);
        var (all, middle, said, doing) = WordFrame(q.Back ? L.T("как это по-английски?") : L.T("что это значит?"), q.Asked, w.Note);
        AutomationProperties.SetName(all, q.Asked);
        var plates = new List<StudyPlate>();
        void Pick(int i)
        {
            if (!_wordAsked) return;
            WordAnswered();
            int at = q.Options.IndexOf(w);
            bool right = i == at;
            var was = Study.Answer(w, right, DateTime.Now);
            Study.Save();
            for (int n = 0; n < plates.Count; n++) plates[n].Paint(n == at ? "right" : n == i ? "wrong" : "off");
            if (right) { Character.Cheer(); PulseGlow(Theme.Parse(StudyRight)!.Value); } else if (i >= 0) Shake(plates[i].Plate);
            said.Text = (right ? L.T("Верно.") + " " : "") + StudyBack(w);
            var more = OneMoreWord(w);
            var chosen = i >= 0 ? q.Options[i] : null;
            WordButtons(doing, [.. new (string, string, Action)?[]
            {
                right || chosen == null ? null : (L.T("Это тоже верно"), "GhostPill", () =>
                {
                    Study.AlsoRight(w, chosen, was, DateTime.Now);
                    Study.Save();
                    plates[i].Paint("right");
                    said.Text = L.T("Запомнено: вместе не встретятся.");
                    WordButtons(doing, [.. new[] { more }.OfType<(string, string, Action)>()]);
                    _wordCard!.Stay(3500, counts: false);
                }), more,
            }.OfType<(string, string, Action)>()]);
            _wordCard!.Stay(right ? 3500 : 9000, counts: false);
        }
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 0) };
        for (int i = 0; i < q.Options.Count; i++)
        {
            int n = i;
            var p = MakeStudyPlate(q.Said(q.Options[i]), 40, () => Pick(n), size: 12.5);
            p.Plate.Margin = new Thickness(3);
            plates.Add(p);
            grid.Children.Add(p.Plate);
        }
        middle.Children.Add(grid);
        WordButtons(doing, NoMore, (L.T("Не знаю"), "GhostPill", () => Pick(-1)));
        _wordPick = Pick;
        return all;
    }

    /// <summary>Tests: the answer with this number.</summary>
    private Action<int>? _wordPick;

    // ================================================================ when the next one comes, in words

    private string StudyPopsWords(DateTime now)
    {
        if (!_settings.StudyPops) return L.T("Выключено. Слова только здесь, когда вы сами начнёте.");
        if (!Study.Asked.Any()) return L.T("Появится, как только будет список.");
        if (StudyNotices.Quiet(_settings, now)) return L.T("Сегодня больше не придёт. Завтра снова.");
        var (left, next) = StudyNotices.Ahead(_settings, now, StudySeed);
        string till = StudyTime(_settings.StudyTo);
        if (left == 0) return L.F("На сегодня всё. Завтра с {0}.", StudyTime(_settings.StudyFrom));
        return _settings.StudyEvery > 0 ? L.F("Следующее в {0}, потом до {1}.", StudyTime(next), till)
            : L.F("В случайный момент: сегодня ещё {0}, до {1}.", Counted(left, L.T("раз"), L.T("раза"), L.T("раз")), till);
    }

    private string StudyTime(int minute) => DateTime.Today.AddMinutes(minute % StudyPlan.Midnight).ToString(_settings.Clock12 ? "h:mm" : "HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    // ================================================================ reminders

    private void RemindStudy(StudyNotices.Kind kind, DateTime now)
    {
        var lesson = StudyNotices.NextLesson(_settings.StudyLessons, now);
        StudyNotices.Told(_settings, kind, now);
        _studyStartedDue = null;
        _settings.Save();
        var (due, fresh) = StudyToday(now);
        int all = due + fresh;
        string waits = all == 0 ? "" : string.Join(", ", new[] { due > 0 ? L.F("на повторение {0}", due) : "", fresh > 0 ? L.F("новых {0}", fresh) : "" }.Where(s => s.Length > 0));
        // what isn't known yet, the hardest first: that is what a lesson is prepared with
        var weak = Study.Asked.Where(w => !w.Known).OrderByDescending(w => w.Wrong).ThenByDescending(w => w.Score).ToList();
        string words = weak.Count == 0 ? L.T("всё выучено") : L.F("не выучено {0}: {1}", weak.Count, string.Join(", ", weak.Take(3).Select(w => Shorten(w.Term, 18)))) + (weak.Count > 3 ? "…" : "");
        void Begin()
        {
            OpenStudyTab();
            if (kind is StudyNotices.Kind.LessonSoon or StudyNotices.Kind.LessonTomorrow && weak.Count > 0) StartStudy("choice", [.. weak.Take(15)], () => GoStudy(""), L.T("К уроку"));
            else if (all > 0) StartStudy("choice", 15, more: false);
            else StartStudy("choice", StudyAtOnce, more: true);
        }
        (string, Action) begin = (L.T("Начать"), Begin), hour = (L.T("Через час"), () => { _settings.StudyAgainAt = DateTime.Now.AddHours(1); _settings.Save(); }), no = (L.T("Не сейчас"), () => { });
        var (title, text, buttons) = kind switch
        {
            StudyNotices.Kind.LessonSoon => (L.F("Урок в {0}", StudyTime((int)(lesson ?? now).TimeOfDay.TotalMinutes)), words, new[] { begin, no }),
            StudyNotices.Kind.LessonTomorrow => (L.F("Завтра урок в {0}", StudyTime((int)(lesson ?? now).TimeOfDay.TotalMinutes)), words, new[] { begin, no }),
            StudyNotices.Kind.Started => (L.F("Начните день со слов: {0}", all), waits, new[] { begin, no }),
            StudyNotices.Kind.LongAgo => (L.T("Слова начинают забываться"), all > 0 ? waits : L.T("пять минут, и они вернутся"), new[] { begin, no }),
            _ => (L.F("Пора повторить: {0}", WordsOf(all)), waits, new[] { begin, hour, (L.T("Завтра"), () => { }) }),
        };
        RingWithCard("reminder", AboutStudy, "\uE7BE", TintText(StudyBlue), title, text, () => OpenStudyTab(), sounds: true, buttons);
        Log.Write("study: reminder: " + kind);
    }

    // ================================================================ the island's menu

    private void StudyMenu_Opened(object sender, RoutedEventArgs e)
    {
        StudyPopsItem.IsChecked = _settings.StudyPops;
        StudyQuietItem.IsEnabled = _settings.StudyPops && !StudyNotices.Quiet(_settings, DateTime.Now);
    }

    private void StudyPopNow_Click(object sender, RoutedEventArgs e) => PopWordNow();

    private void StudyPops_Click(object sender, RoutedEventArgs e) => ToggleStudyPops();

    private void ToggleStudyPops()
    {
        _settings.StudyPops = !_settings.StudyPops;
        (_settings.StudyQuietOn, _settings.StudyMissed) = (default, 0);
        _settings.Save();
        StudyChanged(save: false);
    }

    private void StudyQuiet_Click(object sender, RoutedEventArgs e) => NoMoreWordsToday();
}
