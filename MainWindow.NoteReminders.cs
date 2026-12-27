using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// A reminder on a note: the bell beside it, a few ready times or any other picked in a month and on a clock. It is an
/// ordinary reminder (the calendar tab lists it, a missed one rings late) that knows its note, so a click on the notice
/// opens the note.
/// </summary>
public partial class MainWindow
{
    /// <summary>The note whose "when?" row is open.</summary>
    private Note? _noteAsking;
    /// <summary>A new note with a time in its text ("позвонить завтра в 9"): the reminder it offers.</summary>
    private (Note Note, DateTime When)? _noteOffer;

    private Reminder? ReminderOf(Note n) => n == _noteNew?.Note ? _noteNew.Remind : _settings.Reminders.FirstOrDefault(r => r.Note == n.Id && !r.Notified);
    private StartReminder? StartReminderOf(Note n) => n == _noteNew?.Note ? _noteNew.RemindStart : _settings.StartReminders.FirstOrDefault(s => s.Note == n.Id);

    /// <summary>The first line of a note, short enough for a notice.</summary>
    internal static string NoteTitle(string text)
    {
        var line = NoteText.Lines(text).Select(NoteText.Plain).FirstOrDefault(l => l.Length > 0) ?? "";
        return line.Length <= 80 ? line : line[..79].TrimEnd() + "…";
    }

    /// <summary>"сегодня, 18:30", "завтра, 09:00", "чт, 24 дек., 09:00".</summary>
    private static string WhenWords(DateTime when) =>
        when.Date == DateTime.Today ? L.F("сегодня, {0:HH:mm}", when)
        : when.Date == DateTime.Today.AddDays(1) ? L.F("завтра, {0:HH:mm}", when)
        : when.ToString(when.Year == DateTime.Today.Year ? "ddd, d MMM, HH:mm" : "d MMM yyyy, HH:mm", Loc.Culture);

    private void OfferReminder(Note n)
    {
        _noteOffer = n.Text.Length <= 300 && CalendarService.ParseWhen(n.Text) is { } when && when > DateTime.Now.AddMinutes(1) ? (n, when) : null;
    }

    private void RemindOfNote(Note n, DateTime when, string repeat = "")
    {
        if (_noteNew is { } fresh && n == fresh.Note)
        {
            // not a note yet: the reminder is made as it is saved
            (fresh.Remind, fresh.RemindStart) = (new Reminder { When = when, Repeat = repeat }, null);
            _noteAsking = null;
            ShowNewNote();
            Remeasure();
            fresh.Box.Focus();
            return;
        }
        DropReminders(n);
        // the time is in the notice anyway: "позвонить маме завтра в 9" rings as "позвонить маме"
        var words = _noteOffer?.Note == n ? CalendarService.WithoutWhen(NoteTitle(n.Text)) : "";
        _settings.Reminders.Add(new Reminder { Title = words.Length > 0 ? words : NoteTitle(n.Text), When = when, Note = n.Id, Repeat = repeat });
        _settings.Save();
        NotesStore.Save();   // a note from before reminders gets its number written down
        _noteAsking = null;
        _noteOffer = null;
        Keyboard.ClearFocus();
        RenderNotes();
    }

    /// <summary>The same, counted from the computer's start.</summary>
    private void RemindOfNoteAtStart(Note n, StartReminder s)
    {
        _noteAsking = null;
        _noteOffer = null;
        if (_noteNew is { } fresh && n == fresh.Note)
        {
            (fresh.Remind, fresh.RemindStart) = (null, s);
            ShowNewNote();
            Remeasure();
            fresh.Box.Focus();
            return;
        }
        DropReminders(n);
        (s.Title, s.Note) = (NoteTitle(n.Text), n.Id);
        _settings.StartReminders.Add(s);
        _settings.Save();
        NotesStore.Save();
        Keyboard.ClearFocus();
        RenderNotes();
    }

    /// <summary>A note has one reminder: whatever it had goes. Returns whether there was any.</summary>
    private bool DropReminders(Note n)
    {
        bool any = _settings.StartReminders.RemoveAll(s => s.Note == n.Id) > 0;
        foreach (var r in _settings.Reminders.Where(r => r.Note == n.Id).ToList()) { Answered(r); _settings.Reminders.Remove(r); any = true; }
        return any;
    }

    private void ForgetNoteReminder(Note n)
    {
        if (_noteAsking == n) _noteAsking = null;
        if (_noteOffer?.Note == n) _noteOffer = null;
        if (n == _noteNew?.Note) { (_noteNew.Remind, _noteNew.RemindStart) = (null, null); return; }
        if (DropReminders(n)) _settings.Save();
    }

    private Button NoteBell(Note n)
    {
        bool set = ReminderOf(n) != null || StartReminderOf(n) != null;
        var bell = new Button { Style = (Style)FindResource("IconButton"), Content = "\uEA8F", Width = 28, Height = 28, FontSize = 12, ToolTip = set ? L.T("Изменить напоминание") : L.T("Напомнить") };
        if (set) bell.SetResourceReference(Control.ForegroundProperty, "Warm");
        bell.Click += (_, _) =>
        {
            _noteAsking = _noteAsking == n ? null : n;
            _noteOffer = null;
            RenderNotes();
        };
        return bell;
    }

