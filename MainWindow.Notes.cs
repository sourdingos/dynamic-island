using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// The Notes tab. Own: at the top the new note, with all its tools from the start (boxes, lists, a heading, looks, a link, a day, a colour,
/// a pin, a reminder). Below, each note is read with its boxes, lists, days and links (<see cref="NoteLines"/>), a box is ticked right
/// there; pressed in its text, it is written in on the spot, with the same tools. Pinned ones stand first, a deleted one can be had back
/// for a few seconds, and there is a search once there are more than a few. The first dozen is made, the rest as it is scrolled to, and a
/// card stays as it is till something on it changes: a page with hundreds of notes opens like one with ten.
/// </summary>
public partial class MainWindow
{
    private const int NoteLinesFolded = 7, NotesToSearch = 6, NotesAtOnce = 12;
    private static readonly string[] NoteColors = ["#FFD60A", "#FF9F0A", "#FF5C8A", "#BF5AF2", "#64D2FF", "#30D158"];

    /// <summary>A note being written: the new one at the top of the page, or one of the list.</summary>
    private sealed class NoteWriting(Note note, bool fresh)
    {
        public Note Note { get; set; } = note;
        /// <summary>It is none yet: it becomes one as it is saved.</summary>
        public bool New { get; } = fresh;
        public required FormatBox Box { get; init; }
        /// <summary>The text, and under it what is opened for it (an address, a day): put into another card, it stays as it is.</summary>
        public StackPanel Body { get; } = new();
        public StackPanel Under { get; } = new();
        /// <summary>As it was kept last, and as it was opened.</summary>
        public RichText Kept = RichText.Empty, Before = RichText.Empty;
        /// <summary>The reminder chosen for a new one: made as it is saved.</summary>
        public Reminder? Remind;
        public StartReminder? RemindStart;
        public Action ShowTools = () => { };
    }

    private NoteWriting? _noteNew, _noteOpen;
    private DispatcherTimer? _noteSave;

    /// <summary>The long ones shown in full.</summary>
    private readonly HashSet<Note> _openNotes = [];
    private string _noteSearch = "";

    /// <summary>What a card was made of: the same once more, and the card is left as it is.</summary>
    private sealed record NoteLook(string Text, string Format, string Color, bool Pinned, bool Full, bool Unfolded, DateTime? Changed, string Reminds);
    /// <summary>The cards on the page, what they were made of, and till when they are right ("сегодня" is over at midnight).</summary>
    private readonly Dictionary<Note, (NoteLook Look, DateTime Till, Border Card)> _noteCards = [];
    /// <summary>So many of the notes have a card, of so many there are to show.</summary>
    private int _notesMade = NotesAtOnce, _notesFound;

