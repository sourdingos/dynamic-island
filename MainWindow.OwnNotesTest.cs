#if DEBUG   // a look at the notes: not in the release build
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; notes": the new note with its tools, looks put on and taken off, the right button's menu, a link, a day; notes read and
/// written in; boxes, colours, pins, the search, one deleted and had back.
/// </summary>
public partial class MainWindow
{
    private static void KeyOn(UIElement on, Key k) => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on)!, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    /// <summary>Letters as Windows sends them, one after another, the space as a key of its own.</summary>
    private static async Task TypeInto(FormatBox box, string s, int pause = 8)
    {
        foreach (var c in s)
        {
            if (c == ' ')
            {
                var down = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                box.RaiseEvent(down);
                if (!down.Handled) EditingCommands_Space(box);
            }
            else box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, c.ToString())) { RoutedEvent = TextCompositionManager.PreviewTextInputEvent });
            if (c != ' ') box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, box, c.ToString())) { RoutedEvent = TextCompositionManager.TextInputEvent });
            if (pause > 0) await Task.Delay(pause);
        }
        // (the last letters are still on their way: whoever reads the text must have them all the same)
    }

    /// <summary>What Windows Presentation Foundation does for the space bar: it is no letter to it but a key.</summary>
    private static void EditingCommands_Space(FormatBox box) => box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Space) { RoutedEvent = Keyboard.KeyDownEvent });

    /// <summary>A picture of something that has a window of its own: a menu.</summary>
    private static void SnapElement(FrameworkElement e, string folder, string name)
    {
        var root = e;
        while (System.Windows.Media.VisualTreeHelper.GetParent(root) is FrameworkElement up) root = up;
        root.UpdateLayout();
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Max(1, root.ActualWidth * 2), (int)Math.Max(1, root.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        picture.Render(root);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
        using var fs = System.IO.File.Create(System.IO.Path.Combine(folder, name + ".png"));
        enc.Save(fs);
    }

    private async Task OwnNotesAsync(string folder, Action<string, bool> check)
    {
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        static void Up(UIElement e) => e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        Button ByTip(string tip, DependencyObject? within = null) => Within(within ?? NotesPage).OfType<Button>().First(b => b.IsVisible && b.ToolTip as string == tip);
        static string Said(FormatBox b) => b.Value.Text.Replace("\n", " / ") + (b.Value.Format.Length > 0 ? " [" + b.Value.Format + "]" : "");

        var today = DateTime.Today;
        var notes = NotesStore.Notes;
        _settings.Reminders.Clear();
        notes.Clear();
        notes.AddRange(
        [
            new Note { Text = "# Поездка\n☑ билеты\n☑ страховка\n☐ **паспорт** забрать до " + NoteText.DayText(today.AddDays(1).AddHours(18), true) + "\n☐ наличные\n\nОтель: https://example.com/hotel, заезд *после* 14", Created = today.AddDays(-2).AddHours(12), Color = "#64D2FF", Pinned = true },
            new Note { Text = "Купить\n☐ хлеб\n☐ молоко\n☐ кофе", Created = today.AddHours(9) },
            new Note { Text = "• одно\n• другое\n1. первый\n2. второй\n~~не нужно~~", Created = today.AddHours(8), Color = "#FF5C8A" },
            new Note { Text = string.Join("\n", Enumerable.Range(1, 14).Select(i => "Строка " + i)), Created = today.AddDays(-5) },
            new Note { Text = "Сдать отчёт " + NoteText.DayText(today.AddDays(-1), false), Created = today.AddDays(-6) },
        ]);
        TabNotes.IsChecked = true;
        Expand();
        RenderNotes();
        await Task.Delay(1500);
        Snap(folder, "notes-list");
        List<NoteLines> Cards() => Within(NotesList).OfType<NoteLines>().ToList();
        check($"{Cards().Count} notes, the pinned one first; no search for so few", Cards().Count == 5 && NoteSearchHost.Visibility != Visibility.Visible);
        check($"a long one is folded, {Cards()[3].Hidden} lines left out", Cards()[3].Hidden == 7 && Within(NotesList).OfType<TextBlock>().Any(t => t.Text == "Ещё строк: 7"));

        // ---- the new one: everything is there from the start
        var fresh = _noteNew!.Box;
        var tips = FormatLines.Concat(FormatLooks).Select(t => t.Name).Concat([L.T("Ссылка (Ctrl+K)"), L.T("Дата и время"), L.T("Цвет заметки"), L.T("Закрепить сверху"), L.T("Напомнить")]).ToList();
        check("letters on their way can be written at once", FormatBox.WritesLate);
        check($"the new note has all {tips.Count} tools before a letter is typed", tips.All(t => Within(NoteNewHost).OfType<Button>().Any(b => b.IsVisible && b.ToolTip as string == t)));
        fresh.Focus();
        await TypeInto(fresh, "Планы на неделю");
        check("typed: " + Said(fresh), fresh.Value.Text == "Планы на неделю");
        Click(ByTip("Заголовок", NoteNewHost));
        KeyOn(fresh, Key.Enter);
        check("a heading; Enter after it begins a line: " + Said(fresh), fresh.Value.Text == "# Планы на неделю\n" && notes.Count == 5);
        await TypeInto(fresh, "[] позвонить врачу");
        await Task.Delay(60);
        KeyOn(fresh, Key.Enter);
        await TypeInto(fresh, "купить подарок");
        check("brackets typed make a box, Enter goes on with the list: " + Said(fresh), fresh.Value.Text == "# Планы на неделю\n☐ позвонить врачу\n☐ купить подарок");
        fresh.Select(fresh.Value.Text.IndexOf("врачу"), 5);
        KeyDownWith(fresh, () => fresh.Toggle(Looks.Bold));
        fresh.Select(fresh.Value.Text.IndexOf("подарок") + 2, 0);
        fresh.Toggle(Looks.Under);
        check("what is chosen is bold, the word the caret is in underlined: " + fresh.Value.Format, fresh.Value.Format == $"b{fresh.Value.Text.IndexOf("врачу")}+5 u{fresh.Value.Text.IndexOf("подарок")}+7");
        var whole = fresh.Value;
        fresh.Select(whole.Text.IndexOf("врачу") - 3, 6);   // plain letters and bold ones: they have no look in common
        KeyOn(fresh, Key.Enter);
        check("Enter over letters of two looks begins a line in their place: " + Said(fresh), Said(fresh).Contains("☐ позвони / ☐ чу /"));
        fresh.Undo();
        check("…and undone they are back as they were", fresh.Value.Same(whole));
        fresh.ToEnd();
        fresh.Toggle(Looks.Under);
        await TypeInto(fresh, " маме");
        KeyOn(fresh, Key.Enter); KeyOn(fresh, Key.Enter);
        check("an empty item ends the list: " + Said(fresh), fresh.Value.Text.EndsWith("подарок маме\n"));
        fresh.Toggle(Looks.Italic);
        await TypeInto(fresh, "важно");
        check("a look chosen for what is typed next: " + fresh.Value.Format, fresh.Value.Is(fresh.Value.Text.IndexOf("важно"), 5, Looks.Italic) && !fresh.Value.Is(0, fresh.Value.Length, Looks.Italic));
        // the menu of the right button
        fresh.Select(fresh.Value.Text.IndexOf("важно"), 5);
        FillFormatMenu(fresh.ContextMenu, fresh);
        fresh.ContextMenu.PlacementTarget = fresh;
        fresh.ContextMenu.IsOpen = true;
        await Task.Delay(700);
        SnapElement(fresh.ContextMenu, folder, "notes-format-menu");
        var rows = fresh.ContextMenu.Items.OfType<MenuItem>().ToList();
        check($"the right button's menu: {rows.Count} rows", rows.Count == 8 && rows[0].StaysOpenOnClick && rows[1].StaysOpenOnClick);
        var signs = ((StackPanel)rows[0].Header).Children.OfType<Border>().ToList();
        Up(signs[3]); Up(signs[4]);
        check("struck and program text from the menu: " + fresh.Value.Format, fresh.Value.Is(fresh.Value.Text.IndexOf("важно"), 5, Looks.Struck) && fresh.Value.Is(fresh.Value.Text.IndexOf("важно"), 5, Looks.Mono) && fresh.ContextMenu.IsOpen);
        rows.First(r => ((TextBlock?)(r.Header as TextBlock))?.Text == L.T("Убрать форматирование")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check("and all of it off again: " + fresh.Value.Format, fresh.Value.Format == $"b{fresh.Value.Text.IndexOf("врачу")}+5 u{fresh.Value.Text.IndexOf("подарок")}+7");
        fresh.ContextMenu.IsOpen = false;
        await Task.Delay(300);
        // a link
        AskLink(fresh, _noteNew.Under);
        await Task.Delay(400);
        var field = Within(_noteNew.Under).OfType<TextBox>().First();
        Snap(folder, "notes-link");
        field.Text = "просто слова"; KeyOn(field, Key.Enter);
        check("words are no address", _noteNew.Under.Children.Count == 1 && fresh.LinkHere == "");
        field.Text = "example.com/plan"; KeyOn(field, Key.Enter);
        await Task.Delay(200);
        check("the chosen word leads there: " + fresh.Value.Format, _noteNew.Under.Children.Count == 0 && fresh.Value.LinkAt(fresh.Value.Text.IndexOf("важно")) == "https://example.com/plan");
        await TypeInto(fresh, " и дальше");
        check("what is typed behind it is no part of it: " + Said(fresh), fresh.Value.Text.EndsWith("важно и дальше") && fresh.Value.LinkAt(fresh.Value.Length - 1) == null && fresh.Value.LinkAt(fresh.Value.Text.IndexOf("важно") + 5) == null);
        int undo = 0;
        var end = Said(fresh);
        while (fresh.CanUndo && undo < 200) { fresh.Undo(); undo++; }
        check($"undone to nothing in {undo} steps: «{Said(fresh)}»", fresh.Blank);
        while (fresh.CanRedo) fresh.Redo();
        check("and done again: " + Said(fresh), Said(fresh) == end);
        // a day, a colour, a pin, a reminder, chosen before it is a note
        fresh.ToEnd();
        Click(ByTip("Дата и время", NoteNewHost));
        await Task.Delay(700);
        Snap(folder, "notes-new-day");
        Click(Within(NoteNewHost).OfType<Button>().First(b => b.Content as string == "Завтра" && b.IsVisible));
        _noteNew.Note.Color = NoteColors[5]; KeepNoteLook(_noteNew.Note);
        Click(ByTip("Закрепить сверху", NoteNewHost));
        Click(ByTip("Напомнить", NoteNewHost));
        await Task.Delay(600);
        Snap(folder, "notes-new-when");
        Click(Within(NoteNewHost).OfType<Button>().First(b => b.Content as string == L.T("Через неделю")));
        await Task.Delay(700);
        Snap(folder, "notes-new");
        check("its reminder waits for it to be saved", _noteNew.Remind != null && _settings.Reminders.Count == 0 && notes.Count == 5);
        KeyOn(fresh, Key.Enter);
        await Task.Delay(500);
        var made = notes[0];
        check("Enter in an ordinary line saves it, with all of that: " + made.Text.Replace("\n", " / ") + " [" + made.Format + "]", notes.Count == 6 && made.Pinned && made.Color == NoteColors[5]
            && made.Text.EndsWith("дальше " + NoteText.DayText(today.AddDays(1), false)) && made.Format.StartsWith("b") && _settings.Reminders is [{ } r0] && r0.Note == made.Id && r0.Title == "Планы на неделю");
        check("and the field is empty for the next one", fresh.Blank && _noteNew.Note.Color == "" && !_noteNew.Note.Pinned && _noteNew.Remind == null);
        Snap(folder, "notes-saved");
        KeyOn(fresh, Key.Enter);
        check("nothing written, nothing saved", notes.Count == 6);
        // on a busy computer letters come in pieces, the space of a sign together with the word behind it
        await TypeInto(fresh, "[] позвонить врачу", pause: 0);
        KeyOn(fresh, Key.Enter);
        check("letters that come all at once make the same box, and Enter goes on with the list: " + Said(fresh), Said(fresh) == "☐ позвонить врачу / ☐ " && notes.Count == 6);
        fresh.Select(0, fresh.Value.Length); fresh.Put(RichText.Empty);
        await TypeInto(fresh, "# Итоги года", pause: 0);
        await Task.Delay(100);
        var top = fresh.Document.Blocks.OfType<Paragraph>().First();
        check("a sign typed makes a heading at once, and is seen no more: " + new TextRange(top.ContentStart, top.ContentEnd).Text, fresh.Value.Text == "# Итоги года" && top.FontWeight == FontWeights.SemiBold && new TextRange(top.ContentStart, top.ContentEnd).Text == "Итоги года" && fresh.Start == 12);
        fresh.Select(0, fresh.Value.Length); fresh.Put(RichText.Empty);
        KeyOn(fresh, Key.Back);   // the words are gone, now the heading itself
        check("and nothing is left of it", fresh.Blank && notes.Count == 6);
        notes.RemoveAt(0); _settings.Reminders.Clear(); RenderNotes();

        // ---- one of the list
        Up(Within(Cards()[1]).OfType<Border>().First(b => b.Uid == "tick:2"));
        await Task.Delay(300);
        check("a box ticked in the list is ticked in the note: " + notes[1].Text.Replace("\n", " / "), notes[1].Text == "Купить\n☐ хлеб\n☑ молоко\n☐ кофе" && _noteOpen == null && Within(NotesList).OfType<TextBlock>().Any(t => t.Text.EndsWith("1 из 3")));
        Point At(System.Windows.Media.Visual text, Rect letter) => text.TransformToAncestor(NotesPage).Transform(letter.TopLeft);
        var read = Within(Cards()[1]).OfType<TextBlock>().First();
        var from = At(read, read.ContentStart.GetPositionAtOffset(1)!.GetCharacterRect(LogicalDirection.Forward));
        EditNote(notes[1], new Point(30, 27));
        await Task.Delay(700);
        var box = _noteOpen!.Box;
        var to = At(box, box.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward));
        Snap(folder, "notes-writing");
        check($"pressed, it is written in on the spot ({to.X - from.X:0.#}, {to.Y - from.Y:0.#} px aside), the caret where it was pressed: {box.Start}", _noteOpen.Note == notes[1] && Math.Abs(to.X - from.X) < 1.1 && Math.Abs(to.Y - from.Y) <= 2 && box.Start is >= 9 and <= 12);
        check("with its tools", Within(NotesList).OfType<Button>().Any(b => b.ToolTip as string == L.T("Галочки")) && Within(NotesList).OfType<Button>().Any(b => b.Content as string == L.T("Готово")));
        box.ToEnd();
        KeyOn(box, Key.Enter);
        await TypeInto(box, "сыр");
        check("Enter goes on with the list: " + Said(box), Said(box) == "Купить / ☐ хлеб / ☑ молоко / ☐ кофе / ☐ сыр");
        await Task.Delay(900);
        check("kept as it is typed", notes[1].Text == box.Value.Text && notes[1].Changed != null);
        KeyOn(box, Key.Back); KeyOn(box, Key.Back);
        box.Select(box.Value.Text.IndexOf("☐ сыр") + 2, 0);
        KeyOn(box, Key.Back);
        check("a step back behind a box takes the box: " + Said(box), Said(box).EndsWith("☐ кофе / сыр"));
        RenderNotes();
        check("the page drawn again leaves the field as it was", _noteOpen?.Box == box && Within(NotesList).Contains(box));
        KeyOn(box, Key.Escape);
        await Task.Delay(500);
        check("Esc: written, and read again", _noteOpen == null && Cards().Count == 5 && !Within(NotesList).OfType<FormatBox>().Any() && _mode == Mode.Expanded);
        // an old one, with signs in its text: they turn into looks as it is changed, not before
        var old = notes[0].Text;
        EditNote(notes[0]);
        await Task.Delay(400);
        check("an old one is shown without its signs: " + Said(_noteOpen!.Box).Split(" / ")[3], !_noteOpen.Box.Value.Text.Contains('*') && _noteOpen.Box.Value.Format.StartsWith("b"));
        EndNoteEdit(); RenderNotes();
        check("looked at, not changed: it is as it was", notes[0].Text == old && notes[0].Changed == null);
        // a quote, a spoiler, program text as they are read
        notes[4].Rich = RichText.Of("> сказано давно\nпароль: qwerty, код: git push и подчёркнуто", "h24+6 m37+8 u48+11 b2+7");
        RenderNotes();
        NotesScroll.ScrollToEnd();
        await Task.Delay(500);
        Snap(folder, "notes-written");
        var words = Within(Cards()[4]).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<Run>()).ToList();
        var secret = words.First(r => r.Text == "qwerty");
        check("a spoiler is covered", secret.Foreground == System.Windows.Media.Brushes.Transparent && words.Any(r => r.Text == "git push" && r.FontFamily.Source == FormatBox.MonoFace.Source));
        secret.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = ContentElement.MouseLeftButtonUpEvent });
        check("read once it is clicked", secret.Foreground != System.Windows.Media.Brushes.Transparent && _noteOpen == null);

        // ---- colours, pins, deleted and back
        NotesScroll.ScrollToTop();
        EditNote(notes[2]);
        await Task.Delay(400);
        Click(Within(NotesList).OfType<Button>().First(b => b.ToolTip as string == L.T("Цвет заметки")));
        await Task.Delay(300);
        var dots = PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>().Select(s => s.RootVisual).Where(v => v != null).SelectMany(v => Within(v!)).OfType<Border>().Where(b => b.Uid.StartsWith("color:")).ToList();
        check($"its colours: {dots.Count}", dots.Count == NoteColors.Length + 1);
        Up(dots[^1]);
        await Task.Delay(200);
        check("a colour for the one being written in", _noteOpen?.Note.Color == NoteColors[^1]);
        EndNoteEdit(); RenderNotes();
        await Task.Delay(300);
        var bell = notes[2];
        RemindOfNote(bell, DateTime.Now.AddHours(3));
        int had = notes.Count;
        DeleteNote(bell);
        await Task.Delay(400);
        Snap(folder, "notes-deleted");
        check("deleted, with its reminder; it can be had back", notes.Count == had - 1 && !_settings.Reminders.Any(r => r.Note == bell.Id) && Within(NotesList).OfType<Button>().Any(b => b.Content as string == "Вернуть"));
        Click(Within(NotesList).OfType<Button>().First(b => b.Content as string == "Вернуть"));
        check("back where it was, the reminder too", notes[2] == bell && _settings.Reminders.Any(r => r.Note == bell.Id));

        // ---- the search
        notes.Add(new Note { Text = "Пароль от Wi-Fi у родителей" });
        RenderNotes();
        await Task.Delay(300);
        var search = Within(NoteSearchHost).OfType<TextBox>().First();
        search.Text = "wi-fi пароль";
        await Task.Delay(300);
        check($"a search among many: {Cards().Count} found", NoteSearchHost.IsVisible && Cards().Count == 1);
        Snap(folder, "notes-search");
        search.Text = "";
        _settings.Reminders.Clear();

        static void KeyDownWith(FormatBox b, Action act) { b.Focus(); act(); }
    }

    /// <summary>
    /// "noteshand": the same with a real mouse and real keys: words chosen in one move from a note that is only read, the right button on them,
    /// a sign of its menu, letters typed, all of it copied into the new note.
    /// </summary>
    private async Task OwnNotesHandAsync(string folder, Action<string, bool> check)
    {
        var fake = _fakeCursor;
        _fakeCursor = null;
        NoClickOutside = false;
        Island.IsHitTestVisible = true;
        void Press(bool down, bool right = false) => mouse_event(right ? down ? 0x0008u : 0x0010u : down ? 0x0002u : 0x0004u, 0, 0, 0, IntPtr.Zero);
        static void Send(ushort vk, char c, bool up) => Native.SendInput(1, [new Native.INPUT { type = 1, u = new Native.INPUTUNION { ki = new Native.KEYBDINPUT { wVk = vk, wScan = (ushort)c, dwFlags = (up ? 2u : 0u) | (c != 0 ? 4u : 0u) } } }], System.Runtime.InteropServices.Marshal.SizeOf<Native.INPUT>());
        async Task Keys(params ushort[] vk) { foreach (var k in vk) Send(k, '\0', false); foreach (var k in vk.Reverse()) Send(k, '\0', true); await Task.Delay(120); }
        async Task Type(string s) { foreach (var c in s) { Send(0, c, false); Send(0, c, true); await Task.Delay(15); } await Task.Delay(150); }

        var notes = NotesStore.Notes;
        notes.Clear();
        notes.AddRange([new Note { Text = "Завтра забрать посылку\n☐ и письмо для соседа" }, new Note { Text = "Вторая заметка, просто слова" }]);
        TabNotes.IsChecked = true;
        _pinnedOpen = true;
        Expand();
        RenderNotes();
        await Task.Delay(1500);
        List<NoteLines> Cards() => Within(NotesList).OfType<NoteLines>().ToList();
        // where a letter of a line that is only read stands on the screen
        Point Letter(TextBlock t, int i) => t.PointToScreen(t.ContentStart.GetPositionAtOffset(i + 1)!.GetCharacterRect(LogicalDirection.Forward) is var r ? new Point(r.X, r.Y + r.Height / 2) : default);
        var line = Within(Cards()[0]).OfType<TextBlock>().First();
        Point first = Letter(line, 7), last = Letter(line, 14);
        await GlideTo(first with { X = first.X + 1 }, 200);
        await Task.Delay(100);
        Press(true);
        await Task.Delay(180);
        await GlideTo(last, 300);
        await Task.Delay(100);
        Press(false);
        await Task.Delay(400);
        var box = _noteOpen?.Box;
        string Chosen() => box == null ? "" : box.Value.Slice(box.Start, box.Chosen).Text;
        check($"pressed in a note and drawn over a word: it is written in, with «{Chosen()}» chosen", box != null && Chosen() == "забрать");
        if (box == null) return;
        await GlideTo(new Point((first.X + last.X) / 2, first.Y), 150);
        Press(true, right: true); await Task.Delay(60); Press(false, right: true);
        await Task.Delay(900);
        check($"the right button on it: its menu, «{Chosen()}» still chosen", box.ContextMenu.IsOpen && Chosen() == "забрать");
        if (box.ContextMenu.IsOpen)
        {
            var signs = ((StackPanel)box.ContextMenu.Items.OfType<MenuItem>().First().Header).Children.OfType<Border>().ToList();
            await GlideTo(MiddleOf(signs[0]), 200);
            Press(true); await Task.Delay(60); Press(false);
            await Task.Delay(250);
            await GlideTo(MiddleOf(signs[2]), 150);
            Press(true); await Task.Delay(60); Press(false);
            await Task.Delay(250);
            SweepShot(folder, "notes-hand-menu");
            check("two signs of it, the menu stays open: " + box.Value.Format, box.Value.Format == "b7+7 u7+7" && box.ContextMenu.IsOpen);
            await Keys(0x1B);
            await Task.Delay(300);
        }
        check($"Esc closes the menu alone, the note is still written in: {_mode}", !box.ContextMenu.IsOpen && _noteOpen?.Box == box && _mode == Mode.Expanded);
        await Keys(0x23);   // End
        await Type(" сегодня");
        await Keys(0x0D);
        await Type("строка");
        check("real keys: " + box.Value.Text.Replace("\n", " / "), box.Value.Text == "Завтра забрать посылку сегодня\nстрока\n☐ и письмо для соседа");
        await Keys(0x11, 0x41);   // Ctrl+A
        await Keys(0x11, 0x43);   // Ctrl+C
        await GlideTo(MiddleOf(_noteNew!.Box) with { X = _noteNew.Box.PointToScreen(new Point(60, 0)).X }, 300);
        Press(true); await Task.Delay(60); Press(false);
        await Task.Delay(300);
        await Keys(0x11, 0x56);   // Ctrl+V
        await Task.Delay(300);
        check("copied into the new note, looks and all: " + _noteNew.Box.Value.Format, _noteNew.Box.Value.Same(box.Value));
        string? plain = null;
        try { plain = Clipboard.GetText(); } catch (System.Runtime.InteropServices.COMException) { }
        check("for other programs the words alone: " + plain?.Replace("\r\n", " / "), plain == "Завтра забрать посылку сегодня\r\nстрока\r\n☐ и письмо для соседа");
        // the right button on a note that is only read
        var second = Within(Cards()[^1]).OfType<TextBlock>().First();
        await GlideTo(Letter(second, 10), 250);
        Press(true, right: true); await Task.Delay(80); Press(false, right: true);
        await Task.Delay(900);
        box = _noteOpen?.Box;
        SweepShot(folder, "notes-hand-right");
        check($"the right button on a note that is read: its word «{Chosen()}» is chosen, the menu is there", _noteOpen?.Note == notes[1] && Chosen() == "заметка" && box!.ContextMenu.IsOpen);
        await Keys(0x1B); await Task.Delay(200); await Keys(0x1B);
        await Task.Delay(300);
        check("Esc and Esc: the menu, then the note", _noteOpen == null && _mode == Mode.Expanded);
        _noteNew.Box.Value = RichText.Empty;
        Native.SetCursorPos(60, 900);
        Island.IsHitTestVisible = false;
        _fakeCursor = fake;
    }
}
#endif
