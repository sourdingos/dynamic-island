#if DEBUG   // a look at reminders counted from the computer's start: not in the release build
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; start": a reminder "in 15 minutes after switching on": chosen, typed in words, on a note, changed, begun and rung.</summary>
public partial class MainWindow
{
    private async Task OwnStartAsync(string folder, Action<string, bool> check)
    {
        void Click(string name, DependencyObject within) => Within(within).OfType<Button>().First(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Push(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        bool Lit(string name, DependencyObject within) => Within(within).OfType<Button>().First(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == name).Tag is true;
        var waits = _settings.StartReminders;
        waits.Clear(); _settings.Reminders.Clear();
        _startsTold = true;
        TabCalendar.IsChecked = true;
        _pinnedOpen = true;
        Expand();
        RenderCalendar();
        await Task.Delay(1200);

        // ---- chosen with the mouse
        _remindTitle.Text = "Проверить почту";
        Click(L.T("После включения или сна"), ReminderHost);
        await Task.Delay(500);
        Snap(folder, "start-form");
        check($"asked for: after what, in how many minutes, how often; «{_remindWhen!.Says.Text}»", !_remindWhen.Pick.IsVisible && _remindStart!.View.IsVisible && _remindWhen.Says.Text == "Каждый раз через 10 мин после включения и после сна, начиная со следующего раза"
            && StartReminders.Ready.All(n => Within(_remindStart.View).OfType<Button>().Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == n.ToString())));
        Click(L.T("выхода из сна"), ReminderHost);
        Click("15", ReminderHost);
        check($"«{_remindWhen.Says.Text}»", _remindWhen.Says.Text.StartsWith("Каждый раз через 15 мин после включения,") && Lit("15", ReminderHost) && !Lit("10", ReminderHost));
        Click(L.T("включения компьютера"), ReminderHost);
        check("one of the two is always meant: the other goes on by itself", !_remindStart!.On && _remindStart.Wake);
        Click(L.T("включения компьютера"), ReminderHost); Click(L.T("выхода из сна"), ReminderHost);
        var own = Within(_remindStart.View).OfType<TextBox>().First();
        own.Text = "45";
        check($"a number of one's own: «{_remindWhen.Says.Text}»", _remindWhen.Says.Text.StartsWith("Каждый раз через 45 мин после включения,") && !Lit("15", ReminderHost));
        _startsTold = false; _remindStart.Show();
        await Task.Delay(300);
        Snap(folder, "start-no-autostart");
        check("said that the island isn't started with Windows", Within(_remindStart.View).OfType<Button>().Any(b => b.IsVisible && b.Content as string == L.T("Запускать")));
        _startsTold = true; _remindStart.Show();
        Push(_remindSave!);
        await Task.Delay(300);
        check($"kept: «{_remindWhen.Says.Text}»", waits is [{ Title: "Проверить почту", On: true, Wake: false, Minutes: 45, Each: true }] && _settings.Reminders.Count == 0 && !_remindAtStart);

        // ---- typed in words
        _remindTitle.Text = "выпить воды через 5 минут после сна";
        check($"the words choose it by themselves: «{_remindWhen.Says.Text}»", _remindAtStart && _remindWhen.Says.Text == "Один раз, через 5 мин после сна");
        _remindTitle.Text = "выпить воды";
        check("and take it back", !_remindAtStart);
        _remindTitle.Text = "выпить воды через 5 минут после сна";
        Push(_remindSave!);
        await Task.Delay(400);
        Snap(folder, "start-list");
        check("kept without the words about when", waits.Count == 2 && waits[1] is { Title: "выпить воды", Wake: true, On: false, Minutes: 5, Each: false });
        EditStartReminder(waits[0]);
        await Task.Delay(300);
        check("opened for changes", _remindTitle.Text == "Проверить почту" && _remindStart.Minutes == 45 && _remindDelete!.IsVisible && own.Text == "45");
        Click("20", ReminderHost);
        Push(_remindSave!);
        check("changed, not added", waits.Count == 2 && waits[0] is { Minutes: 20, Title: "Проверить почту" });

        // ---- on a note
        TabNotes.IsChecked = true;
        await Task.Delay(500);
        var note = NotesStore.Notes[1];
        _noteAsking = note; RenderNotes();
        await Task.Delay(300);
        Click(L.T("После включения или сна"), NotesList);
        await Task.Delay(500);
        Click("30", NotesList);
        Snap(folder, "start-note");
        Push(Within(NotesList).OfType<Button>().Last(b => b.IsVisible && b.Content as string == L.T("Напомнить")));
        await Task.Delay(300);
        check("on a note too", waits.Count == 3 && waits[2] is { Minutes: 30, On: true, Wake: true } && waits[2].Note == note.Id && waits[2].Title == NoteTitle(note.Text) && StartReminderOf(note) == waits[2]);
        DeleteNote(note);
        check("it goes with the note", waits.Count == 2);
        NoteBack();
        check("and comes back with it", waits.Count == 3 && StartReminderOf(note) != null);
        ForgetNoteReminder(note);
        check("or alone", waits.Count == 2 && StartReminderOf(note) == null);

        // ---- the computer is switched on
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(500);
        StartedOrWoke(woke: false, DateTime.Now.AddMinutes(-20).AddSeconds(1));
        check($"switched on: the first has its time, the other goes on waiting", _settings.Reminders is [{ Title: "Проверить почту", Since: "on+20" }] && waits.Count == 2);
        await Task.Delay(1500);
        CheckReminders(DateTime.Now);
        await Task.Delay(900);
        Desk(folder, "start-rings");
        check("it rings, and says why", _settings.Reminders[0].Notified && _ringCard != null && FindAll<TextBlock>((DependencyObject)_ringCard.Content).Any(t => t.Text.Contains("через 20 мин после включения")));
        _ringCard?.TestPress(0);
        // woken: said by Windows in two ways, and seen by the clock
        _settings.Reminders.Clear();
        _displayOff = true;
        OnPowerBroadcast(18);
        WatchSleep();
        check("it wakes for itself at night, the screen off: nobody is there yet", _settings.Reminders.Count == 0 && _slept);
        _displayOff = false;
        WatchSleep();
        check("the screen is on: now it counts", _settings.Reminders is [{ Title: "выпить воды", Since: "wake+5" }] && waits.Count == 1);
        OnPowerBroadcast(7);
        await Task.Delay(200);
        check("told once more: once is enough", _settings.Reminders.Count == 1);
        _startsTold = null;
        waits.Clear(); _settings.Reminders.Clear();
        RemindersChanged();
    }
}
#endif
