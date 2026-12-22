#if DEBUG
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; time": reminders picked with the mouse, the timer to the second, what sounds and how it is answered.</summary>
public partial class MainWindow
{
    private static void Push(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private async Task OwnTimeAsync(string folder, Action<string, bool> check)
    {
        Signals.TestLog = [];
        var heard = Signals.TestLog;
        _settings.Sounds = true;
        _settings.SoundOf.Clear(); _settings.SoundSeconds.Clear();
        _settings.Reminders.Clear();
        _settings.RemindersRingOnce = true;
        var now = DateTime.Now;

        // ---- a reminder, with the mouse alone
        TabCalendar.IsChecked = true;
        Expand();
        await Task.Delay(1200);
        Snap(folder, "reminder-empty");
        check("the picker starts from the next hour", _remindWhen!.Pick.When == WhenPicker.NextHour(now) && _remindSave!.Content as string == L.T("Напомнить"));
        _remindTitle.Text = "Забрать заказ";
        check("words without a time leave it where it is", _remindWhen.Pick.When == WhenPicker.NextHour(now));
        var day = now.Date.AddDays(9);
        if (day.Month != now.Month) _remindWhen.Pick.When = day; else _remindWhen.Pick.TestPick(day);
        FindAll<Button>(_remindWhen.Pick).First(b => b.Content as string == "18:00").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        check($"a day and a ready time clicked: {_remindWhen.Pick.When}", _remindWhen.Pick.When == day.AddHours(18));
        _remindWhen.Repeat = "week"; _remindWhen.Show();
        await Task.Delay(700);
        Snap(folder, "reminder-picked");
        Push(_remindSave!);
        check("it is kept, with its repeat", _settings.Reminders is [{ Title: "Забрать заказ", Repeat: "week" } r0] && r0.When == day.AddHours(18));
        _remindTitle.Text = "Позвонить в сервис завтра в 9:30";
        check($"a time in the words moves the picker: {_remindWhen.Pick.When}", _remindWhen.Pick.When == now.Date.AddDays(1).AddHours(9.5));
        Push(_remindSave!);
        check("and leaves the words", _settings.Reminders[^1].Title == "Позвонить в сервис" && _settings.Reminders.Count == 2);
        foreach (var (title, when) in new[] { ("Оплатить хостинг", now.Date.AddDays(2).AddHours(12)), ("День рождения Ани", now.Date.AddDays(16).AddHours(10)) })
            _settings.Reminders.Add(new Reminder { Title = title, When = when, Repeat = title.StartsWith("День") ? "year" : "" });
        RenderCalendar();
        await Task.Delay(500);
        Snap(folder, "reminder-list");
        EditReminder(_settings.Reminders[0]);
        await Task.Delay(500);
        Snap(folder, "reminder-edit");
        check("a click on one opens it for changes", _remindTitle.Text == "Забрать заказ" && _remindDelete!.IsVisible && _remindWhen.Repeat == "week");
        _remindTitle.Text = "Забрать заказ на складе";
        Push(_remindSave!);
        check("changed, not added", _settings.Reminders.Count == 4 && _settings.Reminders[0].Title == "Забрать заказ на складе");
        _remindWhen.Pick.TestPick(now.Date);
        _remindWhen.Pick.When = now.AddMinutes(-3); _remindWhen.Show();
        Push(_remindSave!);
        check("a time that has passed isn't taken: " + _remindWhen.Says.Text, _settings.Reminders.Count == 4 && _remindWhen.Says.Text.Contains(L.T("прошло")));
        EditReminder(null);

        // ---- the same on a note
        TabNotes.IsChecked = true;
        await Task.Delay(500);
        _noteAsking = NotesStore.Notes[1]; RenderNotes();
        await Task.Delay(900);
        Snap(folder, "notes-when");
        _noteAsking = null; RenderNotes();

        // ---- it rings
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(800);
        heard.Clear();
        var weekly = _settings.Reminders[0];
        var was = weekly.When = DateTime.Now.AddSeconds(-1);
        CheckReminders(DateTime.Now);
        await Task.Delay(1300);
        Desk(folder, "reminder-rings");
        check("a reminder rings, over the music: " + string.Join(", ", heard), heard is [var one] && one.StartsWith("bell") && one.EndsWith("10 over"));
        check($"a weekly one goes on to the next week: {weekly.When}", weekly.When == was.AddDays(7) && !weekly.Notified);
        check("with buttons to answer", _ringCard?.TestButtons is [var b1, var b2, var b3] && (b1, b2, b3) == (L.T("Готово"), L.T("Через 10 мин"), L.T("Через час")));
        int before = _settings.Reminders.Count;
        _ringCard!.TestPress(1);
        check("ten minutes more: a new one, the sound stops", _settings.Reminders.Count == before + 1 && Math.Abs((_settings.Reminders[^1].When - DateTime.Now).TotalMinutes - 10) < 0.2 && _ring == null);
        await Task.Delay(700);
        _settings.Reminders[^1].When = DateTime.Now.AddSeconds(-1);
        CheckReminders(DateTime.Now);
        _ringCard!.TestPress(0);
        check("done: one that doesn't repeat is over", _settings.Reminders.Count == before && _settings.Reminders.All(r => !r.Notified));
        await Task.Delay(700);

        // two of one minute and a timer: a card each, one under another, under the island also when it opens
        static Rect Pill(SideToast c) { var p = (FrameworkElement)c.Content; return new Rect(p.PointToScreen(new Point()), p.PointToScreen(new Point(p.ActualWidth, p.ActualHeight))); }
        // under the island; on a screen too small for that, at its bottom, over the island. Never one over another, never behind
        bool Apart()
        {
            var all = _cards.Select(Pill).ToList();
            var screen = SideToast.ScreenOf(AlarmCardPlace());
            bool OnTop(SideToast c) => Pill(c).Top > AlarmCardPlace().Bottom || Native.IsAbove(new System.Windows.Interop.WindowInteropHelper(c).Handle, _hwnd);
            return all.Zip(all.Skip(1)).All(p => p.Second.Top > p.First.Bottom) && all[^1].Bottom <= screen.Bottom + 1
                && (all[0].Top > AlarmCardPlace().Bottom || all[^1].Bottom > screen.Bottom - 12) && _cards.All(OnTop);
        }
        heard.Clear();
        Reminder milk = new() { Title = "Купить молоко", When = DateTime.Now.AddSeconds(-1) }, call = new() { Title = "Позвонить Ане", When = DateTime.Now.AddSeconds(-1) };
        _settings.Reminders.AddRange([milk, call]);
        CheckReminders(DateTime.Now);
        TimerRang(L.T("Таймер закончился"), "5 мин прошло");
        await Task.Delay(1200);
        Desk(folder, "cards");
        string Where() => $"island to {AlarmCardPlace().Bottom:0}; " + string.Join(", ", _cards.Select(c => $"{Pill(c).Top:0}…{Pill(c).Bottom:0}{(Native.IsAbove(new System.Windows.Interop.WindowInteropHelper(c).Handle, _hwnd) ? "" : " behind the island")}"));
        check($"three to answer, apart from each other ({Where()}); heard {string.Join(", ", heard)}", _cards.Count == 3 && Apart() && heard is [var h1, var h2] && h1.StartsWith("bell") && h2.StartsWith("chime"));
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        _settings.HomeWidgets.Clear(); _settings.HomeWidgets["reminders"] = "M"; BuildHome();
        Expand();
        await Task.Delay(1500);
        Desk(folder, "cards-open");
        check($"the island opens: they stand under it ({Where()})", _cards.Count == 3 && Apart());
        var boxes = FindAll<Border>(HomeTiles).Where(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Купить молоко").ToList();
        check("a box to tick on the widget", boxes.Count == 1);
        boxes[0].RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        await Task.Delay(300);
        Snap(folder, "reminder-ticked");
        await Task.Delay(1500);
        check($"ticked: it is over, its card has gone, the rest moved up ({_cards.Count})", !_settings.Reminders.Contains(milk) && _settings.Reminders.Contains(call) && _cards.Count == 2 && Apart() && _ring != null);
        Desk(folder, "cards-two");
        Answered(call); _ringCard!.TestPress(0);
        await Task.Delay(700);
        check("all answered: no cards, no sound", _cards.Count == 0 && _asked.Count == 0 && _ring == null);
        _settings.Reminders.Remove(call);
        // missed while the PC slept
        heard.Clear();
        _settings.Reminders.Add(new Reminder { Title = "Полить цветы", When = DateTime.Now.AddHours(-3) });
        CheckReminders(DateTime.Now);
        await Task.Delay(500);
        check($"a missed one: a card too, one sound ({_ringCard!.TestState.Title}; {string.Join(", ", heard)})", _cards.Count == 1 && _ringCard.TestState.Title == "Полить цветы" && heard is [var m1] && m1.EndsWith(" 0"));
        _ringCard.TestPress(0);
        _settings.HomeWidgets.Clear(); BuildHome();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(900);

        // ---- the timer
        _pinnedOpen = true;
        TabTimer.IsChecked = true;
        Expand();
        TimerPicked = new TimeSpan(0, 1, 30);
        await Task.Delay(1200);
        Snap(folder, "timer");
        check("the tab shows the time picked", _timerPick!.Value == TimerPicked && _timer.Display == "01:30" && TimerCustomRow.IsVisible && !TimerMoreRow.IsVisible);
        var wheels = FindAll<NumberWheel>(TimerCustomRow).ToList();
        wheels[1].Type(2); wheels[2].Type(4); wheels[2].Type(5);
        check($"typed on the drums: {_timer.Display}", TimerPicked == new TimeSpan(0, 2, 45) && _timer.Display == "02:45");
        Push(TimerStartButton);
        await Task.Delay(1500);
        Snap(folder, "timer-runs");
        check("it runs for just that, more can be added: " + _timer.Display, _timer.Running && _timer.Duration == new TimeSpan(0, 2, 45) && TimerMoreRow.IsVisible && !TimerCustomRow.IsVisible);
        MoreTime(5);
        check("five minutes more: " + _timer.Display, _timer.Remaining > TimeSpan.FromMinutes(7.5) && _timer.Duration == new TimeSpan(0, 7, 45));
        ClearTimer();
        await Task.Delay(300);
        check("cleared: the time picked is offered again", !_timer.Active && _timer.Display == "02:45" && TimerCustomRow.IsVisible);

        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(700);
        heard.Clear();
        _timer.SetKind(TimerKind.Timer); _timer.SetDuration(TimeSpan.FromSeconds(1)); _timer.Start();
        await Task.Delay(2600);
        Desk(folder, "timer-rings");
        check("its end is heard: " + string.Join(", ", heard), heard is [var t1] && t1.StartsWith("chime") && t1.EndsWith("30 over"));
        check("and answered", _ringCard?.TestButtons is [var c1, var c2, _] && (c1, c2) == (L.T("Стоп"), L.T("+1 мин")));
        _ringCard!.TestPress(1);
        await Task.Delay(400);
        check("a minute more runs", _timer.Running && _timer.Duration == TimeSpan.FromMinutes(1) && _ring == null);
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        Expand();
        _settings.HomeWidgets.Clear();
        _settings.HomeWidgets["timer"] = "S"; _settings.HomeWidgets["todo"] = "M"; BuildHome();
        await Task.Delay(1200);
        Snap(folder, "timer-home-runs");
        _settings.HomeWidgets["timer"] = "M"; BuildHome();
        PauseOrGoOn();
        await Task.Delay(900);
        Snap(folder, "timer-home-paused");
        check("paused from the widget", _timer.Active && !_timer.Running);
        ClearTimer();
        _settings.HomeWidgets.Clear(); BuildHome();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(700);

        // ---- each sound by itself
        heard.Clear();
        _settings.SoundOf["timer"] = "";
        Ring("timer"); Chime("message"); Chime("done");
        check("off for the timer and for messages, on for downloads: " + string.Join(", ", heard), heard is [var only] && only.StartsWith("drop"));
        StopRing();
        _settings.SoundOf.Remove("timer");
        _pinnedOpen = true;
        TabSettings.IsChecked = true;
        Expand();
        ShowSettingsPageOf(SignalsHost);
        await Task.Delay(700);
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + SignalsHost.TranslatePoint(new Point(), SettingsScroll).Y + 150);
        await Task.Delay(700);
        Snap(folder, "settings-sounds");
        Signals.TestLog = null;
    }

    /// <summary>"--run own &lt;folder&gt; keys": Tab turns the pages, a key makes it see-through and back.</summary>
    private async Task OwnKeysAsync(string folder, Action<string, bool> check)
    {
        string On() => PageTabs.FirstOrDefault(t => t.IsChecked == true)?.Name ?? "none";
        bool Tab(ModifierKeys _ = ModifierKeys.None)
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this)!, 0, Key.Tab) { RoutedEvent = PreviewKeyDownEvent };
            (Keyboard.FocusedElement as UIElement ?? this).RaiseEvent(e);
            return e.Handled;
        }
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        Expand();
        Activate();
        await Task.Delay(1000);
        Keyboard.ClearFocus();
        var names = PageTabs.Select(t => t.Name).ToArray();
        var seen = new List<string> { On() };
        foreach (var _ in names) { Tab(); seen.Add(On()); await Task.Delay(60); }
        check("Tab goes through all the pages and round: " + string.Join(" ", seen), seen.Take(names.Length).SequenceEqual(names) && seen[^1] == names[0]);
        TurnPage(-1);
        check("back from the first is the last: " + On(), On() == names[^1]);
        TabSettings.IsChecked = true;
        TurnPage(1);
        check("from the settings: Home", On() == "TabHome");

        TabCalendar.IsChecked = true;
        await Task.Delay(600);
        _remindTitle.Focus();
        check("the field has the keyboard", _remindTitle.IsKeyboardFocused);
        Tab();
        var first = Keyboard.FocusedElement;
        Tab();
        var second = Keyboard.FocusedElement;
        Tab();
        check($"in a form Tab goes from field to field: {first?.GetType().Name}, {second?.GetType().Name}, back", first is NumberWheel && second is NumberWheel && first != second && _remindTitle.IsKeyboardFocused && On() == "TabCalendar");
        _settings.TabTurns = false;
        Keyboard.ClearFocus();
        Tab();
        check("switched off: it turns nothing", On() == "TabCalendar");
        _settings.TabTurns = true;

        // another program has the keyboard: Tab is asked of Windows only while the cursor is on the open island
        var fake = _fakeCursor;
        _fakeCursor = null;
        Island.IsHitTestVisible = true;
        var other = new Window { Width = 300, Height = 120, Left = 40, Top = 500, WindowStartupLocation = WindowStartupLocation.Manual, Title = "other" };
        other.Show(); other.Activate();
        await Task.Delay(700);
        var on = Island.PointToScreen(new Point(Island.ActualWidth / 2, Island.ActualHeight - 30));
        Native.SetCursorPos((int)on.X, (int)on.Y);
        await Task.Delay(400);
        check($"held while the cursor is on it (active {IsActive})", _tabHeld && !IsActive);
        TabCalendar.IsChecked = true;
        await Task.Delay(700);
        on = Island.PointToScreen(new Point(Island.ActualWidth / 2, Island.ActualHeight - 30));
        Native.SetCursorPos((int)on.X, (int)on.Y);
        await Task.Delay(300);
        _pinnedOpen = false;
        TurnPage(1); TurnPage(1); TurnPage(1); TurnPage(1); TurnPage(1);   // to a page that ends above the cursor
        await Task.Delay(1500);
        check($"a smaller page under a still cursor: it stays open, Tab still held ({On()}, on it {CursorOnIsland()})", _mode == Mode.Expanded && _tabHeld);
        Native.SetCursorPos(60, 900);
        await Task.Delay(1200);
        check($"moved away: it folds, Tab goes back to the others ({_mode})", _mode == Mode.Compact && !_tabHeld);
        other.Close();
        _fakeCursor = fake;
        Island.IsHitTestVisible = false;
        SetMode(Mode.Compact);
        await Task.Delay(700);

        // the see-through key
        _settings.Ghost = false; _settings.GhostHotkey = "";
        PickKey(GhostKey, "Ctrl+Alt+O");
        check("the opening key is refused: " + GhostKey.Trouble, _settings.GhostHotkey == "" && GhostKey.Trouble != null);
        PickKey(GhostKey, "F10");
        check("another one is taken", _settings.GhostHotkey == "F10" && GhostKey.Trouble == null);
        PickKey(OpenKey, "F10");
        check("and it can't open the island as well: " + OpenKey.Trouble, _settings.OpenHotkey == "Ctrl+Alt+O");
        Native.PostMessage(_hwnd, Native.WM_HOTKEY, (IntPtr)9, IntPtr.Zero);
        await Task.Delay(900);
        check("pressed: see-through, and it says so: " + ToastTitle.Text, _settings.Ghost && _mode == Mode.Toast && ToastTitle.Text == L.T("Остров прозрачный"));
        Snap(folder, "ghost-on");
        Native.PostMessage(_hwnd, Native.WM_HOTKEY, (IntPtr)9, IntPtr.Zero);
        await Task.Delay(900);
        check("again: as usual: " + ToastTitle.Text, !_settings.Ghost && ToastTitle.Text == L.T("Остров обычный"));
        Snap(folder, "ghost-off");
        _pinnedOpen = true;
        TabSettings.IsChecked = true;
        Expand();
        ShowSettingsPageOf(OpeningHost);
        await Task.Delay(1200);
        Snap(folder, "opening-keys");
        ToggleGhost();
        await Task.Delay(300);
        check("the choice on the page follows the key", GhostHost.IsVisible && FindAll<RadioButton>(OpeningHost).First(c => (string)c.Tag == "through").IsChecked == true);
        ToggleGhost();
        ShowSettingsPageOf(OpenHotkeyHost);
        await Task.Delay(700);
        Snap(folder, "actions-keys");
        PickKey(GhostKey, "");
    }

    /// <summary>"--run own &lt;folder&gt; todo": dates by themselves, what is done goes into the history.</summary>
    private async Task OwnTodoAsync(string folder, Action<string, bool> check)
    {
        TodoStore.FilePath = System.IO.Path.Combine(folder, "todo-history-demo.json");
        try { System.IO.File.Delete(TodoStore.FilePath); } catch (System.IO.IOException) { }
        TodoStore.Forget();
        var now = DateTime.Now;
        var list = _settings.WidgetTodos;
        list.Clear();
        AddTodo("Полить цветы"); AddTodo("Записаться к врачу"); AddTodo("Купить подарок Ане"); AddTodo("  Отправить отчёт ");
        check("dated by themselves, trimmed", list.Count == 4 && list.All(t => t.Created is { } c && (DateTime.Now - c).TotalSeconds < 5) && list[0].Text == "Отправить отчёт");
        list[1].Created = now.AddDays(-1); list[2].Created = now.AddDays(-3);
        TodoStore.Tick(list[2], true, now);
        check("ticked: in the history at once, still on the list", TodoStore.History is [{ Text: "Записаться к врачу" }] && list.Count == 4 && list[2].DoneAt != null);
        foreach (var (text, back) in new[] { ("Забрать посылку", 1), ("Оплатить интернет", 1), ("Продлить домен likevps.net", 1), ("Поменять резину", 4), ("Заказать билеты", 4), ("Сделать резервную копию", 9) })
            TodoStore.History.Add(new DoneTodo { Text = text, Created = now.AddDays(-back - 2), Done = now.Date.AddDays(-back).AddHours(11 + text.Length % 7) });

        TabHome.IsChecked = true;
        _settings.HomeWidgets.Clear();
        _settings.HomeWidgets["todo"] = "M"; _settings.HomeWidgets["timer"] = "S"; _settings.HomeWidgets["reminders"] = "M";
        BuildHome();
        _pinnedOpen = true;
        Expand();
        await Task.Delay(1200);
        Snap(folder, "todo-home");
        OpenHomeWidget("todo");
        await Task.Delay(700);
        Snap(folder, "todo-open");
        var chip = Within(HomeBig).OfType<TextBlock>().First(t => t.Text == L.T("История"));
        ((UIElement)VisualTreeHelper.GetParent(chip)).RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        await Task.Delay(600);
        Snap(folder, "todo-history");
        check("the history by days", Within(HomeBig).OfType<TextBlock>().Any(t => t.Text == L.T("Вчера")) && Within(HomeBig).OfType<TextBlock>().Any(t => t.Text == "Продлить домен likevps.net"));
        TodoStore.Return(TodoStore.History[1], list); TodosChanged();
        check("brought back from it", list.Count == 5 && list[0] is { Text: "Забрать посылку", Done: false } && TodoStore.History.All(h => h.Text != "Забрать посылку"));
        CloseHomeWidget();
        _todoDay = default;
        list[3].DoneAt = now.AddDays(-1);
        if (TodoStore.Tidy(list, now)) TodosChanged();
        check("a new day: what was done has left the list, not the history", list.Count == 4 && list.All(t => !t.Done) && TodoStore.History.Any(h => h.Text == "Записаться к врачу"));
        _settings.HomeWidgets.Clear(); BuildHome();
    }

    /// <summary>A picture of the whole screen as it stands (the cards are windows of their own).</summary>
    private static void Desk(string folder, string name)
    {
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var bmp = new System.Drawing.Bitmap(s.Width, s.Height);
        using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(0, 0, 0, 0, bmp.Size);
        bmp.Save(System.IO.Path.Combine(folder, name + ".png"));
    }
}
#endif
