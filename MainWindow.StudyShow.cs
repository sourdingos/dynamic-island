using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>Own: what of «Учёба» stands elsewhere: the widget that asks a word right on Home, the number for the capsule and the circles, the report for the teacher.</summary>
public partial class MainWindow
{
    // ================================================================ the number

    private (int Changes, long At, int Count) _studyCounted = (-1, 0, 0);

    /// <summary>How many wait today; counted anew once something has changed, or a minute later.</summary>
    private int StudyWaits()
    {
        long now = Environment.TickCount64;
        if (_studyCounted.Changes == Study.Changes && now - _studyCounted.At < 30_000) return _studyCounted.Count;
        _studyCounted = (Study.Changes, now, StudyWaiting(DateTime.Now));
        return _studyCounted.Count;
    }

    private MiniView.Face StudyFace()
    {
        int n = StudyWaits();
        return new("\uE7BE", n.ToString(Loc.Culture), n == 0 ? "" : n > 99 ? "99+" : n.ToString(Loc.Culture), Dim: n == 0);
    }

    private string StudyTip()
    {
        var (due, fresh) = StudyToday(DateTime.Now);
        return due + fresh == 0 ? L.T("на сегодня всё") : L.F("на повторение {0}, новых {1}", due, fresh);
    }

    // ================================================================ the widget

