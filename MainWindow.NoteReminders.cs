using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// A reminder on a note: the bell beside it, a few ready times or one written in words. It is an ordinary reminder
/// (the calendar tab lists it, a missed one rings late) that knows its note, so a click on the notice opens the note.
/// </summary>
public partial class MainWindow
{
    /// <summary>The note whose "when?" row is open.</summary>
    private Note? _noteAsking;
    /// <summary>A new note with a time in its text ("позвонить завтра в 9"): the reminder it offers.</summary>
    private (Note Note, DateTime When)? _noteOffer;

    private Reminder? ReminderOf(Note n) => _settings.Reminders.FirstOrDefault(r => r.Note == n.Id && !r.Notified);

    /// <summary>The first line of a note, short enough for a notice.</summary>
    internal static string NoteTitle(string text)
    {
        var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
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

    private void RemindOfNote(Note n, DateTime when)
    {
        _settings.Reminders.RemoveAll(r => r.Note == n.Id);
        // the time is in the notice anyway: "позвонить маме завтра в 9" rings as "позвонить маме"
        var words = _noteOffer?.Note == n ? CalendarService.WithoutWhen(NoteTitle(n.Text)) : "";
        _settings.Reminders.Add(new Reminder { Title = words.Length > 0 ? words : NoteTitle(n.Text), When = when, Note = n.Id });
        _settings.Save();
        NotesStore.Save();   // a note from before reminders gets its number written down
        _noteAsking = null;
        _noteOffer = null;
        Keyboard.ClearFocus();
        RenderNotes();
    }

    private void ForgetNoteReminder(Note n)
    {
        if (_noteAsking == n) _noteAsking = null;
        if (_noteOffer?.Note == n) _noteOffer = null;
        if (_settings.Reminders.RemoveAll(r => r.Note == n.Id) > 0) _settings.Save();
    }

    /// <summary>A click on the notice of a reminder: its note, opened in full, or the calendar.</summary>
    private void OpenReminder(Reminder r)
    {
        if (r.Note.Length > 0 && NotesStore.Notes.FirstOrDefault(n => n.Id == r.Note) is { } note)
        {
            _openNotes.Add(note);
            OpenTab(TabNotes);
            RenderNotes();
        }
        else OpenTab(TabCalendar);
    }

    private Button NoteBell(Note n)
    {
        bool set = ReminderOf(n) != null;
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
            : ReminderOf(n) is { } r ? NoteReminderChip(n, r)
            : _noteOffer is { } offer && offer.Note == n ? NoteOfferRow(offer.When, n)
            : null;
        return under == null ? row : new StackPanel { Children = { row, under } };
    }

    private WrapPanel NoteReminderChip(Note n, Reminder r)
    {
        var bell = new TextBlock { Text = "\uEA8F", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        bell.SetResourceReference(TextBlock.ForegroundProperty, "Warm");
        var text = new TextBlock { Text = WhenWords(r.When), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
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

    /// <summary>Times ready to click, and a box for any other.</summary>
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

        var said = new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap, Text = L.T("Своё время: 18:30, завтра 9:00, через 20 мин, 15.11 14:00") };
        var box = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 28, MaxLength = 60 };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var when = CalendarService.ParseWhen(box.Text);
            if (when is { } at && at > DateTime.Now) { RemindOfNote(n, at); return; }
            said.Text = when is { } gone ? L.F("Это время уже прошло: {0}", WhenWords(gone)) : L.T("Не понял время. Примеры: 18:30, завтра 9:00, через 20 мин, 15.11 14:00");
            said.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        };
        box.Loaded += (_, _) => box.Focus();
        return new StackPanel { Margin = new Thickness(0, 8, 6, 2), Children = { chips, box, said } };
    }
}