    private Button NoteTool(string glyph, string tip, Action click, double size = 28)
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), Content = glyph, Width = size, Height = size, FontSize = 13, ToolTip = tip, Focusable = false };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    // ---------------------------------------------------------------- the new one

    /// <summary>What the field at the top shows was made for (the same: it is left alone).</summary>
    private string _noteNewShown = "-";

    private void ShowNewNote()
    {
        if (_noteNew == null)
        {
            _noteNew = Writing(NotesStore.Draft(), fresh: true);
            NoteNewHost.SizeChanged += (_, _) => { if (NotesPage.IsVisible) { FitNotes(); Remeasure(); } };
            _noteNew.Box.Entered = SaveNewNote;
            var search = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, MaxLength = 60 };
            search.TextChanged += (_, _) => { _noteSearch = search.Text.Trim(); RenderNotes(); };
            search.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && search.Text.Length > 0) { e.Handled = true; search.Clear(); } };
            NoteSearchHost.Children.Add(AtelierPlaceholder(search, L.T("Поиск по заметкам")));
            NotesScroll.ScrollChanged += (_, e) =>
            {
                if (_notesMade >= _notesFound || e.VerticalOffset + e.ViewportHeight < e.ExtentHeight - 300) return;
                _notesMade += NotesAtOnce;
                RenderNotes();
            };
        }
        var w = _noteNew;
        var shown = $"{w.Note.Pinned}|{w.Note.Color}|{_noteAsking == w.Note}|{w.Remind?.When.Ticks}|{w.Remind?.Repeat}|{w.RemindStart?.Id}";
        if (shown == _noteNewShown) return;
        _noteNewShown = shown;
        bool typing = w.Box.IsKeyboardFocusWithin;
        NoteNewHost.Child = WritingCard(w, NoteButtons(w.Note));
        Paint(NoteNewHost, w.Note.Color);
        if (typing) w.Box.Focus();
    }

    /// <summary>Enter, or the button: what is written becomes a note.</summary>
    private void SaveNewNote()
    {
        if (_noteNew is not { } w || w.Box.Empty) return;
        EndNoteEdit();
        var n = new Note { Rich = NoteText.Trimmed(w.Box.Value), Pinned = w.Note.Pinned, Color = w.Note.Color };
        NotesStore.Notes.Insert(0, n);
        if (w.Remind is { } r)
        {
            (r.Note, r.Title) = (n.Id, NoteTitle(n.Text));
            _settings.Reminders.Add(r);
            _settings.Save();
        }
        else if (w.RemindStart is { } s)
        {
            (s.Note, s.Title) = (n.Id, NoteTitle(n.Text));
            _settings.StartReminders.Add(s);
            _settings.Save();
        }
        else OfferReminder(n);
        NotesStore.Save();
        (w.Note, w.Remind, w.RemindStart, w.Kept) = (new Note(), null, null, RichText.Empty);
        w.Under.Children.Clear();
        w.Box.Value = RichText.Empty;
        w.ShowTools();
        NotesStore.KeepDraft(null);
        RenderNotes();
        NotesScroll.ScrollToTop();
    }

    // ---------------------------------------------------------------- the list

    /// <param name="sought">this one is to be seen</param>
    private void RenderNotes(Note? sought = null)
    {
        ShowNewNote();
        NoteSearchHost.Visibility = _noteSearch.Length > 0 || NotesStore.Notes.Count >= NotesToSearch ? Visibility.Visible : Visibility.Collapsed;
        bool typing = _noteOpen is { Box.IsKeyboardFocusWithin: true };
        var words = _noteSearch.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = NotesStore.Notes.Where(n => n == _noteOpen?.Note || n == sought || words.All(w => n.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))).OrderByDescending(n => n.Pinned).ToList();
        _notesFound = shown.Count;
        _notesMade = Math.Max(_notesMade, 1 + Math.Max(shown.IndexOf(_noteOpen?.Note!), shown.IndexOf(sought!)));
        var cards = shown.Take(_notesMade).Select(n => (FrameworkElement)NoteCard(n)).ToList();
        if (_noteGone is { } gone) cards.Insert(Math.Clamp(gone.Row, 0, cards.Count), NoteGoneRow());
        if (cards.Count == 0)
            cards.Add(new TextBlock { Text = words.Length > 0 ? L.T("Ничего не найдено") : L.T("Пока пусто — напишите мысль выше"), Style = (Style)FindResource("Muted"), Margin = new Thickness(4, 4, 0, 4) });
        Lay(NotesList, cards);
        foreach (var (n, made) in _noteCards.ToList()) if (made.Card.Parent == null) _noteCards.Remove(n);
        if (typing) _noteOpen!.Box.Focus();
        FitNotes();
        Remeasure();
        if (sought != null && _noteCards.TryGetValue(sought, out var found)) Dispatcher.BeginInvoke(() => found.Card.BringIntoView(), DispatcherPriority.Loaded);
    }

    /// <summary>The panel gets these, in this order; what is there already isn't touched.</summary>
    private static void Lay(Panel into, IReadOnlyList<FrameworkElement> wanted)
    {
        var keep = wanted.ToHashSet();
        for (int i = into.Children.Count - 1; i >= 0; i--) if (into.Children[i] is not FrameworkElement e || !keep.Contains(e)) into.Children.RemoveAt(i);
        for (int i = 0; i < wanted.Count; i++)
        {
            if (i < into.Children.Count && into.Children[i] == wanted[i]) continue;
            into.Children.Remove(wanted[i]);
            into.Children.Insert(i, wanted[i]);
        }
    }

    /// <summary>The list has the room the new note leaves it on this screen.</summary>
    private void FitNotes() => NotesScroll.MaxHeight = Math.Clamp(PageRoom() - NoteNewHost.ActualHeight - (NoteSearchHost.Visibility == Visibility.Visible ? 50 : 12), 170, 380);

    private Border NoteCard(Note note)
    {
        bool busy = _noteOpen?.Note == note || _noteAsking == note, open = _openNotes.Contains(note), full = open || _noteSearch.Length > 0;
        var look = new NoteLook(note.Text, note.Format, note.Color, note.Pinned, full, open, note.Changed, ReminderWords(note) ?? (_noteOffer is { } offer && offer.Note == note ? "?" + offer.When.Ticks : ""));
        if (!busy && _noteCards.TryGetValue(note, out var had) && had.Look == look && DateTime.Now < had.Till) return had.Card;
        var till = DateTime.MaxValue;
        FrameworkElement inside;
        if (_noteOpen is { } w && w.Note == note) inside = WritingCard(w, NoteButtons(note));
        else
        {
            var lines = new NoteLines { Background = Brushes.Transparent, Cursor = Cursors.IBeam };
            lines.Show(note.Rich, full ? 0 : NoteLinesFolded);
            till = lines.Till;
            lines.Ticked += i => { note.Text = NoteText.Tick(note.Text, i); NoteChanged(note); RenderNotes(); };
            lines.DayPicked += when => { if (when > DateTime.Now) RemindOfNote(note, when); };
            // from the very press on: words can be chosen in the same move
            lines.MouseLeftButtonDown += (_, e) => { e.Handled = true; EditNote(note, e.GetPosition(lines)); };
            lines.MouseRightButtonDown += (_, e) => e.Handled = true;
            lines.MouseRightButtonUp += (_, e) => { e.Handled = true; EditNote(note, e.GetPosition(lines), menu: true); };
            var body = new StackPanel { Children = { lines } };
            if (lines.Hidden > 0 || open)
                body.Children.Add(NoteLink(open ? L.T("Свернуть") : L.F("Ещё строк: {0}", lines.Hidden), () => { if (!_openNotes.Remove(note)) _openNotes.Add(note); RenderNotes(); }));
            var (done, all) = NoteText.Progress(note.Text);
            var foot = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foot.Children.Add(new TextBlock { Text = NoteDates(note) + (all > 0 ? " · " + L.F("{0} из {1}", done, all) : ""), Style = (Style)FindResource("Muted"), FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center });
            if (done > 0) foot.Children.Add(NoteLink(L.T("Убрать отмеченные"), () => { note.Rich = NoteText.WithoutDone(note.Rich); NoteChanged(note); RenderNotes(); }, new Thickness(10, 0, 0, 0)));
            body.Children.Add(foot);
            inside = WithReminder(BesideButtons(body, NoteButtons(note)), note);
        }
        var tile = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(12, 9, 6, 9), Margin = new Thickness(0, 0, 0, 6), Child = inside };
        Paint(tile, note.Color);
        if (busy) _noteCards.Remove(note); else _noteCards[note] = (look, till, tile);
        return tile;
    }

    private static void Paint(Border tile, string color)
    {
        if (Theme.Parse(color) is not { } c) { tile.ClearValue(Border.BackgroundProperty); tile.ClearValue(Border.BorderBrushProperty); return; }
        tile.Background = new LinearGradientBrush(Color.FromArgb(0x3C, c.R, c.G, c.B), Color.FromArgb(0x24, c.R, c.G, c.B), 90);
        tile.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, c.R, c.G, c.B));
    }

    private static Grid BesideButtons(FrameworkElement body, FrameworkElement buttons)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } }, Children = { body, buttons } };
        Grid.SetColumn(buttons, 1);
        return row;
    }

    /// <summary>A pin and a bell; for one that is a note already, a copy of it and its end.</summary>
    private StackPanel NoteButtons(Note note)
    {
        bool fresh = note == _noteNew?.Note;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var pin = NoteTool(note.Pinned ? "\uE77A" : "\uE718", note.Pinned ? L.T("Открепить") : L.T("Закрепить сверху"), () => { note.Pinned = !note.Pinned; KeepNoteLook(note); });
        if (note.Pinned) pin.SetResourceReference(ForegroundProperty, "Accent");
        pin.FontSize = 12;
        buttons.Children.Add(pin);
        buttons.Children.Add(NoteBell(note));
        if (fresh) return buttons;
        buttons.Children.Add(new CopyButton(null) { Style = (Style)FindResource("IconButton"), Width = 28, Height = 28, FontSize = 12, ToolTip = L.T("Скопировать"), Rich = () => note.Rich });
        var del = NoteTool("\uE74D", L.T("Удалить"), () => DeleteNote(note));
        del.FontSize = 12;
        buttons.Children.Add(del);
        return buttons;
    }

    /// <summary>A pin or a colour was changed.</summary>
    private void KeepNoteLook(Note n)
    {
        if (n == _noteNew?.Note) { KeepNote(_noteNew, even: true); ShowNewNote(); return; }
        NotesStore.Save();
        RenderNotes();
    }

    private Button NoteLink(string text, Action click, Thickness margin = default)
    {
        var words = new TextBlock { Text = text, FontSize = 11 };
        words.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var b = new Button { Style = (Style)FindResource("GhostPill"), Content = words, Padding = new Thickness(6, 1, 6, 2), Margin = margin, HorizontalAlignment = HorizontalAlignment.Left, Focusable = false };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>"24 декабря, 18:30", and when it was changed, if not just as it was written.</summary>
    private static string NoteDates(Note n)
    {
        static string At(DateTime d, bool day) => d.ToString(day ? "d MMMM, HH:mm" : "HH:mm", Loc.Culture);
        var made = At(n.Created, true);
        return n.Changed is { } c && c - n.Created > TimeSpan.FromMinutes(2) ? made + " · " + L.F("изменена {0}", At(c, c.Date != n.Created.Date)) : made;
    }

    private void NoteChanged(Note n)
    {
        n.Changed = DateTime.Now;
        NotesStore.Save();
    }

    // ---------------------------------------------------------------- deleted, and back

    private (Note Note, int At, int Row, List<Reminder> Reminders, List<StartReminder> Starts)? _noteGone;
    private DispatcherTimer? _noteGoneTimer;

    private void DeleteNote(Note n)
    {
        if (n == _noteOpen?.Note) EndNoteEdit(keep: true);
        int at = NotesStore.Notes.IndexOf(n);
        if (at < 0) return;
        int row = NotesList.Children.OfType<Border>().ToList().FindIndex(b => b.IsMouseOver);
        var reminders = _settings.Reminders.Where(r => r.Note == n.Id).ToList();
        var starts = _settings.StartReminders.Where(s => s.Note == n.Id).ToList();
        NotesStore.Notes.RemoveAt(at);
        _openNotes.Remove(n);
        ForgetNoteReminder(n);
        NotesStore.Save();
        _noteGone = (n, at, Math.Max(0, row), reminders, starts);
        _noteGoneTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(8), DispatcherPriority.Background, (_, _) => { _noteGoneTimer!.Stop(); if (_noteGone == null) return; _noteGone = null; if (NotesPage.IsVisible) RenderNotes(); }, Dispatcher);
        _noteGoneTimer.Stop();
        _noteGoneTimer.Start();
        RenderNotes();
    }

    private void NoteBack()
    {
        if (_noteGone is not { } gone) return;
        _noteGone = null;
        NotesStore.Notes.Insert(Math.Min(gone.At, NotesStore.Notes.Count), gone.Note);
        NotesStore.Save();
        if (gone.Reminders.Count + gone.Starts.Count > 0) { _settings.Reminders.AddRange(gone.Reminders); _settings.StartReminders.AddRange(gone.Starts); _settings.Save(); }
        RenderNotes();
    }

    private FrameworkElement NoteGoneRow()
    {
        var back = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Вернуть"), Focusable = false };
        back.Click += (_, _) => NoteBack();
        DockPanel.SetDock(back, Dock.Right);
        return new DockPanel { Margin = new Thickness(12, 2, 6, 8), Children = { back, new TextBlock { Text = L.T("Заметка удалена"), Style = (Style)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center } } };
    }

    // ---------------------------------------------------------------- written in

    private NoteWriting Writing(Note n, bool fresh)
    {
        var box = new FormatBox { Margin = new Thickness(-FormatBox.Edge, 0, 6, 0), FontSize = 13, MaxHeight = fresh ? 200 : 280, MinHeight = fresh ? 38 : 0, Uid = "note-box" };
        box.SetResourceReference(ForegroundProperty, "Fg");
        box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Fg");
        System.Windows.Automation.AutomationProperties.SetName(box, fresh ? L.T("Новая заметка") : L.T("Текст заметки"));
        var w = new NoteWriting(n, fresh) { Box = box };
        box.Value = n.Rich;
        w.Kept = w.Before = box.Value;
        var page = new Grid { Children = { box } };
        TextBlock? hint = null;
        if (fresh)
        {
            hint = new TextBlock { Text = L.T("Новая заметка — Enter сохранит, Shift+Enter начнёт строку"), Style = (Style)FindResource("Muted"), FontSize = 12.5, IsHitTestVisible = false, Margin = new Thickness(1, 0, 0, 0) };
            page.Children.Insert(0, hint);
        }
        void Hint() { if (hint != null) hint.Visibility = box.Blank ? Visibility.Visible : Visibility.Collapsed; }
        box.TextChanged += (_, _) => Hint();
        w.Body.Children.Add(page);
        w.Body.Children.Add(w.Under);
        GiveFormatMenu(box, w.Under);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { e.Handled = true; if (fresh) SaveNewNote(); else { EndNoteEdit(); RenderNotes(); } }
            else if (e.Key == Key.Escape && !fresh) { e.Handled = true; EndNoteEdit(); RenderNotes(); }
        };
        _noteSave ??= new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => KeepNotes(), Dispatcher);
        _noteSave.Stop();
        box.Edited += () => { _noteSave.Stop(); _noteSave.Start(); Remeasure(); };
        // the signs light up for what the caret is in: after a burst of keys, once
        bool due = false;
        box.SelectionChanged += (_, _) =>
        {
            if (due) return;
            due = true;
            Dispatcher.BeginInvoke(() => { due = false; w.ShowTools(); }, DispatcherPriority.Background);
        };
        Hint();
        return w;
    }

    /// <summary>The text with its buttons, under it the tools, and what belongs to its reminder.</summary>
    private FrameworkElement WritingCard(NoteWriting w, FrameworkElement buttons)
    {
        if (w.Body.Parent is Panel was) was.Children.Remove(w.Body);   // it goes into its new card as it is, with what is typed in it
        return WithReminder(new StackPanel { Children = { BesideButtons(w.Body, buttons), NoteTools(w) } }, w.Note);
    }

    /// <param name="at">where in its text it was pressed: the caret goes there (null: to the end)</param>
    /// <param name="menu">with the right button: the word there is chosen, and its menu opened</param>
    private void EditNote(Note n, Point? at = null, bool menu = false)
    {
        if (_noteOpen?.Note == n) return;
        EndNoteEdit();
        var w = _noteOpen = Writing(n, fresh: false);
        RenderNotes();
        if (!IsActive) Activate();
        Dispatcher.BeginInvoke(() =>
        {
            if (_noteOpen != w) return;
            var box = w.Box;
            box.Focus();
            Keyboard.Focus(box);
            if (at is not { } p) { box.ToEnd(); return; }
            box.UpdateLayout();
            if (menu) { box.ChooseAt(p); OpenFormatMenu(box); return; }
            box.CaretTo(p);
            // the button is still down: the field has it from here, words are chosen in the same move
            if (Mouse.LeftButton == MouseButtonState.Pressed && box.IsMouseOver) box.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = MouseDownEvent, Source = box });
        }, DispatcherPriority.Input);
    }

    private void KeepNotes()
    {
        _noteSave?.Stop();
        if (_noteNew != null) KeepNote(_noteNew);
        if (_noteOpen != null) KeepNote(_noteOpen);
    }

    /// <summary>What is typed goes into the note, half a second after the last key and as the note is left; the new one into a file of its own.</summary>
    /// <param name="even">even if its text is as it was</param>
    private void KeepNote(NoteWriting w, bool even = false)
    {
        var now = w.Box.Value;
        if (now.Same(w.Kept) && !even) return;
        w.Note.Rich = w.Kept = now;
        if (w.New) NotesStore.KeepDraft(w.Box.Empty && !w.Note.Pinned && w.Note.Color.Length == 0 ? null : w.Note); else NoteChanged(w.Note);
    }

    /// <summary>The note is written: kept, or gone if nothing is left in it. (The page is drawn again by whoever asked.)</summary>
    private void EndNoteEdit(bool keep = false)
    {
        if (_noteOpen is not { } w) return;
        KeepNotes();
        _noteOpen = null;
        var n = w.Note;
        if (w.Box.Empty && !keep) { ForgetNoteReminder(n); NotesStore.Notes.Remove(n); NotesStore.Save(); return; }
        if (w.Kept.Same(w.Before)) return;
        n.Rich = NoteText.Trimmed(w.Kept);
        NotesStore.Save();
        if (ReminderOf(n) == null && StartReminderOf(n) == null) OfferReminder(n);
    }

    /// <summary>Under the text: what its lines are, how its letters look, a link, a day, a colour; at the right the button that ends it.</summary>
    private FrameworkElement NoteTools(NoteWriting w)
    {
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-7, 0, 0, 0) };
        var show = new List<Action>();
        foreach (var t in FormatLines.Concat(FormatLooks))
        {
            var b = NoteTool("", t.Name, () => { t.Do(w.Box); w.Box.Focus(); w.ShowTools(); }, 27);
            b.Content = FormatSign(t);
            if (t == FormatLooks[0]) b.Margin = new Thickness(5, 0, 0, 0);
            show.Add(() => { if (t.Has(w.Box)) b.SetResourceReference(ForegroundProperty, "Accent"); else b.ClearValue(ForegroundProperty); });
            tools.Children.Add(b);
        }
        w.ShowTools = () => { foreach (var s in show) s(); };
        w.ShowTools();
        var link = NoteTool("\uE71B", L.T("Ссылка (Ctrl+K)"), () => AskLink(w.Box, w.Under), 27);
        link.Margin = new Thickness(5, 0, 0, 0);
        tools.Children.Add(link);
        tools.Children.Add(NoteTool("\uE787", L.T("Дата и время"), () => ToggleNoteDay(w), 27));
        tools.Children.Add(NoteColorKey(w.Note));

        var end = new Button
        {
            Style = (Style)FindResource(w.New ? "AccentPill" : "GhostPill"), Content = w.New ? L.T("Сохранить") : L.T("Готово"), FontSize = 11.5, Padding = new Thickness(12, 5, 12, 6), Focusable = false,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
        };
        end.Click += (_, _) => { if (w.New) { SaveNewNote(); w.Box.Focus(); } else { EndNoteEdit(); RenderNotes(); } };
        DockPanel.SetDock(end, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 5, 0, 0), Children = { end, tools }, LastChildFill = false };
    }

    /// <summary>The note's colour as a dot; pressed, the others to choose from.</summary>
    private Button NoteColorKey(Note n)
    {
        System.Windows.Shapes.Ellipse Dot(string hex, double size)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = size, Height = size, StrokeThickness = 1.3, Fill = hex.Length == 0 ? Brushes.Transparent : TintText(hex) };
            if (hex.Length == 0) dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Fg2");
            return dot;
        }
        var key = NoteTool("", L.T("Цвет заметки"), () => { }, 27);
        key.Content = Dot(n.Color, 13);
        key.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = key, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var hex in NoteColors.Prepend(""))
            {
                var dot = Dot(hex, 16);
                if (hex.Length == 0) dot.Stroke = Brushes.White;
                Brush back = string.Equals(n.Color, hex, StringComparison.OrdinalIgnoreCase) ? new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent;
                var one = new Border { Width = 30, Height = 28, CornerRadius = new CornerRadius(8), Child = dot, Cursor = Cursors.Hand, ToolTip = hex.Length == 0 ? L.T("Без цвета") : null, Background = back, Uid = "color:" + hex };
                one.MouseEnter += (_, _) => one.Background = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF));
                one.MouseLeave += (_, _) => one.Background = back;
                one.MouseLeftButtonUp += (_, e) => { e.Handled = true; menu.IsOpen = false; n.Color = hex; KeepNoteLook(n); };
                row.Children.Add(one);
            }
            menu.Items.Add(new MenuItem { Style = (Style)FindResource("MenuTools"), Header = row });
            menu.IsOpen = true;
        };
        return key;
    }

    /// <summary>Under the text: a month and a clock, to write a day in where the caret is.</summary>
    private void ToggleNoteDay(NoteWriting w) => OpenUnder(w.Under, "day", () =>
    {
        void Write(DateTime when, bool timed, bool remind = false)
        {
            w.Under.Children.Clear();
            w.Box.Insert(NoteText.DayText(when, timed));
            w.Box.Focus();
            Remeasure();
            if (!remind) return;
            KeepNote(w);
            RemindOfNote(w.Note, when);
        }
        Button Do(string style, string text, Action click)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = text, Margin = new Thickness(0, 0, 6, 6), Focusable = false };
            if (style != "ToolChip") b.Padding = new Thickness(13, 6, 13, 6);
            b.Click += (_, _) => click();
            return b;
        }
        var pick = new WhenPicker { When = WhenPicker.NextHour(DateTime.Now), Margin = new Thickness(0, 6, 0, 0) };
        return new StackPanel
        {
            Margin = new Thickness(0, 6, 6, 0),
            Children =
            {
                new WrapPanel { Children = { Do("ToolChip", L.T("Сейчас"), () => Write(DateTime.Now, true)), Do("ToolChip", L.T("Сегодня"), () => Write(DateTime.Today, false)), Do("ToolChip", L.T("Завтра"), () => Write(DateTime.Today.AddDays(1), false)) } },
                pick,
                new WrapPanel
                {
                    Margin = new Thickness(0, 8, 0, 0),
                    Children =
                    {
                        Do("AccentPill", L.T("Вставить дату и время"), () => Write(pick.When, true)), Do("GhostPill", L.T("Только дату"), () => Write(pick.When, false)),
                        Do("GhostPill", L.T("Вставить и напомнить"), () => Write(pick.When, true, remind: pick.When > DateTime.Now)),
                    },
                },
            },
        };
    });
}
