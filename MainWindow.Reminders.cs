using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: reminders made with the mouse: a day in the month, the time on drums, ready times, how often. A time written in the
/// words themselves ("позвонить завтра в 9") still moves the picker. The list under it holds everything ahead; a click on a
/// reminder opens it for changes. When it is time it rings with a card: done, or again in ten minutes, in an hour.
/// </summary>
public partial class MainWindow
{
    /// <summary>The picker of a reminder's time with all that belongs to it: ready times, the repeat, the line that says when.</summary>
    private sealed class WhenEditor
    {
        public required WhenPicker Pick;
        public required TextBlock Says;
        public string Repeat = "";
        /// <summary>Picked by hand: a time in the words doesn't move it any more.</summary>
        public bool ByHand;
        public Action Show = () => { };
    }

    /// <param name="ready">With ready times beside the clock (a note has them above it, and they act at once).</param>
    private WhenEditor MakeWhenEditor(bool ready = true)
    {
        var pick = new WhenPicker { Busy = d => _busyDays.Contains(d) };
        if (ready)
        {
            pick.AddReady(L.T("Через 15 минут"), () => DateTime.Now.AddMinutes(15));
            pick.AddReady(L.T("Через час"), () => DateTime.Now.AddHours(1));
            pick.AddReady(L.T("Завтра утром"), () => DateTime.Today.AddDays(1).AddHours(9));
        }
        var says = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var e = new WhenEditor { Pick = pick, Says = says };
        var repeat = new Button { Style = (Style)FindResource("ToolChip"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(11, 5, 11, 5) };
        repeat.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = repeat, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var r in Repeats.All)
            {
                var one = r;
                var item = new MenuItem { Header = new TextBlock { Text = Repeats.Name(r) }, IsCheckable = true, IsChecked = r == e.Repeat };
                item.Click += (_, _) => { e.Repeat = one; e.Show(); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        pick.More.Children.Add(repeat);
        e.Show = () =>
        {
            repeat.Content = L.F("Повтор: {0}", Repeats.Name(e.Repeat).ToLower(Loc.Culture)) + "  ▾";
            bool gone = pick.When <= DateTime.Now;
            says.Text = gone ? L.F("Это время уже прошло: {0}", WhenWords(pick.When))
                      : WhenWords(pick.When) + " · " + HowSoon(pick.When) + (e.Repeat.Length > 0 ? " · " + Repeats.Name(e.Repeat).ToLower(Loc.Culture) : "");
            says.SetResourceReference(TextBlock.ForegroundProperty, gone ? "Danger" : "Fg2");
        };
        pick.Changed += _ => { e.ByHand = true; e.Show(); };
        e.Show();
        return e;
    }

    /// <summary>"через 43 мин", "через 13 ч", "через 9 дн.".</summary>
    private static string HowSoon(DateTime when)
    {
        var t = when - DateTime.Now;
        if (t < TimeSpan.FromHours(20)) return AlarmService.Until(t);
        int days = (int)(when.Date - DateTime.Today).TotalDays;
        return days <= 1 ? L.F("через {0} ч", (int)Math.Round(t.TotalHours)) : L.F("через {0} дн.", days);
    }

    // ---------------------------------------------------------------- the calendar tab: a reminder written or changed

    private WhenEditor? _remindWhen;
    private readonly TextBox _remindTitle = new() { Height = 34, MaxLength = 200 };
    private readonly TextBlock _remindHead = new(), _remindEmpty = new() { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), FontSize = 12.5 };
    private Button? _remindSave, _remindCancel, _remindDelete;
    /// <summary>The reminder being changed; null: a new one is written.</summary>
    private Reminder? _remindEditing;
    /// <summary>Counted from the computer's start instead of at a time (MainWindow.StartReminders.cs): how, the one being changed, chosen by hand.</summary>
    private StartEditor? _remindStart;
    private StartReminder? _startEditing;
    private bool _remindAtStart, _remindModeByHand;
    private readonly List<Action> _remindModes = [];
    private readonly HashSet<DateTime> _busyDays = [];

    private void InitReminders()
    {
        _remindHead.Style = (Style)FindResource("Caption");
        _remindTitle.Style = (Style)FindResource("SoftBox");
        _remindEmpty.Text = L.T("О чём напомнить?");
        _remindEmpty.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
        _remindWhen = MakeWhenEditor();
        _remindTitle.TextChanged += (_, _) =>
        {
            _remindEmpty.Visibility = _remindTitle.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            // "проверить почту через 10 минут после включения": the other kind, as long as nothing was chosen by hand
            if (!_remindModeByHand && _remindEditing == null && _startEditing == null)
            {
                var said = StartReminders.Parse(_remindTitle.Text);
                if (said != null) { _remindStart!.Set(said); RemindMode(true); return; }
                if (_remindAtStart) RemindMode(false);
            }
            // a time in the words: the picker goes there by itself, until it is touched
            if (_remindWhen.ByHand || CalendarService.ParseWhen(_remindTitle.Text) is not { } when || when <= DateTime.Now) return;
            if (CalendarService.WithoutWhen(_remindTitle.Text) == _remindTitle.Text.Trim()) return;   // "купить 2 хлеба": a number, no time
            _remindWhen.Pick.When = when;
            _remindWhen.Show();
        };
        _remindTitle.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SaveReminder(); } };
        _remindWhen.Pick.Entered += SaveReminder;

