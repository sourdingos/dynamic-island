using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: the exercises of «Учёба»: four answers, pairs against the clock, a word put together again, right or wrong. All of them ask for the same
/// words and change the same score. A new word is shown with what it means before it is asked for. With the mouse or the keys: 1–4, Enter, letters.
/// </summary>
public partial class MainWindow
{
    /// <summary>An exercise under way.</summary>
    private sealed class StudyRun
    {
        public required string Kind;
        public required string Name;
        public required List<StudyWord> Words;
        /// <summary>What is still to come: a word to be shown (a new one), or one to be asked for.</summary>
        public readonly List<(StudyWord Word, bool Show)> Left = [];
        public readonly HashSet<StudyWord> Good = [], Bad = [];
        public readonly DateTime Began = DateTime.Now;
        /// <summary>What a second time would be begun with.</summary>
        public required Action Again;
    }

    private StudyRun? _studyRun;
    // where the exercise stands: the question, a word about the answer, what can be done next, how far one is
    private readonly Grid _stage = new() { Height = 262 };
    private readonly TextBlock _stageSay = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _stageDo = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly ScaleTransform _stageFar = new(0, 1);
    private TextBlock? _stageCount;
    // what the keys do now
    private Action<int>? _studyPick;
    private Action? _studyNext;
    private Action<char>? _studyLetter;
    /// <summary>Goes on by itself after a right answer.</summary>
    private readonly DispatcherTimer _stageOn = new();

    // ================================================================ begun

    /// <param name="more">With whatever comes soonest where too few are due: somebody sat down to practise.</param>
    /// <param name="another">One portion of new words more than the day has.</param>
    private void StartStudy(string kind, int count, bool more, bool another = false)
    {
        var now = DateTime.Now;
        var words = Study.Next(count, Study.Fresh(now, _settings.StudyNew, another), more, now);
        StartStudy(kind, words, () => StartStudy(kind, count, more: true));
    }

    private void StartStudy(string kind, List<StudyWord> words, Action again, string? name = null)
    {
        if (kind == "build") words = [.. words.Where(w => StudyAsk.Build(w, _studyChance) != null)];
        if (words.Count == 0)
        {
            ShowToast("\uE7BE", L.T("Пока нечего спрашивать"), L.T("Добавьте слова или начните новую порцию"));
            return;
        }
        var run = new StudyRun { Kind = kind, Name = name ?? StudyKinds.First(k => k.Kind == kind).Name, Words = words, Again = again };
        if (kind != "pairs") run.Left.AddRange(StudySteps(words, _studyChance));
        _studyRun = run;
        GoStudy("play");
        StudyKeys();
    }

    /// <summary>Three new words are shown, then asked for, then the next three; those known already come first.</summary>
    private static List<(StudyWord, bool)> StudySteps(List<StudyWord> words, Random random)
    {
        var steps = words.Where(w => !w.New).Select(w => (w, false)).ToList();
        foreach (var three in words.Where(w => w.New).Chunk(3))
        {
            steps.AddRange(three.Select(w => (w, true)));
            steps.AddRange(three.OrderBy(_ => random.Next()).Select(w => (w, false)));
        }
        return steps;
    }

