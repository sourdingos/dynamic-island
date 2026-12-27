using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>Own: «Учёба» → its settings: when a word comes by itself, how many new ones a day, and the reminders, each on or off by itself.</summary>
public partial class MainWindow
{
    /// <summary>A time of the day, each half an hour.</summary>
    private ComboBox StudyTimeBox(string name, Func<int> get, Action<int> set)
    {
        var box = new ComboBox { Style = (Style)FindResource("SoftCombo"), Width = 92, Height = 34, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, name);
        for (int m = 0; m < StudyPlan.Midnight; m += 30) box.Items.Add(StudyTime(m));
        box.SelectedIndex = Math.Clamp((get() + 15) / 30, 0, 47);
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex < 0) return; set(box.SelectedIndex * 30); _settings.Save(); };
        return box;
    }

    private UIElement StudySetupPage()
    {
        var page = new StackPanel { Margin = new Thickness(0, 0, 2, 0) };
        StackPanel Row(string name, params UIElement[] what)
        {
            var label = StudyWords(name, 13);
            label.Width = 92;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { label } };
            foreach (var w in what) row.Children.Add(w);
            return row;
        }
        TextBlock Between(string text) { var t = StudyWords(text, 13, ink: "Fg2"); t.Margin = new Thickness(8, 0, 8, 0); return t; }

        // ---- by itself
        var next = SettingsHint("");
        var more = new StackPanel();
        UIElement times = null!;
        times = SettingsSlider(L.T("Сколько раз в день"), 1, 24, 1, () => _settings.StudyTimes, v => { _settings.StudyTimes = v; Told(); }, v => v.ToString(Loc.Culture));
        var hours = Row(L.T("С"), StudyTimeBox(L.T("С какого времени"), () => _settings.StudyFrom, v => { _settings.StudyFrom = v; Told(); }), Between(L.T("до")), StudyTimeBox(L.T("До какого времени"), () => _settings.StudyTo, v => { _settings.StudyTo = v; Told(); }));
        void Told()
        {
            next.Text = StudyPopsWords(DateTime.Now);
            times.Visibility = _settings.StudyEvery == 0 ? Visibility.Visible : Visibility.Collapsed;
            more.Opacity = _settings.StudyPops ? 1 : 0.45;
            more.IsEnabled = _settings.StudyPops;
        }
        var pops = SettingsSwitch(L.T("Слово само приходит на экран"), () => _settings.StudyPops, v => { _settings.StudyPops = v; (_settings.StudyQuietOn, _settings.StudyMissed) = (default, 0); Told(); });
        more.Children.Add(SettingsChoice(L.T("Когда"), "StudyWhen", [("0", L.T("Случайно")), ("30", L.T("Раз в 30 мин")), ("60", L.T("Раз в час")), ("120", L.T("Раз в 2 ч")), ("180", L.T("Раз в 3 ч"))],
            () => _settings.StudyEvery.ToString(), v => { _settings.StudyEvery = int.Parse(v); Told(); Remeasure(); }));
        more.Children.Add(times);
        more.Children.Add(hours);
        var show = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Показать сейчас"), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left, Focusable = false };
        show.Click += (_, _) => PopWordNow();
        Told();
        page.Children.Add(SettingsTile(L.T("СЛОВО САМО"), pops, next, more,
            SettingsHint(L.T("Приходит самое забытое. В играх, на полном экране, во время звонка и когда вас нет за компьютером слово не приходит. Пропущенные не копятся: после трёх карточек без ответа остров молчит до завтра.")), show));

        // ---- new ones
        page.Children.Add(SettingsTile(L.T("НОВЫЕ СЛОВА"),
            SettingsChoice(L.T("В день"), "StudyNew", [("0", L.T("Порцией из списка")), ("3", "3"), ("5", "5"), ("10", "10"), ("15", "15"), ("20", "20")], () => _settings.StudyNew.ToString(), v => _settings.StudyNew = int.Parse(v)),
            SettingsHint(L.T("Порция это слова, между которыми в списке нет пустой строки. Список совсем без пустых строк делится сам, примерно по десять. Больше одной порции в день можно взять кнопкой «Ещё порцию новых»."))));

        // ---- reminders
        var repeat = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        var at = StudyTimeBox(L.T("Во сколько напоминать"), () => _settings.StudyRemindAt, v => { _settings.StudyRemindAt = v; _settings.StudyRemindedOn = default; });
        at.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(at, Dock.Left);
        repeat.Children.Add(at);
        repeat.Children.Add(SettingsSwitch(L.T("Пора повторить: каждый день, если есть что"), () => _settings.StudyRemind, v => _settings.StudyRemind = v));

        var lessons = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        var day = new ComboBox { Style = (Style)FindResource("SoftCombo"), Width = 134, Height = 34 };
        AutomationProperties.SetName(day, L.T("День урока"));
        DayOfWeek[] week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];
        string DayName(DayOfWeek d) { var n = Loc.Culture.DateTimeFormat.GetDayName(d); return char.ToUpper(n[0], Loc.Culture) + n[1..]; }
        foreach (var d in week) day.Items.Add(DayName(d));
        day.SelectedIndex = 0;
        int hour = 17 * 60;
        void ShowLessons()
        {
            lessons.Children.Clear();
            foreach (var l in _settings.StudyLessons.OrderBy(l => Array.IndexOf(week, l.Day)).ThenBy(l => l.At).ToList())
            {
                var chip = new Button { Style = (Style)FindResource("ToolChip"), Content = DayName(l.Day) + ", " + StudyTime(l.At) + "   ✕", Margin = new Thickness(0, 0, 6, 8), ToolTip = L.T("Убрать"), Focusable = false };
                chip.Click += (_, _) => { _settings.StudyLessons.Remove(l); _settings.Save(); ShowLessons(); };
                lessons.Children.Add(chip);
            }
            lessons.Visibility = _settings.StudyLessons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Remeasure();
        }
        var add = new Button { Style = (Style)FindResource("Pill"), Content = L.T("Добавить урок"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Focusable = false };
        add.Click += (_, _) =>
        {
            var d = week[Math.Max(0, day.SelectedIndex)];
            if (!_settings.StudyLessons.Exists(l => l.Day == d && l.At == hour)) _settings.StudyLessons.Add(new StudyHour { Day = d, At = hour });
            _settings.Save();
            ShowLessons();
        };
        var time = StudyTimeBox(L.T("Во сколько урок"), () => hour, v => hour = v);
        time.Margin = new Thickness(8, 0, 0, 0);
        ShowLessons();

        page.Children.Add(SettingsTile(L.T("НАПОМИНАНИЯ"),
            repeat,
            SettingsSwitch(L.T("Скоро урок: накануне вечером и за час, с невыученными словами"), () => _settings.StudyLessonRemind, v => _settings.StudyLessonRemind = v),
            lessons,
            new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12), Children = { day, time, add } },
            SettingsSwitch(L.T("Давно не занимались: через три дня, потом не чаще раза в неделю"), () => _settings.StudyLongAgo, v => _settings.StudyLongAgo = v),
            new Border { Margin = new Thickness(0, 4, 0, 8), Child = StudyWords(L.T("После включения компьютера или сна"), 12.5) },
            SettingsChoice(L.T("Через"), "StudyStart", [("0", L.T("Не напоминать")), ("5", L.T("5 мин")), ("10", L.T("10 мин")), ("15", L.T("15 мин")), ("30", L.T("30 мин"))], () => _settings.StudyAfterStart.ToString(), v => { _settings.StudyAfterStart = int.Parse(v); }),
            SettingsHint(L.T("Звук слова и напоминаний выбирается в настройках острова: «Уведомления» → «Звуки»."))));
        return page;
    }

    // ================================================================ the first start of the edition for learning

    private void ShowStudyWelcome(int step = 0)
    {
        var (win, body, buttons, title) = OpenCard(464);
        void Render()
        {
            body.Children.Clear();
            buttons.Children.Clear();
            if (step == 0)
            {
                title.Text = L.T("Английские слова теперь рядом");
                body.Children.Add(CardRow("\uE7C9", L.T("Нажмите на остров наверху экрана"), L.T("Он раскроется: на главной уже ждёт первое слово.")));
                body.Children.Add(CardRow("\uE7BE", L.T("Вкладка «Учёба»"), L.T("Четыре упражнения, ваши списки и программа от преподавателя. Пример на 41 слово уже внутри.")));
                body.Children.Add(CardRow("\uE8BD", L.T("Слово приходит само"), L.T("Маленькая карточка под островом в случайный момент. В играх, на звонке и когда вас нет, остров молчит. Кнопка «Сегодня хватит» выключает её до завтра.")));
                body.Children.Add(CardRow("\uE72E", L.T("Всё остаётся на этом компьютере"), L.T("Программа не выходит в интернет, регистрация не нужна.")));
                buttons.Children.Add(CardButton(L.T("Далее"), "AccentPill", () => { step = 1; Render(); }));
                return;
            }
            title.Text = L.T("Когда присылать слова");
            body.Children.Add(SettingsSwitch(L.T("Слово само приходит на экран"), () => _settings.StudyPops, v => _settings.StudyPops = v));
            body.Children.Add(SettingsSlider(L.T("Сколько раз в день"), 1, 24, 1, () => _settings.StudyTimes, v => _settings.StudyTimes = v, v => v.ToString(Loc.Culture)));
            var hours = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 10) };
            foreach (var part in new UIElement[]
            {
                StudyWords(L.T("С"), 13), StudyTimeBox(L.T("С какого времени"), () => _settings.StudyFrom, v => _settings.StudyFrom = v),
                StudyWords(L.T("до"), 13), StudyTimeBox(L.T("До какого времени"), () => _settings.StudyTo, v => _settings.StudyTo = v),
            }) { if (part is TextBlock t) t.Margin = new Thickness(hours.Children.Count > 0 ? 10 : 0, 0, 10, 0); hours.Children.Add(part); }
            body.Children.Add(hours);
            body.Children.Add(SettingsSwitch(L.T("Раз в день напоминать, если есть что повторить (19:00)"), () => _settings.StudyRemind, v => _settings.StudyRemind = v));
            if (!AppPackage.IsPackaged) body.Children.Add(SettingsSwitch(L.T("Запускать вместе с Windows"), () => StartsWithWindows(), v => { try { Autostart.Set(v); } catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { Log.Write("autostart: " + ex.Message); } }));
            body.Children.Add(CardText(L.T("Всё это меняется в любой момент: «Учёба» и шестерёнка справа."), muted: true));
            buttons.Children.Add(CardButton(L.T("Назад"), "GhostPill", () => { step = 0; Render(); }));
            buttons.Children.Add(CardButton(L.T("Начать"), "AccentPill", () => { win.Close(); OpenStudyTab(); }));
        }
        Render();
        win.Show();
    }
}