        Button Do(string style, string text, Action click)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = text, Padding = new Thickness(15, 7, 15, 7), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Click += (_, _) => click();
            return b;
        }
        _remindSave = Do("AccentPill", L.T("Напомнить"), SaveReminder);
        _remindCancel = Do("GhostPill", L.T("Отмена"), () => EditReminder(null));
        _remindDelete = Do("DangerPill", L.T("Удалить"), () => { if (_remindEditing is { } r) DeleteReminder(r); if (_startEditing is { } s) DeleteStartReminder(s); EditReminder(null); });
        _remindStart = MakeStartEditor(null);
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (text, start) in new[] { (L.T("В выбранное время"), false), (L.T("После включения или сна"), true) })
        {
            var (chip, light) = OnOffChip(text, () => { _remindModeByHand = true; RemindMode(start); });
            _remindModes.Add(() => light(_remindAtStart == start));
            modes.Children.Add(chip);
        }
        var bottom = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var b in new[] { _remindSave, _remindDelete, _remindCancel }) { DockPanel.SetDock(b, Dock.Right); bottom.Children.Add(b); }
        bottom.Children.Add(_remindWhen.Says);
        _remindWhen.Pick.Margin = _remindStart.View.Margin = new Thickness(0, 12, 0, 0);
        ReminderHost.Children.Add(_remindHead);
        ReminderHost.Children.Add(new Grid { Margin = new Thickness(0, 9, 0, 0), Children = { _remindTitle, _remindEmpty } });
        ReminderHost.Children.Add(modes);
        ReminderHost.Children.Add(_remindWhen.Pick);
        ReminderHost.Children.Add(_remindStart.View);
        ReminderHost.Children.Add(bottom);
        IcsToggle.Click += (_, _) => { IcsRow.Visibility = IcsRow.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; Remeasure(); };
        EditReminder(null);
    }

    /// <summary>The form for this reminder, or (null) empty for a new one.</summary>
    private void EditReminder(Reminder? r)
    {
        if (_remindWhen == null) return;
        _remindEditing = r;
        _startEditing = null;
        _remindModeByHand = false;
        _remindStart!.Set(null);
        RemindMode(false);
        _remindHead.Text = r == null ? L.T("Новое напоминание") : L.T("Изменить напоминание");
        _remindWhen.ByHand = true;   // the words set below don't move it
        _remindTitle.Text = r?.Title ?? "";
        _remindWhen.Repeat = r?.Repeat ?? "";
        _remindWhen.Pick.When = r?.When ?? WhenPicker.NextHour(DateTime.Now);
        _remindWhen.ByHand = r != null;
        _remindWhen.Show();
        _remindSave!.Content = r == null ? L.T("Напомнить") : L.T("Сохранить");
        _remindCancel!.Visibility = _remindDelete!.Visibility = r == null ? Visibility.Collapsed : Visibility.Visible;
        if (r != null) { CalendarScroll.ScrollTo(0); _remindTitle.Focus(); _remindTitle.CaretIndex = _remindTitle.Text.Length; }
    }

    /// <summary>The form asks for a time, or for how long after the computer's start.</summary>
    private void RemindMode(bool start)
    {
        _remindAtStart = start;
        _remindStart!.View.Visibility = start ? Visibility.Visible : Visibility.Collapsed;
        _remindWhen!.Pick.Visibility = start ? Visibility.Collapsed : Visibility.Visible;
        _remindStart.Says = start ? _remindWhen.Says : null;
        foreach (var show in _remindModes) show();
        if (start) _remindStart.Show(); else _remindWhen.Show();
        Remeasure();
    }

    /// <summary>The form for one that waits for the computer's start.</summary>
    private void EditStartReminder(StartReminder s)
    {
        EditReminder(null);
        _startEditing = s;
        _remindModeByHand = true;
        _remindHead.Text = L.T("Изменить напоминание");
        _remindTitle.Text = s.Title;
        _remindStart!.Set(s);
        RemindMode(true);
        _remindSave!.Content = L.T("Сохранить");
        _remindCancel!.Visibility = _remindDelete!.Visibility = Visibility.Visible;
        CalendarScroll.ScrollTo(0);
        _remindTitle.Focus();
        _remindTitle.CaretIndex = _remindTitle.Text.Length;
    }

    private void SaveStartReminder()
    {
        var title = _remindTitle.Text.Trim();
        if (!_remindModeByHand && StartReminders.Parse(title) is { } said) title = said.Title;   // what was said about the time is said by the line below
        if (title.Length == 0) title = L.T("Напоминание");
        var s = _remindStart!.Made(title, _startEditing?.Note ?? "");
        if (_startEditing is { } was && _settings.StartReminders.IndexOf(was) is >= 0 and var at) { s.Id = was.Id; _settings.StartReminders[at] = s; }
        else _settings.StartReminders.Add(s);
        _settings.Save();
        Keyboard.ClearFocus();
        EditReminder(null);
        RenderCalendar();
        _remindWhen!.Says.Text = L.F("Напомню: {0}", char.ToLower(StartReminders.Words(s)[0], Loc.Culture) + StartReminders.Words(s)[1..]);
        _remindWhen.Says.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
    }

    private void SaveReminder()
    {
        if (_remindWhen == null) return;
        if (_remindAtStart) { SaveStartReminder(); return; }
        var when = _remindWhen.Pick.When;
        // the time that stood in the words is said anyway: "позвонить завтра в 9" → "позвонить"
        var title = _remindTitle.Text.Trim();
        if (!_remindWhen.ByHand && CalendarService.ParseWhen(title) is { } said && Math.Abs((said - when).TotalMinutes) < 1) title = CalendarService.WithoutWhen(title);
        if (title.Length == 0) title = L.T("Напоминание");
        if (when <= DateTime.Now) { _remindWhen.Show(); return; }   // it says that the time has passed
        if (_remindEditing is { } r && _settings.Reminders.Contains(r)) (r.Title, r.When, r.Repeat, r.First, r.Notified) = (title, when, _remindWhen.Repeat, null, false);
        else _settings.Reminders.Add(new Reminder { Title = title, When = when, Repeat = _remindWhen.Repeat });
        bool saved = _settings.Save();
        Keyboard.ClearFocus();
        EditReminder(null);
        RenderCalendar();
        // kept in memory and tried again either way; said, so nobody counts on a reminder that may not outlive a restart
        _remindWhen.Says.Text = saved ? L.F("Напомню: {0}", WhenWords(when)) : L.F("Напомню {0}, но файл настроек сейчас занят другой программой — сохраню, как только освободится", WhenWords(when));
        _remindWhen.Says.SetResourceReference(TextBlock.ForegroundProperty, saved ? "Fg" : "Danger");
    }

    private void DeleteReminder(Reminder r)
    {
        Answered(r);
        _settings.Reminders.Remove(r);
        if (_remindEditing == r) EditReminder(null);
        RemindersChanged();
    }

    /// <summary>What shows the reminders shows them as they are now.</summary>
    private void RemindersChanged()
    {
        _settings.Save();
        if (_mode == Mode.Expanded && TabCalendar.IsChecked == true) RenderCalendar();
        if (_mode == Mode.Expanded && TabNotes.IsChecked == true) RenderNotes();
        TickWidgets();
    }

    /// <summary>
    /// Ticked on a widget: done, whether it has rung or not. One that repeats goes on to its next time. The notice takes a
    /// wrong tick back.
    /// </summary>
    private void DoneReminder(Reminder r)
    {
        var (when, first, rung) = (r.When, r.First, r.Notified);
        Answered(r);
        var next = Repeats.Next(r.First ?? r.When, r.Repeat, r.When);
        if (next is { } at) { r.First ??= r.When; r.When = at; }
        else _settings.Reminders.Remove(r);
        RemindersChanged();
        ShowToast("\uE73E", r.Title, next != null ? L.F("Дальше: {0} · нажмите, чтобы вернуть", WhenWords(r.When)) : L.T("Сделано · нажмите, чтобы вернуть"), () =>
        {
            (r.When, r.First, r.Notified) = (when, first, rung);
            if (!_settings.Reminders.Contains(r)) _settings.Reminders.Add(r);
            RemindersChanged();
        }, (Brush)FindResource("AccentBlue"), ms: 4000);
    }

    /// <summary>
    /// The round box before a reminder on a widget: ticked, it is done; a click on its words opens it for changes. An event
    /// of a calendar has only a dot: it isn't ours to tick.
    /// </summary>
    private FrameworkElement ReminderDot(CalendarService.Event e, Brush accent, double size, TextBlock words)
    {
        if (e.Mine is not { } r)
            return new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = accent, Margin = new Thickness((size - 7) / 2, 0, (size - 7) / 2 + 9, 0), VerticalAlignment = VerticalAlignment.Center };
        bool done = false;
        words.Cursor = Cursors.Hand;
        words.MouseLeftButtonUp += (_, a) =>
        {
            if (_widgetsEditing || done) return;
            a.Handled = true;
            OpenTab(TabCalendar);
            EditReminder(r);
        };
        var box = TickBox(r.Title, accent, size, () => done, async () =>
        {
            if (done) return;
            done = true;
            Strike(words, true);
            await Task.Delay(600);   // the tick is seen
            if (_settings.Reminders.Contains(r)) DoneReminder(r);
        });
        box.ToolTip = L.T("Сделано");
        box.Margin = new Thickness(0, 0, 9, 0);
        return box;
    }

    /// <summary>From the widget's "+", the menu: the tab with the empty form, ready to type.</summary>
    private void NewReminder()
    {
        OpenTab(TabCalendar);
        EditReminder(null);
        CalendarScroll.ScrollTo(0, now: true);
        Dispatcher.BeginInvoke(() => { _remindTitle.Focus(); Keyboard.Focus(_remindTitle); }, DispatcherPriority.Input);
    }

    /// <summary>The "+" of the reminders' widgets.</summary>
    private Border NewReminderKey(Brush accent)
    {
        var add = WKey(Glyph("\uE710", 10, accent), null, null, NewReminder, 24, 24, 12, name: L.T("Новое напоминание"));
        add.Margin = new Thickness(8, -3, -2, 0);
        add.VerticalAlignment = VerticalAlignment.Top;
        return add;
    }

    // ---------------------------------------------------------------- what is ahead

    private void RenderCalendar()
    {
        CalendarScroll.Limit = PageRoom();
        var now = DateTime.Now;
        // an empty form offers the next hour from now, not from when the program started
        if (_remindWhen is { ByHand: false } form && _remindEditing == null && _remindTitle.Text.Length == 0 && form.Pick.When != WhenPicker.NextHour(now)) { form.Pick.When = WhenPicker.NextHour(now); form.Show(); }
        // a week of the calendar, and every reminder however far
        var events = _calendar.Upcoming(7).Where(e => !e.IsReminder).Select(e => (e.Start, e.AllDay, e.Title, e.Link, Mine: (Reminder?)null))
            .Concat(_settings.Reminders.Where(r => !r.Notified && r.When > now.AddMinutes(-1)).Select(r => (Start: r.When, AllDay: false, r.Title, Link: (string?)null, Mine: (Reminder?)r)))
            .OrderBy(e => e.Start).ToList();
        _busyDays.Clear();
        foreach (var e in _calendar.Upcoming(CalendarService.DaysAhead)) _busyDays.Add(e.Start.Date);
        foreach (var r in _settings.Reminders.Where(r => !r.Notified)) _busyDays.Add(r.When.Date);
        _remindWhen?.Pick.Render();

        EventsList.Children.Clear();
        foreach (var e in events.Take(40)) EventsList.Children.Add(EventRow(e.Start, e.AllDay, e.Title, e.Link, e.Mine));
        if (_settings.StartReminders.Count > 0)
        {
            var called = new TextBlock { Style = (Style)FindResource("Caption"), Text = L.T("После включения и сна"), Margin = new Thickness(0, events.Count > 0 ? 9 : 0, 0, 5) };
            EventsList.Children.Add(called);
            foreach (var s in _settings.StartReminders) EventsList.Children.Add(StartRow(s));
        }
        else if (events.Count == 0)
            EventsList.Children.Add(new TextBlock { Text = L.T("Пока ничего. Напишите выше, о чём напомнить, и выберите время"), Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap });
        IcsStatus.Text = _calendar.Error != null
            ? L.T("Не удалось загрузить календарь: ") + _calendar.Error
            : _settings.CalendarIcs.Length > 0 ? L.T("Календарь подключён, обновляется каждые 15 минут.")
            : L.T("Google Календарь → Настройки календаря → «Секретный адрес в формате iCal».");
        IcsToggle.Content = _settings.CalendarIcs.Length > 0 ? L.T("Календарь подключён") + "  ▾" : L.T("Подключить календарь Google, Outlook, Яндекс…") + "  ▾";
        if (_calendar.Error != null) IcsRow.Visibility = Visibility.Visible;
        Remeasure();
    }

    private Border EventRow(DateTime start, bool allDay, string title, string? link, Reminder? mine)
    {
        var day = start.Date == DateTime.Today ? L.T("Сегодня") : start.Date == DateTime.Today.AddDays(1) ? L.T("Завтра")
                : start.ToString(start.Year == DateTime.Today.Year ? "ddd, d MMM" : "d MMM yyyy", Loc.Culture);
        day = char.ToUpper(day[0], Loc.Culture) + day[1..];
        var row = new DockPanel();
        var when = new TextBlock { Text = allDay ? day : $"{day}, {start:HH:mm}", Style = (Style)FindResource("Muted"), FontSize = 12, Width = 138, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(when);
        if (mine != null)
        {
            var del = new Button { Style = (Style)FindResource("IconButton"), Content = "\uE711", Width = 26, Height = 26, FontSize = 10, ToolTip = L.T("Удалить") };
            del.Click += (_, _) => DeleteReminder(mine);
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);
        }
        var icon = new TextBlock { Text = mine == null ? "\uE787" : mine.Repeat.Length > 0 ? "\uE8EE" : "\uEA8F", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        icon.SetResourceReference(TextBlock.ForegroundProperty, mine == null ? "AccentBlue" : "Warm");
        if (mine?.Repeat.Length > 0) icon.ToolTip = Repeats.Name(mine.Repeat);
        row.Children.Add(icon);
        row.Children.Add(new TextBlock { Text = title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        var plate = new Border { CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 4, 4, 4), Margin = new Thickness(-9, 0, -4, 1), MinHeight = 34, Background = Brushes.Transparent, Child = row };
        Action? open = mine != null ? () => EditReminder(mine) : link != null ? () => SafeShell.OpenUrl(link) : null;
        if (open == null) return plate;
        plate.Cursor = Cursors.Hand;
        plate.ToolTip = mine != null ? L.T("Изменить") : L.T("Открыть звонок");
        plate.MouseEnter += (_, _) => plate.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        plate.MouseLeave += (_, _) => plate.Background = Brushes.Transparent;
        plate.MouseLeftButtonUp += (_, e) => { if (_justDragged) return; e.Handled = true; open(); };
        return plate;
    }

    // ---------------------------------------------------------------- they ring

    /// <summary>
    /// Each reminder rings once for each of its times: on time, or as "missed" when it passed while the PC slept or Atoll
    /// was closed (it used to be lost after two minutes). One that repeats goes on to its next time.
    /// </summary>
    private void CheckReminders(DateTime now)
    {
        if (!_settings.RemindersRingOnce)
        {
            // the first start of this version: those whose time has passed were rung by the one before
            foreach (var r in _settings.Reminders) if (r.When <= now) r.Notified = true;
            _settings.RemindersRingOnce = true;
            _settings.Save();
        }
        var due = _settings.Reminders.Where(r => !r.Notified && r.When <= now).OrderBy(r => r.When).ToList();
        if (due.Count == 0) return;
        var rung = due.Select(r => new Rung(r, r.Title, r.When, r.Note, r.Repeat.Length == 0, r.Since)).ToList();
        foreach (var r in due)
        {
            if (Repeats.Next(r.First ?? r.When, r.Repeat, now) is { } next) { r.First ??= r.When; r.When = next; }
            else r.Notified = true;
        }
        _settings.Save();
        if (_mode == Mode.Expanded && TabNotes.IsChecked == true) RenderNotes();   // the bell of a note that has rung goes out
        if (_mode == Mode.Expanded && TabCalendar.IsChecked == true) RenderCalendar();

        // each has a card of its own to answer, a missed one too; many at once share one. Only what is on time rings on
        bool missed = rung.All(r => r.Late(now));
        if (rung.Count > 3) AskAboutReminders(rung, now, sounds: !missed);
        else foreach (var r in rung) AskAboutReminders([r], now, sounds: !missed && r == rung[^1]);
        if (missed) Chime("reminder");
    }

    /// <summary>A reminder that has rung: what it said and when it was for (one that repeats has gone on to its next time).</summary>
    private sealed record Rung(Reminder Of, string Title, DateTime When, string Note, bool Once, string Since = "")
    {
        /// <summary>Its time passed while the PC slept or Atoll was closed.</summary>
        public bool Late(DateTime now) => now - When > TimeSpan.FromMinutes(2);
        public string Says(DateTime now) => !Late(now) ? StartReminders.Said(Since) is { Length: > 0 } since ? L.F("Напоминание · {0}", since) : L.F("Напоминание · {0:HH:mm}", When) : L.F("Пропущено · {0}", When.Date == now.Date ? When.ToString("HH:mm") : When.ToString("d MMM, HH:mm", Loc.Culture));
    }

    private void AskAboutReminders(List<Rung> rung, DateTime now, bool sounds)
    {
        var warm = (Brush)FindResource("Warm");
        // answered: one that doesn't repeat is over, it needn't stand in the widgets for another quarter of an hour
        void Over()
        {
            foreach (var r in rung) if (r.Once) _settings.Reminders.Remove(r.Of);
            RemindersChanged();
        }
        void Again(TimeSpan later)
        {
            foreach (var r in rung) _settings.Reminders.Add(new Reminder { Title = r.Title, When = DateTime.Now + later, Note = r.Note });
            Over();
            ShowToast("\uEA8F", L.F("Напомню ещё раз в {0:HH:mm}", DateTime.Now + later), string.Join(" · ", rung.Select(r => r.Title)), null, warm);
        }
        var one = rung[0];
        RingWithCard("reminder", rung.Count == 1 ? one.Of : rung, "\uEA8F", warm, rung.Count == 1 ? one.Title : L.F("Напоминаний: {0}", rung.Count),
            rung.Count == 1 ? one.Says(now) : string.Join(" · ", rung.Select(r => r.Title)),
            () => { if (rung.Count == 1) OpenReminder(one.Note); else OpenTab(TabCalendar); }, sounds,
            (L.T("Готово"), Over), (L.T("Через 10 мин"), () => Again(TimeSpan.FromMinutes(10))), (L.T("Через час"), () => Again(TimeSpan.FromHours(1))));
    }

    /// <summary>A click on the notice of a reminder: its note, opened in full, or the calendar.</summary>
    private void OpenReminder(string noteId)
    {
        if (noteId.Length > 0 && NotesStore.Notes.FirstOrDefault(n => n.Id == noteId) is { } note)
        {
            _openNotes.Add(note);
            OpenTab(TabNotes);
            RenderNotes(sought: note);
        }
        else OpenTab(TabCalendar);
    }
}