    private void ShowStudyRoll(int n)
    {
        int have = Math.Min(n, Study.Asked.Count());
        _studyStreak!.Text = n == 20 ? L.T("Двадцать! Сегодня вы в ударе") : n == 1 ? L.T("Единица: всего одно слово") : have < n ? L.F("Выпало {0}, но слов всего {1}", n, have) : L.F("Выпало {0}", n);
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Services.Motion.Reduced ? 700 : 900) };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            if (_studyView.Length > 0 || !StudyPage.IsVisible) return;
            var now = DateTime.Now;
            StartStudy("choice", Study.Next(n, Study.Fresh(now, _settings.StudyNew), more: true, now), RollAgain, L.F("Кубик решил: {0}", WordsOf(have)));
        };
        wait.Start();
        void RollAgain() { GoStudy(""); RollForStudy(); }
    }

    /// <summary>The exercise hears the keys.</summary>
    private void StudyKeys()
    {
        if (Settings.ReadOnly && App.TestRun) return;   // pictures never take the keyboard
        StudyPage.Focusable = true;
        StudyPage.FocusVisualStyle = null;
        if (!IsActive) Activate();
        Dispatcher.BeginInvoke(() => { if (_studyView == "play" && StudyPage.IsVisible) Keyboard.Focus(StudyPage); }, DispatcherPriority.Input);
    }

    private void StudyKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _studyView.Length > 0) { e.Handled = true; StudyGoBack(); return; }
        if (_studyView != "play" || e.OriginalSource is TextBox || Keyboard.Modifiers != ModifierKeys.None) return;
        int digit = e.Key is >= Key.D1 and <= Key.D9 ? e.Key - Key.D1 : e.Key is >= Key.NumPad1 and <= Key.NumPad9 ? e.Key - Key.NumPad1 : -1;
        if (e.Key == Key.Left) digit = 0;
        else if (e.Key == Key.Right) digit = 1;
        if (e.Key is Key.Enter or Key.Space) { e.Handled = true; _studyNext?.Invoke(); }
        else if (digit >= 0 && _studyPick != null) { e.Handled = true; _studyPick(digit); }
        // the key itself, not what the layout makes of it: it works with the Russian one on too
        else if (e.Key is >= Key.A and <= Key.Z && _studyLetter != null) { e.Handled = true; _studyLetter((char)('a' + (e.Key - Key.A))); }
    }

    // ================================================================ the stage

    private UIElement StudyStage(StudyRun run)
    {
        foreach (var e in new FrameworkElement[] { _stage, _stageSay, _stageDo }) if (e.Parent is Panel p) p.Children.Remove(e);
        _stageOn.Stop();
        _stageCount = StudyWords("", 12, ink: "Fg2");
        _studyEnd.Child = _stageCount;
        var far = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), RenderTransformOrigin = new Point(0, 0.5), RenderTransform = _stageFar, Background = TintText(StudyRight) };
        var track = new Border { Height = 3, CornerRadius = new CornerRadius(1.5), Child = far };
        track.SetResourceReference(Border.BackgroundProperty, "TrackBg");
        _stageFar.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _stageFar.ScaleX = 0;
        DockPanel.SetDock(_stageDo, Dock.Right);
        var foot = new DockPanel { Height = 44, Margin = new Thickness(4, 6, 4, 0), Children = { _stageDo, _stageSay } };
        var all = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Children = { track, _stage, foot } };
        if (run.Kind == "pairs") AskPairs(run); else StudyNextStep(run);
        return all;
    }

    /// <summary>The stage as it is to be seen now; what went before is over.</summary>
    private void SetStage(StudyRun run, UIElement view, string say = "", params (string Text, string Style, Action Click)[] buttons)
    {
        _stageOn.Stop();
        (_studyPick, _studyNext, _studyLetter) = (null, null, null);
        _stage.Children.Clear();
        _stage.Children.Add(view);
        Say(say, buttons);
        ShowStudyFar(run);
    }

    private void ShowStudyFar(StudyRun run)
    {
        double part = run.Words.Count == 0 ? 0 : (double)run.Good.Count / run.Words.Count;
        if (Services.Motion.Reduced) _stageFar.ScaleX = part;
        else _stageFar.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(part, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        if (_stageCount != null) _stageCount.Text = L.F("{0} из {1}", run.Good.Count, run.Words.Count);
    }

    private void Say(string text, params (string Text, string Style, Action Click)[] buttons) => Say(text, "Fg2", buttons);

    private void Say(string text, string ink, params (string Text, string Style, Action Click)[] buttons)
    {
        _stageSay.Text = text;
        _stageSay.Margin = new Thickness(0, 0, 10, 0);
        Inked(_stageSay, ink);
        _stageDo.Children.Clear();
        foreach (var (name, style, click) in buttons)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = name, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(15, 8, 15, 8), Focusable = false };
            b.Click += (_, _) => click();
            _stageDo.Children.Add(b);
        }
    }

    /// <summary>Next with a button, Enter, or by itself after a while (ms; 0: not).</summary>
    private void GoOn(StudyRun run, int ms)
    {
        void On() { if (_studyRun == run && _studyView == "play") StudyNextStep(run); }
        _studyNext = On;
        _stageOn.Stop();
        if (ms == 0) return;
        _stageOn.Interval = TimeSpan.FromMilliseconds(ms);
        _stageOnDo = On;
        if (!_stageOnSet) { _stageOnSet = true; _stageOn.Tick += (_, _) => { _stageOn.Stop(); if (StudyPage.IsVisible) _stageOnDo?.Invoke(); }; }
        _stageOn.Start();
    }

    private Action? _stageOnDo;
    private bool _stageOnSet;

    private void StudyNextStep(StudyRun run)
    {
        if (run.Kind == "pairs") { AskPairs(run); return; }
        if (run.Left.Count == 0) { StudyDone(run); return; }
        var (w, show) = run.Left[0];
        run.Left.RemoveAt(0);
        if (show) ShowNewWord(run, w);
        else if (run.Kind == "build") AskBuild(run, w);
        else if (run.Kind == "truth") AskTruth(run, w);
        else AskChoice(run, w);
    }

    /// <summary>What an answer did, in words: "Вернётся через 3 часа."</summary>
    private static string StudyBack(StudyWord w) => L.F("Вернётся {0}.", w.Score switch
    {
        5 => L.T("через полчаса"), 4 => L.T("через 3 часа"), 3 => L.T("завтра"), 2 => L.T("через 3 дня"), 1 => L.T("через неделю"), _ => L.T("через 3 недели"),
    });

    /// <summary>An answer in an exercise. A mistake brings the word back in a moment.</summary>
    private StudyPlan.Was StudyAnswered(StudyRun run, StudyWord w, bool right, bool again = true)
    {
        var was = Study.Answer(w, right, DateTime.Now);
        if (right) run.Good.Add(w);
        else
        {
            run.Bad.Add(w);
            if (again) run.Left.Insert(Math.Min(3, run.Left.Count), (w, false));
            else run.Good.Add(w);
        }
        if (right && run.Good.Count % 5 == 0) Character.Cheer();
        return was;
    }

    // ---------------------------------------------------------------- parts of a question

    private static double StudySize(string s, double most) => s.Length > 60 ? 16 : s.Length > 34 ? Math.Min(most, 19) : s.Length > 20 ? Math.Min(most, 24) : most;

    /// <summary>What is asked for, large, with a word above it and the note below.</summary>
    private StackPanel StudyAsked(string above, string asked, string note, double size = 30)
    {
        var top = StudyWords(above, 12, ink: "Fg2");
        var big = StudyWords(asked, StudySize(asked, size), strong: true);
        big.FontFamily = (FontFamily)FindResource("DisplayFont");
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0), Children = { top, big } };
        if (note.Length > 0) all.Children.Add(StudyWords(note, 12.5, ink: "Fg2"));
        foreach (TextBlock t in all.Children) (t.TextAlignment, t.HorizontalAlignment, t.Margin) = (TextAlignment.Center, HorizontalAlignment.Center, new Thickness(0, 2, 0, 2));
        return all;
    }

    /// <summary>A plate to be pressed: an answer. Painted: "right", "wrong", "picked", "off", "".</summary>
    private sealed record StudyPlate(Border Plate, Action<string> Paint, TextBlock Words);

    private StudyPlate MakeStudyPlate(string text, double high, Action click, string key = "", double size = 13.5)
    {
        var words = StudyWords(text, text.Length > 70 ? 11 : text.Length > 40 ? 12 : size);
        words.TextAlignment = TextAlignment.Center;
        words.HorizontalAlignment = HorizontalAlignment.Center;
        words.Margin = new Thickness(key.Length > 0 ? 24 : 10, 4, key.Length > 0 ? 24 : 10, 5);
        var ground = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1) };
        var light = Hovered(14);
        light.Opacity = 0;
        var inside = new Grid { Children = { ground, light, words } };
        if (key.Length > 0)
        {
            var k = StudyWords(key, 10.5, ink: "Fg3");
            k.Margin = new Thickness(11, 0, 0, 0);
            k.HorizontalAlignment = HorizontalAlignment.Left;
            inside.Children.Add(k);
        }
        var plate = new Border { MinHeight = high, Margin = new Thickness(4), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = inside };
        AutomationProperties.SetName(plate, text);
        plate.MouseEnter += (_, _) => light.Opacity = 1;
        plate.MouseLeave += (_, _) => light.Opacity = 0;
        plate.MouseLeftButtonDown += (_, e) => e.Handled = true;   // the island isn't dragged by it
        plate.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (plate.IsEnabled) click(); };
        void Paint(string how)
        {
            plate.IsEnabled = how is "" or "picked";
            plate.Opacity = how == "off" ? 0.4 : 1;
            var c = how switch { "right" => StudyRight, "wrong" => StudyWrong, "picked" => StudyBlue, _ => "" };
            if (c.Length > 0)
            {
                var ink = Theme.Parse(c)!.Value;
                ground.Background = new SolidColorBrush(Color.FromArgb(0x3C, ink.R, ink.G, ink.B));
                ground.BorderBrush = new SolidColorBrush(Color.FromArgb(0xC8, ink.R, ink.G, ink.B));
            }
            else { ground.SetResourceReference(Border.BackgroundProperty, "ChipBg"); ground.SetResourceReference(Border.BorderBrushProperty, "TileStroke"); }
            plate.Cursor = plate.IsEnabled ? Cursors.Hand : Cursors.Arrow;
        }
        Paint("");
        return new(plate, Paint, words);
    }

    private static void Shake(UIElement e)
    {
        if (Services.Motion.Reduced) return;
        var move = new TranslateTransform();
        e.RenderTransform = move;
        var a = new DoubleAnimationUsingKeyFrames();
        foreach (var (at, x) in new[] { (0, 0.0), (60, -6), (130, 5), (200, -4), (270, 2), (330, 0) }) a.KeyFrames.Add(new LinearDoubleKeyFrame(x, TimeSpan.FromMilliseconds(at)));
        move.BeginAnimation(TranslateTransform.XProperty, a);
    }

    // ================================================================ a new word

    private void ShowNewWord(StudyRun run, StudyWord w)
    {
        Study.Begin(w, DateTime.Now);
        void Known()
        {
            Study.Knows(w, DateTime.Now);
            run.Left.RemoveAll(s => s.Word == w);
            run.Good.Add(w);
            StudyNextStep(run);
        }
        var word = StudyAsked(L.T("новое слово"), w.Term, "", 34);
        var means = StudyWords(w.Meaning, 18);
        means.TextAlignment = TextAlignment.Center;
        means.Margin = new Thickness(0, 8, 0, 0);
        word.Children.Add(means);
        if (w.Note.Length > 0) { var note = StudyWords(w.Note, 12.5, ink: "Fg2"); note.TextAlignment = TextAlignment.Center; note.Margin = new Thickness(0, 6, 0, 0); word.Children.Add(note); }
        SetStage(run, word, L.T("Запомните перевод: через минуту спросим."), (L.T("Уже знаю"), "GhostPill", Known), (L.T("Дальше"), "AccentPill", () => StudyNextStep(run)));
        _studyNext = () => StudyNextStep(run);
    }

    // ================================================================ four answers

    /// <summary>A word is asked for in English at first; once it is nearly known, also the other way round.</summary>
    private bool StudyAskBack(StudyWord w) => w.Known && _studyChance.Next(2) == 0;

    private void AskChoice(StudyRun run, StudyWord w)
    {
        var q = StudyAsk.Choice(w, StudyAskBack(w), Study.Near(w), Study.Words.ToList(), Study.Alike, _studyChance);
        if (q == null)   // nothing to put beside it yet: put together, or only shown
        {
            if (StudyAsk.Build(w, _studyChance) != null) AskBuild(run, w); else { run.Good.Add(w); ShowNewWord(run, w); }
            return;
        }
        bool said = false;
        var plates = new List<StudyPlate>();
        void Pick(int i)
        {
            if (said || i >= q.Options.Count) return;
            said = true;
            int at = q.Options.IndexOf(w);
            bool right = i == at;
            var was = StudyAnswered(run, w, right);
            for (int n = 0; n < plates.Count; n++) plates[n].Paint(n == at ? "right" : n == i ? "wrong" : "off");
            if (right)
            {
                Say(L.T("Верно.") + " " + StudyBack(w), StudyNext(run));
                GoOn(run, 1150);
                return;
            }
            if (i >= 0) Shake(plates[i].Plate);
            var next = StudyNext(run);
            string about = L.F("{0}: {1}.", w.Term, w.Meaning) + " " + StudyBack(w);
            if (i < 0) Say(about, next);
            else
            {
                var chosen = q.Options[i];
                Say(about, (L.T("Это тоже верно"), "GhostPill", () =>
                {
                    Study.AlsoRight(w, chosen, was, DateTime.Now);
                    run.Bad.Remove(w);
                    run.Good.Add(w);
                    run.Left.RemoveAll(s => s.Word == w);
                    plates[i].Paint("right");
                    Say(L.F("Запомнено: «{0}» и «{1}» больше не встретятся в одном вопросе.", q.Said(chosen), q.Said(w)), next);
                    GoOn(run, 2600);
                }), next);
            }
            GoOn(run, 0);
        }
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-4, 0, -4, 0) };
        for (int i = 0; i < q.Options.Count; i++)
        {
            int n = i;
            var p = MakeStudyPlate(q.Said(q.Options[i]), 56, () => Pick(n), (i + 1).ToString(Loc.Culture));
            plates.Add(p);
            grid.Children.Add(p.Plate);
        }
        var view = new DockPanel();
        DockPanel.SetDock(grid, Dock.Bottom);
        view.Children.Add(grid);
        view.Children.Add(StudyAsked(q.Back ? L.T("как это по-английски?") : L.T("что это значит?"), q.Asked, w.Note));
        SetStage(run, view, "", (L.T("Не знаю"), "GhostPill", () => Pick(-1)));
        _studyPick = Pick;
    }

    private (string, string, Action) StudyNext(StudyRun run) => (L.T("Дальше"), "AccentPill", () => { if (_studyRun == run) StudyNextStep(run); });

    // ================================================================ put together again

    private void AskBuild(StudyRun run, StudyWord w)
    {
        if (StudyAsk.Build(w, _studyChance) is not { } b) { run.Good.Add(w); StudyNextStep(run); return; }
        int at = 0, slips = 0, may = b.Letters && b.Tiles.Length > 6 ? 1 : 0;
        bool done = false;
        var slots = new List<(Border Box, TextBlock Text)>();
        var places = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 14) };
        foreach (var part in b.Parts)
        {
            if (part == " ") { places.Children.Add(new Border { Width = 14 }); slots.Add((new Border(), new TextBlock())); continue; }
            var t = StudyWords("", b.Letters ? 18 : 15, strong: true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.TextWrapping = TextWrapping.NoWrap;
            var box = new Border { MinWidth = b.Letters ? 30 : 84, Height = 38, Margin = new Thickness(2), Padding = new Thickness(b.Letters ? 2 : 10, 0, b.Letters ? 2 : 10, 2), BorderThickness = new Thickness(0, 0, 0, 2), Child = t };
            box.SetResourceReference(Border.BorderBrushProperty, "TrackBg");
            slots.Add((box, t));
            places.Children.Add(box);
        }
        var tiles = new List<StudyPlate>();
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 560 };
        for (int i = 0; i < b.Tiles.Length; i++)
        {
            int n = i;
            var p = MakeStudyPlate(b.Tiles[i], 40, () => Put(n), size: b.Letters ? 17 : 14);
            p.Plate.Margin = new Thickness(3);
            p.Words.Margin = new Thickness(b.Letters ? 13 : 16, 3, b.Letters ? 13 : 16, 5);
            p.Words.TextWrapping = TextWrapping.NoWrap;
            tiles.Add(p);
            row.Children.Add(p.Plate);
        }
        void Fill(string part, string ink = "Fg")
        {
            slots[at].Text.Text = part;
            Inked(slots[at].Text, ink);
            at++;
            while (at < b.Parts.Length && b.Parts[at] == " ") at++;
        }
        void Put(int n)
        {
            if (done || !tiles[n].Plate.IsEnabled) return;
            if (b.Tiles[n] != b.Parts[at])
            {
                slips++;
                Shake(tiles[n].Plate);
                Say(slips > may ? L.T("Не то. Слово вернётся ещё раз.") : L.T("Не то, попробуйте другую."), Hint());
                return;
            }
            Fill(b.Tiles[n]);
            tiles[n].Plate.IsEnabled = false;
            tiles[n].Plate.Opacity = 0.18;
            if (at >= b.Parts.Length) End();
        }
        (string, string, Action) Hint() => (L.T("Подсказать"), "GhostPill", () =>
        {
            if (done) return;
            slips += 2;
            int n = Enumerable.Range(0, tiles.Count).First(i => tiles[i].Plate.IsEnabled && b.Tiles[i] == b.Parts[at]);
            Put(n);
        });
        void End()
        {
            done = true;
            bool right = slips <= may;
            StudyAnswered(run, w, right);
            foreach (var (box, _) in slots) box.BorderBrush = TintText(right ? StudyRight : StudyBegun);
            Say((right ? L.T("Верно.") : L.F("{0}: {1}.", w.Term, w.Meaning)) + " " + StudyBack(w), StudyNext(run));
            GoOn(run, right ? 1300 : 0);
        }
        var view = new DockPanel();
        DockPanel.SetDock(row, Dock.Bottom);
        DockPanel.SetDock(places, Dock.Bottom);
        view.Children.Add(row);
        view.Children.Add(places);
        view.Children.Add(StudyAsked(w.Facts.Kind == 'f' ? L.T("соберите три формы глагола") : b.Letters ? L.T("соберите слово по-английски") : L.T("соберите фразу по-английски"), w.Meaning, w.Note, 26));
        SetStage(run, view, b.Letters ? L.T("Можно набирать на клавиатуре.") : "", Hint());
        _studyLetter = c =>
        {
            if (done || !b.Letters) return;
            // of two alike either will do
            int n = Enumerable.Range(0, tiles.Count).FirstOrDefault(i => tiles[i].Plate.IsEnabled && string.Equals(b.Tiles[i], c.ToString(), StringComparison.OrdinalIgnoreCase) && b.Tiles[i] == b.Parts[at], -1);
            if (n < 0) n = Enumerable.Range(0, tiles.Count).FirstOrDefault(i => tiles[i].Plate.IsEnabled && string.Equals(b.Tiles[i], c.ToString(), StringComparison.OrdinalIgnoreCase), -1);
            if (n >= 0) Put(n);
        };
    }

    // ================================================================ right or wrong

    private void AskTruth(StudyRun run, StudyWord w)
    {
        if (StudyAsk.Truth(w, Study.Near(w), Study.Words.ToList(), Study.Alike, _studyChance) is not { } q) { AskChoice(run, w); return; }
        bool said = false;
        StudyPlate yes = null!, no = null!;
        void Pick(int i)
        {
            if (said || i > 1) return;
            said = true;
            bool right = i == 0 == q.Right;
            StudyAnswered(run, w, right, again: false);
            (i == 0 ? yes : no).Paint(right ? "right" : "wrong");
            (i == 0 ? no : yes).Paint("off");
            if (!right) Shake((i == 0 ? yes : no).Plate);
            Say((right ? L.T("Точно.") + " " : L.T("Нет.") + " ") + L.F("{0}: {1}.", w.Term, w.Meaning) + " " + StudyBack(w), StudyNext(run));
            GoOn(run, right ? q.Right ? 900 : 1700 : 0);
        }
        yes = MakeStudyPlate(L.T("Верно"), 60, () => Pick(0), "1", 15);
        no = MakeStudyPlate(L.T("Неверно"), 60, () => Pick(1), "2", 15);
        var two = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-4, 0, -4, 0), Children = { yes.Plate, no.Plate } };
        var word = StudyAsked(L.T("это так?"), w.Term, "", 30);
        var means = StudyWords(q.Shown.Meaning, StudySize(q.Shown.Meaning, 20));
        means.TextAlignment = TextAlignment.Center;
        means.HorizontalAlignment = HorizontalAlignment.Center;
        means.Margin = new Thickness(0, 6, 0, 0);
        word.Children.Add(means);
        var view = new DockPanel();
        DockPanel.SetDock(two, Dock.Bottom);
        view.Children.Add(two);
        view.Children.Add(word);
        SetStage(run, view, "");
        _studyPick = Pick;
    }

    // ================================================================ pairs

    private void AskPairs(StudyRun run)
    {
        var still = run.Words.Where(w => !run.Good.Contains(w)).ToList();
        if (still.Count == 0) { StudyDone(run); return; }
        var five = StudyAsk.Pairs(still, [.. Study.Asked.Where(w => !run.Good.Contains(w))], 5, Study.Alike, _studyChance);
        if (five.Count < 2) five = StudyAsk.Pairs(still, Study.Words.ToList(), 5, Study.Alike, _studyChance);
        if (five.Count < 2) { run.Left.Clear(); foreach (var w in still) run.Good.Add(w); StudyDone(run); return; }
        foreach (var w in five) if (!run.Words.Contains(w)) run.Words.Add(w);   // taken along to make it five
        var right = five.OrderBy(_ => _studyChance.Next()).ToList();
        int pick = -1, slips = 0, left = five.Count;
        bool english = true;
        var began = DateTime.MinValue;
        var slipped = new HashSet<StudyWord>();
        List<StudyPlate> a = [], b = [];
        void Take(bool en, int i)
        {
            if (began == DateTime.MinValue) began = DateTime.Now;
            var side = en ? a : b;
            if (!side[i].Plate.IsEnabled) return;
            if (pick < 0 || english == en)
            {
                if (pick >= 0) (english ? a : b)[pick].Paint("");
                (pick, english) = (i, en);
                side[i].Paint("picked");
                return;
            }
            int x = en ? i : pick, y = en ? pick : i;
            pick = -1;
            var (word, means) = (five[x], right[y]);
            if (word == means)
            {
                a[x].Paint("right");
                b[y].Paint("right");
                foreach (var p in new[] { a[x], b[y] }) Fade(p.Plate, 0.3, Services.Motion.Reduced ? 1 : 500, 250);
                if (word.New) Study.Begin(word, DateTime.Now);
                StudyAnswered(run, word, !slipped.Contains(word), again: false);
                run.Good.Add(word);
                ShowStudyFar(run);
                if (--left == 0) Over();
                return;
            }
            slips++;
            slipped.Add(word);
            a[x].Paint("wrong");
            b[y].Paint("wrong");
            Shake(a[x].Plate);
            Shake(b[y].Plate);
            var back = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(520) };
            back.Tick += (_, _) => { back.Stop(); foreach (var p in new[] { a[x], b[y] }) p.Paint(""); if (pick >= 0) (english ? a : b)[pick].Paint("picked"); };
            back.Start();
        }
        string Clock() => began == DateTime.MinValue ? L.T("Время пойдёт с первого нажатия.") : L.F("{0} с", (int)(DateTime.Now - began).TotalSeconds) + (slips > 0 ? " · " + L.F("ошибок {0}", slips) : "");
        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        tick.Tick += (_, _) => { if (left == 0 || _studyRun != run) tick.Stop(); else if (StudyPage.IsVisible && began != DateTime.MinValue) _stageSay.Text = Clock(); };
        void Over()
        {
            tick.Stop();
            string took = L.F("{0} с", Math.Max(1, (int)Math.Round((DateTime.Now - began).TotalSeconds)));
            Character.Cheer();
            Say(slips == 0 ? L.F("Без ошибок за {0}.", took) : L.F("Готово за {0}, ошибок {1}.", took, slips), StudyNext(run));
            GoOn(run, 0);
        }
        var grid = new Grid { Margin = new Thickness(-4, 6, -4, 0), VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i < five.Count; i++)
        {
            int n = i;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            a.Add(MakeStudyPlate(five[i].Term, 40, () => Take(true, n)));
            b.Add(MakeStudyPlate(right[i].Meaning, 40, () => Take(false, n)));
            foreach (var (p, col) in new[] { (a[i].Plate, 0), (b[i].Plate, 1) }) { p.Margin = new Thickness(4, 3, 4, 3); Grid.SetRow(p, i); Grid.SetColumn(p, col); grid.Children.Add(p); }
        }
        SetStage(run, grid, Clock());
        tick.Start();
    }

    // ================================================================ done

    private void StudyDone(StudyRun run)
    {
        int all = run.Words.Count, clean = run.Words.Count(w => !run.Bad.Contains(w));
        var now = DateTime.Now;
        var took = now - run.Began;
        var number = StudyWords(L.F("{0} из {1}", clean, all), 40, strong: true);
        number.FontFamily = (FontFamily)FindResource("DisplayFont");
        var about = StudyWords((clean == all ? L.T("всё верно с первого раза") : L.T("верно с первого раза")) + " · " + (took.TotalMinutes < 1 ? L.F("{0} с", Math.Max(1, (int)took.TotalSeconds)) : L.F("{0} мин", (int)Math.Round(took.TotalMinutes))), 13, ink: "Fg2");
        var view = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { number, about } };
        var missed = run.Words.Where(run.Bad.Contains).ToList();
        if (missed.Count > 0)
        {
            var list = StudyWords(string.Join(Environment.NewLine, missed.Take(5).Select(w => w.Term + ": " + w.Meaning)) + (missed.Count > 5 ? Environment.NewLine + L.F("и ещё {0}", missed.Count - 5) : ""), 12.5);
            list.Margin = new Thickness(0, 12, 0, 0);
            view.Children.Add(list);
        }
        int streak = Study.Streak(now);
        if (streak > 1) view.Children.Add(StudyWords(L.F("{0} подряд", Counted(streak, L.T("день"), L.T("дня"), L.T("дней"))), 12.5, ink: "Accent"));
        foreach (TextBlock t in view.Children) (t.TextAlignment, t.HorizontalAlignment) = (TextAlignment.Center, HorizontalAlignment.Center);

        var buttons = new List<(string, string, Action)> { (L.T("К словам"), "GhostPill", () => GoStudy("")) };
        if (missed.Count > 0) buttons.Add((L.T("Ещё раз ошибки"), "Pill", () => StartStudy("choice", missed, run.Again, L.T("Работа над ошибками"))));
        buttons.Add((L.T("Ещё раз"), "AccentPill", run.Again));
        SetStage(run, view, "", [.. buttons]);
        _studyNext = run.Again;
        Character.Cheer();
        MenuBuddy.Cheer();
        if (clean == all && all > 1) PulseGlow(Theme.Parse(StudyRight)!.Value);
        StudyChanged();
    }
}