    /// <summary>The note's row with what belongs to its reminder under it: the time set, the offer, or "when?".</summary>
    private FrameworkElement WithReminder(FrameworkElement row, Note n)
    {
        FrameworkElement? under =
            _noteAsking == n ? NoteWhenRow(n)
            : ReminderWords(n) is { } set ? NoteReminderChip(n, set)
            : _noteOffer is { } offer && offer.Note == n ? NoteOfferRow(offer.When, n)
            : null;
        return under == null ? row : new StackPanel { Children = { row, under } };
    }

    /// <summary>When it is reminded of; null: it isn't.</summary>
    private string? ReminderWords(Note n) => StartReminderOf(n) is { } s ? StartReminders.Words(s)
        : ReminderOf(n) is { } r ? WhenWords(r.When) + (r.Repeat.Length > 0 ? " · " + Repeats.Name(r.Repeat).ToLower(Loc.Culture) : "") : null;

    private WrapPanel NoteReminderChip(Note n, string words)
    {
        var bell = new TextBlock { Text = "\uEA8F", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        bell.SetResourceReference(TextBlock.ForegroundProperty, "Warm");
        var text = new TextBlock { Text = words, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Warm");
        var off = new Button { Style = (Style)FindResource("IconButton"), Content = "\uE711", Width = 22, Height = 22, FontSize = 9, Margin = new Thickness(4, 0, 0, 0), ToolTip = L.T("Убрать напоминание") };
        off.Click += (_, _) => { ForgetNoteReminder(n); RenderNotes(); };
        return new WrapPanel { Margin = new Thickness(0, 4, 0, 0), Children = { bell, text, off } };
    }

    private WrapPanel NoteOfferRow(DateTime when, Note n)
    {
        var yes = new Button { Style = (Style)FindResource("ToolChip"), Content = L.F("Напомнить: {0}", WhenWords(when)) };
        yes.Click += (_, _) => RemindOfNote(n, when);
        var no = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Не нужно"), FontSize = 11.5, Padding = new Thickness(10, 6, 10, 6) };
        no.Click += (_, _) => { _noteOffer = null; RenderNotes(); };
        return new WrapPanel { Margin = new Thickness(0, 6, 0, 2), Children = { yes, no } };
    }

    /// <summary>Times ready to click: they set it at once; and the month with the clock for any other.</summary>
    private StackPanel NoteWhenRow(Note n)
    {
        var now = DateTime.Now;
        var chips = new WrapPanel();
        void Chip(string label, DateTime when)
        {
            var b = new Button { Style = (Style)FindResource("ToolChip"), Content = label, Margin = new Thickness(0, 0, 6, 6), ToolTip = WhenWords(when) };
            b.Click += (_, _) => RemindOfNote(n, when);
            chips.Children.Add(b);
        }
        Chip(L.T("Через час"), now.AddHours(1));
        if (now.TimeOfDay < TimeSpan.FromHours(18.5)) Chip(L.T("Вечером, 19:00"), now.Date.AddHours(19));
        Chip(L.T("Завтра, 9:00"), now.Date.AddDays(1).AddHours(9));
        Chip(L.T("Через неделю"), now.Date.AddDays(7).AddHours(9));

        // counted from the computer's start: other questions in place of the month
        var waits = StartReminderOf(n);
        bool start = waits != null;
        var (after, light) = OnOffChip(L.T("После включения или сна"), () => { });
        after.Margin = new Thickness(0, 0, 6, 6);
        chips.Children.Add(after);
        var had = ReminderOf(n);
        var when = MakeWhenEditor(ready: false);
        when.Repeat = had?.Repeat ?? "";
        when.Pick.When = had?.When ?? WhenPicker.NextHour(now);
        when.Pick.Margin = new Thickness(0, 8, 0, 0);
        when.Show();
        var from = MakeStartEditor(null);
        from.View.Margin = new Thickness(0, 8, 0, 0);
        from.Set(waits);
        void Set()
        {
            if (start) RemindOfNoteAtStart(n, from.Made(""));
            else if (when.Pick.When > DateTime.Now) RemindOfNote(n, when.Pick.When, when.Repeat);
            else when.Show();
        }
        void Mode()
        {
            light(start);
            from.Says = start ? when.Says : null;
            from.View.Visibility = start ? Visibility.Visible : Visibility.Collapsed;
            when.Pick.Visibility = start ? Visibility.Collapsed : Visibility.Visible;
            if (start) from.Show(); else when.Show();
        }
        after.Click += (_, _) => { start = !start; Mode(); Remeasure(); };
        Mode();
        when.Pick.Entered += Set;
        var set = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Напомнить"), Padding = new Thickness(15, 7, 15, 7), Margin = new Thickness(10, 0, 0, 0) };
        set.Click += (_, _) => Set();
        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(set, Dock.Right);
        bottom.Children.Add(set);
        bottom.Children.Add(when.Says);
        var row = new StackPanel { Margin = new Thickness(0, 8, 6, 2), Children = { chips, when.Pick, from.View, bottom } };
        // the list of notes scrolls: all of it is brought into sight
        row.Loaded += (_, _) => row.Dispatcher.BeginInvoke(() => row.BringIntoView(), System.Windows.Threading.DispatcherPriority.Background);
        return row;
    }
}