    /// <summary>A word and its answers; small: how many wait.</summary>
    private Action StudyWidget(Grid body)
    {
        if (_buildShape == WidgetSize.Small) return StudySmall(body);
        var blue = Acc(0x0A, 0x84, 0xFF);
        var count = W("", 12, FontWeights.SemiBold, Dim);
        DockPanel.SetDock(count, Dock.Right);
        var head = new DockPanel { Children = { count, Caption("\uE7BE", L.T("Слово"), blue) } };
        var asked = W("", 19, FontWeights.SemiBold);
        asked.Margin = new Thickness(0, 3, 0, 4);
        asked.TextTrimming = TextTrimming.CharacterEllipsis;
        var below = new Grid();
        var all = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(asked, Dock.Top);
        all.Children.Add(head);
        all.Children.Add(asked);
        all.Children.Add(below);
        body.Children.Add(all);

        StudyWord? on = null;
        bool said = false;
        int changes = -1;
        var goOn = new DispatcherTimer();
        goOn.Tick += (_, _) => { goOn.Stop(); on = null; Next(); };
        body.Unloaded += (_, _) => goOn.Stop();

        FrameworkElement Plate(string text, Action click, out Action<string> paint)
        {
            var words = W(text, text.Length > 30 ? 11 : 12.5, FontWeights.Medium);
            (words.TextAlignment, words.HorizontalAlignment, words.VerticalAlignment, words.TextWrapping, words.TextTrimming, words.Margin) =
                (TextAlignment.Center, HorizontalAlignment.Center, VerticalAlignment.Center, TextWrapping.Wrap, TextTrimming.CharacterEllipsis, new Thickness(8, 1, 8, 2));
            var plate = new Border { CornerRadius = new CornerRadius(11), Margin = new Thickness(2.5), Child = words, Cursor = Cursors.Hand, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent };
            plate.SetResourceReference(Border.BackgroundProperty, "WFill");
            AutomationProperties.SetName(plate, text);
            plate.MouseLeftButtonDown += (_, e) => e.Handled = true;
            plate.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
            paint = how =>
            {
                plate.Opacity = how == "off" ? 0.4 : 1;
                plate.Cursor = Cursors.Arrow;
                if ((how == "right" ? StudyRight : how == "wrong" ? StudyWrong : "") is not { Length: > 0 } c) return;
                var ink = Theme.Parse(c)!.Value;
                plate.Background = new SolidColorBrush(Color.FromArgb(0x40, ink.R, ink.G, ink.B));
                plate.BorderBrush = new SolidColorBrush(Color.FromArgb(0xC8, ink.R, ink.G, ink.B));
            };
            return plate;
        }

        void Next(bool more = false)
        {
            var now = DateTime.Now;
            below.Children.Clear();
            said = false;
            changes = Study.Changes;
            int waits = StudyWaits();
            count.Text = waits > 0 ? waits.ToString(Loc.Culture) : "";
            on = Study.Next(1, Study.Fresh(now, _settings.StudyNew), more, now).FirstOrDefault();
            if (on == null)
            {
                bool any = Study.Asked.Any();
                asked.Text = any ? L.T("На сегодня всё") : L.T("Слов пока нет");
                var go = Pill(W(any ? L.T("Повторить ещё") : L.T("Добавить слова"), 12, FontWeights.SemiBold), () => { if (any && Study.Asked.Any(w => !w.New)) Next(more: true); else OpenStudyTab(any ? "" : "add"); }, h: 32);
                (go.HorizontalAlignment, go.VerticalAlignment, go.Padding) = (HorizontalAlignment.Left, VerticalAlignment.Center, new Thickness(14, 0, 14, 0));
                below.Children.Add(go);
                return;
            }
            var w = on;
            var q = w.New ? null : StudyAsk.Choice(w, StudyAskBack(w), Study.Near(w), Study.Words.ToList(), Study.Alike, _studyChance);
            if (q == null)   // a new one is shown first
            {
                asked.Text = w.Term;
                var means = W(w.Meaning, 14);
                (means.TextWrapping, means.TextTrimming, means.MaxHeight) = (TextWrapping.Wrap, TextTrimming.CharacterEllipsis, 40);
                var got = Pill(W(L.T("Запомню"), 12, FontWeights.SemiBold), () => { Study.Begin(w, DateTime.Now); Study.Save(); Next(); }, h: 30);
                var known = Pill(W(L.T("Уже знаю"), 12, FontWeights.SemiBold), () => { Study.Knows(w, DateTime.Now); Study.Save(); Next(); }, h: 30);
                got.Padding = known.Padding = new Thickness(14, 0, 14, 0);
                known.Margin = new Thickness(6, 0, 0, 0);
                var two = new StackPanel { Orientation = Orientation.Horizontal, Children = { got, known } };
                DockPanel.SetDock(two, Dock.Bottom);
                below.Children.Add(new DockPanel { Children = { two, means } });
                return;
            }
            asked.Text = q.Asked;
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-2.5, 0, -2.5, -2.5) };
            var paints = new List<Action<string>>();
            for (int i = 0; i < q.Options.Count; i++)
            {
                int n = i;
                grid.Children.Add(Plate(q.Said(q.Options[i]), () =>
                {
                    if (said) return;
                    said = true;
                    int at = q.Options.IndexOf(w);
                    Study.Answer(w, n == at, DateTime.Now);
                    Study.Save();
                    changes = Study.Changes;
                    for (int k = 0; k < paints.Count; k++) paints[k](k == at ? "right" : k == n ? "wrong" : "off");
                    count.Text = StudyBack(w).TrimEnd('.').ToLower(Loc.Culture);
                    if (n == at) Character.Cheer();
                    goOn.Interval = TimeSpan.FromMilliseconds(n == at ? 1300 : 3200);
                    goOn.Start();
                }, out var paint));
                paints.Add(paint);
            }
            below.Children.Add(grid);
        }
        return () =>
        {
            if (goOn.IsEnabled || said) return;
            // asked elsewhere meanwhile, a list added, the time of a word has come
            if (on == null ? changes != Study.Changes || StudyWaits() > 0 : changes != Study.Changes && !(on.Due <= DateTime.Now || on.New && Study.Asked.Contains(on))) Next();
        };
    }

    private Action StudySmall(Grid body)
    {
        var blue = Acc(0x0A, 0x84, 0xFF);
        var number = W("", 40, FontWeights.Light, null, big: true);
        number.Margin = new Thickness(-1, -4, 0, 0);
        var of = W("", 11.5, FontWeights.SemiBold, Dim);
        of.TextWrapping = TextWrapping.Wrap;
        var streak = W("", 11.5, FontWeights.SemiBold, blue);
        streak.VerticalAlignment = VerticalAlignment.Bottom;
        body.Children.Add(new StackPanel { Children = { Caption("\uE7BE", L.T("Слова"), blue), number, of } });
        body.Children.Add(streak);
        int shown = -1;
        return () =>
        {
            int n = StudyWaits();
            if (shown == Study.Changes * 1000 + n) return;
            shown = Study.Changes * 1000 + n;
            number.Text = n.ToString(Loc.Culture);
            of.Text = n == 0 ? L.T("на сегодня всё") : Counted(n, L.T("слово"), L.T("слова"), L.T("слов")).Split(' ')[1] + " " + L.T("на сегодня");
            int days = Study.Streak(DateTime.Now);
            streak.Text = days > 1 ? L.F("{0} подряд", Counted(days, L.T("день"), L.T("дня"), L.T("дней"))) : "";
        };
    }

    // ================================================================ the report

    private StudySheet StudyReport()
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);
        var week = Enumerable.Range(0, 7).Select(i => Study.Days.GetValueOrDefault(today.AddDays(-i))).OfType<StudyDay>().ToList();
        int answers = week.Sum(d => d.Answers), right = week.Sum(d => d.Right);
        var far = StudyBook.How(Study.Asked);
        var sheet = new StudySheet { Pupil = _settings.StudyPupil.Trim(), Under = L.F("Английские слова, {0}", now.ToString("d MMMM yyyy", Loc.Culture)), From = now.AddDays(-13).ToString("d MMM", Loc.Culture) };
        sheet.Facts.Add((far.Known.ToString(Loc.Culture), L.T("выучено")));
        sheet.Facts.Add((far.Begun.ToString(Loc.Culture), L.T("учится")));
        sheet.Facts.Add((answers > 0 ? right * 100 / answers + "%" : "0", answers > 0 ? L.T("верно за неделю") : L.T("ответов за неделю")));
        int streak = Study.Streak(now);
        sheet.Facts.Add((streak.ToString(Loc.Culture), L.F("{0} подряд", Counted(streak, L.T("день"), L.T("дня"), L.T("дней")).Split(' ')[1])));
        sheet.Week = Counted(answers, L.T("ответ"), L.T("ответа"), L.T("ответов"));
        sheet.Sets.AddRange(Study.Sets.Where(s => s.On).Take(6).Select(s => (s.Name, StudyBook.How(s.Words))));
        sheet.Days.AddRange(Enumerable.Range(0, 14).Select(i => Study.Days.GetValueOrDefault(today.AddDays(i - 13)) ?? new StudyDay()));
        sheet.Hard.AddRange(Study.Hard(8).Select(w => (w.Term, w.Meaning, w.Wrong)));
        return sheet;
    }

    private UIElement StudyReportPage()
    {
        var picture = new Image { Stretch = Stretch.Uniform, MaxWidth = 262, MaxHeight = 390 };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        var frame = new Border { Child = picture, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.SizeAll, ToolTip = L.T("Потяните картинку в чат или в папку"), Margin = new Thickness(0, 0, 18, 0) };
        frame.SizeChanged += (_, _) => frame.Clip = new RectangleGeometry(new Rect(frame.RenderSize), 10, 10);
        MakeDraggable(frame, () => ShareFile() is { } f ? [f] : []);
        int asked = 0;
        async void Draw()
        {
            int n = ++asked;
            var sheet = StudyReport();
            var made = await StudyPicture.DrawAsync(sheet);
            if (n != asked) return;
            picture.Source = made;
            _shared = (made, L.T("Английские слова") + (sheet.Pupil.Length > 0 ? " " + sheet.Pupil : ""));
            Remeasure();
        }
        var name = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, MaxLength = 40, Text = _settings.StudyPupil };
        AutomationProperties.SetName(name, L.T("Имя ученика"));
        var pause = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        pause.Tick += (_, _) => { pause.Stop(); Draw(); };
        name.TextChanged += (_, _) => { _settings.StudyPupil = name.Text; _settings.SaveSoon(); pause.Stop(); pause.Start(); };
        Button Do(string style, string text, Action click)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = text, Margin = new Thickness(0, 0, 6, 6), Focusable = false };
            b.Click += (_, _) => click();
            return b;
        }
        var buttons = new WrapPanel
        {
            Margin = new Thickness(0, 14, 0, 0),
            Children =
            {
                Do("AccentPill", L.T("Скопировать картинку"), CopyShare), Do("Pill", L.T("Сохранить"), SaveShare),
                Do("Pill", L.T("Скопировать текстом"), () =>
                {
                    try { Clipboard.SetText(StudyReport().Text()); ShowToast("\uE8C8", L.T("Отчёт скопирован"), L.T("Вставьте его в чат: Ctrl+V")); }
                    catch (System.Runtime.InteropServices.ExternalException ex) { Log.Write("study: copy the report: " + ex.Message); }
                }),
            },
        };
        var right = new StackPanel
        {
            Children =
            {
                StudyWords(L.T("Чей это отчёт"), 12, ink: "Fg2"), new Border { Height = 5 }, AtelierPlaceholder(name, L.T("Имя ученика")), buttons,
                StudyWords(L.T("Картинку можно и просто перетащить в чат. Сам остров никому ничего не отправляет: слова и ответы хранятся только на этом компьютере."), 12, ink: "Fg2"),
            },
        };
        DockPanel.SetDock(frame, Dock.Left);
        Draw();
        return new DockPanel { Children = { frame, right } };
    }
}
