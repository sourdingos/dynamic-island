using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// The Notes tab. Own: a note is read with its boxes, lists, days and links (<see cref="NoteLines"/>), a box is ticked right
/// there; a click opens it to be written in, with a row of tools over it. Pinned ones stand first, each can have a colour, a
/// deleted one can be had back for a few seconds, and there is a search once there are more than a few.
/// </summary>
public partial class MainWindow
{
    private const int NoteLinesFolded = 7, NotesToSearch = 6;
    private static readonly string[] NoteColors = ["#FFD60A", "#FF9F0A", "#FF5C8A", "#BF5AF2", "#64D2FF", "#30D158"];

    /// <summary>The long ones shown in full.</summary>
    private readonly HashSet<Note> _openNotes = [];
    private string _noteSearch = "";

    /// <summary>Enter saves the note, Shift+Enter starts a new line (pasted text keeps all its lines).</summary>
    private void NewNoteBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.Handled) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;   // the box adds the line break itself
        var text = NewNoteBox.Text.Trim();
        e.Handled = true;
        if (text.Length == 0) return;
        EndNoteEdit();
        NotesStore.Notes.Insert(0, new Note { Text = text });
        OfferReminder(NotesStore.Notes[0]);
        NotesStore.Save();
        NewNoteBox.Clear();
        RenderNotes();
    }

    private void NewNoteBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        NewNoteHint.Visibility = NewNoteBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_mode == Mode.Expanded && TabNotes.IsChecked == true) Remeasure();   // the box grows: so does the island
    }

    /// <summary>Beside the new note's field: a list to tick off, a note with a day. And the search.</summary>
    private void BuildNotesHead()
    {
        if (NewNoteTools.Children.Count > 0) return;
        NoteTyping.Attach(NewNoteBox, enter: false);
        NewNoteTools.Children.Add(NoteTool("\uE9D5", L.T("Новый список с галочками"), () => WriteNewNote(NoteText.Open + " ")));
        NewNoteTools.Children.Add(NoteTool("\uE787", L.T("Новая заметка с датой и временем"), () => WriteNewNote(NoteText.DayText(DateTime.Now, timed: true) + " ")));
        var search = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, MaxLength = 60 };
        search.TextChanged += (_, _) => { _noteSearch = search.Text.Trim(); RenderNotes(); };
        search.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && search.Text.Length > 0) { e.Handled = true; search.Clear(); } };
        NoteSearchHost.Children.Add(AtelierPlaceholder(search, L.T("Поиск по заметкам")));
    }

    private Button NoteTool(string glyph, string tip, Action click, double size = 28)
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), Content = glyph, Width = size, Height = size, FontSize = 13, ToolTip = tip, Focusable = false };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    // ---------------------------------------------------------------- the list

    private void RenderNotes()
    {
        BuildNotesHead();
        NoteSearchHost.Visibility = _noteSearch.Length > 0 || NotesStore.Notes.Count >= NotesToSearch ? Visibility.Visible : Visibility.Collapsed;
        bool typing = _noteBox is { IsKeyboardFocusWithin: true };
        if (_noteEditor?.Parent is Panel was) was.Children.Remove(_noteEditor);   // it goes into its new card as it is, with what is typed in it
        NotesList.Children.Clear();
        var words = _noteSearch.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = NotesStore.Notes.Where(n => n == _noteEditing || words.All(w => n.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))).OrderByDescending(n => n.Pinned).ToList();
        foreach (var n in shown) NotesList.Children.Add(NoteCard(n));
        if (_noteGone is { } gone) NotesList.Children.Insert(Math.Clamp(gone.Row, 0, NotesList.Children.Count), NoteGoneRow());
        if (shown.Count == 0 && _noteGone == null)
            NotesList.Children.Add(new TextBlock { Text = words.Length > 0 ? L.T("Ничего не найдено") : L.T("Пока пусто — напишите мысль выше"), Style = (Style)FindResource("Muted"), Margin = new Thickness(4, 4, 0, 4) });
        if (typing) _noteBox!.Focus();
        Remeasure();
    }

    private Border NoteCard(Note note)
    {
        bool editing = note == _noteEditing;
        var body = new StackPanel();
        if (editing) body.Children.Add(_noteEditor!);
        else
        {
            var lines = new NoteLines { Background = Brushes.Transparent, Cursor = Cursors.IBeam };
            lines.Show(note.Text, _openNotes.Contains(note) || _noteSearch.Length > 0 ? 0 : NoteLinesFolded);
            lines.Ticked += i => { note.Text = NoteText.Tick(note.Text, i); NoteChanged(note); RenderNotes(); };
            lines.DayPicked += when => { if (when > DateTime.Now) RemindOfNote(note, when); };
            lines.MouseLeftButtonUp += (_, _) => EditNote(note);
            body.Children.Add(lines);
            bool open = _openNotes.Contains(note);
            if (lines.Hidden > 0 || open)
            {
                var more = NoteLink(open ? L.T("Свернуть") : L.F("Ещё строк: {0}", lines.Hidden), () => { if (!_openNotes.Remove(note)) _openNotes.Add(note); RenderNotes(); });
                body.Children.Add(more);
            }
            var (done, all) = NoteText.Progress(note.Text);
            var foot = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foot.Children.Add(new TextBlock { Text = NoteDates(note) + (all > 0 ? " · " + L.F("{0} из {1}", done, all) : ""), Style = (Style)FindResource("Muted"), FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center });
            if (done > 0) foot.Children.Add(NoteLink(L.T("Убрать отмеченные"), () => { note.Text = NoteText.WithoutDone(note.Text); NoteChanged(note); RenderNotes(); }, new Thickness(10, 0, 0, 0)));
            body.Children.Add(foot);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        var pin = NoteTool(note.Pinned ? "\uE77A" : "\uE718", note.Pinned ? L.T("Открепить") : L.T("Закрепить сверху"), () => { note.Pinned = !note.Pinned; NotesStore.Save(); RenderNotes(); });
        if (note.Pinned) pin.SetResourceReference(ForegroundProperty, "Accent");
        pin.FontSize = 12;
        buttons.Children.Add(pin);
        buttons.Children.Add(NoteBell(note));
        buttons.Children.Add(new CopyButton(null) { Style = (Style)FindResource("IconButton"), Width = 28, Height = 28, FontSize = 12, ToolTip = L.T("Скопировать"), Text = () => note.Text });
        var del = NoteTool("\uE74D", L.T("Удалить"), () => DeleteNote(note));
        del.FontSize = 12;
        buttons.Children.Add(del);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // written in, the text takes the whole width, the buttons go over it
        if (editing) { row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(body, 1); Grid.SetColumnSpan(body, 2); row.Children.Add(NoteTools(note)); }
        row.Children.Add(body);
        Grid.SetColumn(buttons, 1);
        row.Children.Add(buttons);

        var tile = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(12, 9, 6, 9), Margin = new Thickness(0, 0, 0, 6), Child = WithReminder(row, note) };
        if (Theme.Parse(note.Color) is { } c)
        {
            tile.Background = new LinearGradientBrush(Color.FromArgb(0x3C, c.R, c.G, c.B), Color.FromArgb(0x24, c.R, c.G, c.B), 90);
            tile.BorderBrush = new SolidColorBrush(Color.FromArgb(0x70, c.R, c.G, c.B));
        }
        return tile;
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

    private (Note Note, int At, int Row, List<Reminder> Reminders)? _noteGone;
    private DispatcherTimer? _noteGoneTimer;

    private void DeleteNote(Note n)
    {
        if (n == _noteEditing) EndNoteEdit(keep: true);
        int at = NotesStore.Notes.IndexOf(n);
        if (at < 0) return;
        int row = NotesList.Children.OfType<Border>().ToList().FindIndex(b => b.IsMouseOver);
        var reminders = _settings.Reminders.Where(r => r.Note == n.Id).ToList();
        NotesStore.Notes.RemoveAt(at);
        _openNotes.Remove(n);
        ForgetNoteReminder(n);
        NotesStore.Save();
        _noteGone = (n, at, Math.Max(0, row), reminders);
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
        if (gone.Reminders.Count > 0) { _settings.Reminders.AddRange(gone.Reminders); _settings.Save(); }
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

    private Note? _noteEditing;
    private StackPanel? _noteEditor;    // its text, and what is opened under it
    private TextBox? _noteBox;
    private DispatcherTimer? _noteSave;
    private string _noteBefore = "";

    private void WriteNewNote(string start)
    {
        EndNoteEdit();
        var n = new Note { Text = start };
        NotesStore.Notes.Insert(0, n);
        EditNote(n);
        NotesScroll.ScrollToTop();
    }

    private void EditNote(Note n)
    {
        if (_noteEditing == n) return;
        EndNoteEdit();
        _noteEditing = n;
        _noteBefore = n.Text;
        var box = _noteBox = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = default, Padding = default, Margin = new Thickness(-2, 2, 6, 2), FontSize = 13, TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true, MaxLength = 100000, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Text = n.Text, Uid = "note-box",
        };
        box.SetResourceReference(ForegroundProperty, "Fg");
        box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Fg");
        System.Windows.Automation.AutomationProperties.SetName(box, L.T("Текст заметки"));
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { e.Handled = true; EndNoteEdit(); RenderNotes(); return; }
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            if (e.Key == Key.B) { e.Handled = true; WrapNote("**"); }
            else if (e.Key == Key.I) { e.Handled = true; WrapNote("*"); }
        };
        NoteTyping.Attach(box);
        _noteSave ??= new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => KeepNote(), Dispatcher);
        _noteSave.Stop();
        box.TextChanged += (_, _) => { _noteSave.Stop(); _noteSave.Start(); Remeasure(); };
        _noteEditor = new StackPanel { Children = { box } };
        RenderNotes();
        if (!IsActive) Activate();
        Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); box.CaretIndex = box.Text.Length; }, DispatcherPriority.Input);
    }

    /// <summary>What is typed goes into the note, half a second after the last key and as the note is left.</summary>
    private void KeepNote()
    {
        _noteSave?.Stop();
        if (_noteEditing is not { } n || _noteBox is not { } box || box.Text == n.Text) return;
        n.Text = box.Text;
        NoteChanged(n);
    }

    /// <summary>The note is written: kept, or gone if nothing is left in it. (The page is drawn again by whoever asked.)</summary>
    private void EndNoteEdit(bool keep = false)
    {
        if (_noteEditing is not { } n) return;
        KeepNote();
        _noteEditing = null;
        _noteEditor = null;
        _noteBox = null;
        bool empty = NoteText.Lines(n.Text).All(l => NoteText.Read(l).Text.Trim().Length == 0);
        if (empty && !keep) { ForgetNoteReminder(n); NotesStore.Notes.Remove(n); NotesStore.Save(); return; }
        var trimmed = n.Text.TrimEnd();
        if (trimmed != n.Text) { n.Text = trimmed; NotesStore.Save(); }
        if (n.Text != _noteBefore && ReminderOf(n) == null) OfferReminder(n);
    }

    private void WrapNote(string mark)
    {
        if (_noteBox is not { } box) return;
        var (text, start, length) = NoteText.Wrap(box.Text, box.SelectionStart, box.SelectionLength, mark);
        PutNote(text, start, length);
    }

    private void MarkNote(NoteText.Kind kind)
    {
        if (_noteBox is not { } box) return;
        var (text, start, length) = NoteText.Mark(box.Text, box.SelectionStart, box.SelectionLength, kind);
        PutNote(text, start, length);
    }

    private void PutNote(string text, int start, int length = 0)
    {
        if (_noteBox is not { } box) return;
        NoteTyping.Replace(box, text);
        box.Focus();
        box.Select(Math.Clamp(start, 0, box.Text.Length), Math.Clamp(length, 0, box.Text.Length - Math.Clamp(start, 0, box.Text.Length)));
    }

    /// <summary>Over the note being written: boxes, lists, a heading, bold and struck, a day, a colour.</summary>
    private FrameworkElement NoteTools(Note n)
    {
        var tools = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-6, -2, 0, 4) };
        Button Letter(string s, string tip, Action click, Action<TextBlock> look)
        {
            var t = new TextBlock { Text = s, FontSize = 14 };
            look(t);
            var b = NoteTool("", tip, click);
            b.Content = t;
            b.FontFamily = FontFamily;
            return b;
        }
        tools.Children.Add(NoteTool("\uE9D5", L.T("Галочки"), () => MarkNote(NoteText.Kind.Todo)));
        tools.Children.Add(NoteTool("\uE8FD", L.T("Список"), () => MarkNote(NoteText.Kind.Bullet)));
        tools.Children.Add(Letter("1.", L.T("Нумерованный список"), () => MarkNote(NoteText.Kind.Number), _ => { }));
        tools.Children.Add(Letter(L.T("Т"), L.T("Заголовок"), () => MarkNote(NoteText.Kind.Heading), t => { t.FontSize = 16; t.FontWeight = FontWeights.SemiBold; }));
        tools.Children.Add(Letter(L.T("Ж"), L.T("Жирный (Ctrl+B)"), () => WrapNote("**"), t => t.FontWeight = FontWeights.Bold));
        tools.Children.Add(Letter(L.T("К"), L.T("Курсив (Ctrl+I)"), () => WrapNote("*"), t => t.FontStyle = FontStyles.Italic));
        tools.Children.Add(Letter(L.T("З"), L.T("Зачёркнутый"), () => WrapNote("~~"), t => t.TextDecorations = TextDecorations.Strikethrough));
        tools.Children.Add(NoteTool("\uE787", L.T("Дата и время"), ToggleNoteDay));
        foreach (var hex in NoteColors.Prepend(""))
        {
            bool on = string.Equals(n.Color, hex, StringComparison.OrdinalIgnoreCase);
            var dot = new System.Windows.Shapes.Ellipse { Width = on ? 15 : 11, Height = on ? 15 : 11, StrokeThickness = 1.2, Fill = hex.Length == 0 ? Brushes.Transparent : TintText(hex) };
            dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, on || hex.Length == 0 ? "Fg2" : "TileStroke");
            var b = NoteTool("", hex.Length == 0 ? L.T("Без цвета") : L.T("Цвет заметки"), () => { n.Color = hex; NotesStore.Save(); RenderNotes(); }, 21);
            b.Content = dot;
            if (hex.Length == 0) b.Margin = new Thickness(6, 0, 0, 0);
            tools.Children.Add(b);
        }
        return tools;
    }

    /// <summary>Under the text: a month and a clock, to write a day in where the caret is.</summary>
    private void ToggleNoteDay()
    {
        if (_noteEditor is not { } editor) return;
        if (editor.Children.Count > 1) { editor.Children.RemoveAt(1); Remeasure(); return; }
        void Write(DateTime when, bool timed, bool remind = false)
        {
            if (_noteBox is not { } box || _noteEditing is not { } n) return;
            var (text, at) = NoteText.Insert(box.Text, box.CaretIndex, NoteText.DayText(when, timed));
            if (editor.Children.Count > 1) editor.Children.RemoveAt(1);
            PutNote(text, at);
            Remeasure();
            if (!remind) return;
            KeepNote();
            RemindOfNote(n, when);
        }
        Button Do(string style, string text, Action click)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = text, Margin = new Thickness(0, 0, 6, 6), Focusable = false };
            if (style != "ToolChip") b.Padding = new Thickness(13, 6, 13, 6);
            b.Click += (_, _) => click();
            return b;
        }
        var pick = new WhenPicker { When = WhenPicker.NextHour(DateTime.Now), Margin = new Thickness(0, 6, 0, 0) };
        editor.Children.Add(new StackPanel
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
        });
        Remeasure();
        Dispatcher.BeginInvoke(() => (editor.Children.Count > 1 ? (FrameworkElement)editor.Children[1] : editor).BringIntoView(), DispatcherPriority.Background);
    }
}
