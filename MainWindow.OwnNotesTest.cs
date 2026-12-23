#if DEBUG   // a look at the notes: not in the release build
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; notes": boxes ticked in a note, a note written with the tools over it, a day put in, colours, pins, the search, one deleted and had back.</summary>
public partial class MainWindow
{
    private async Task OwnNotesAsync(string folder, Action<string, bool> check)
    {
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        static void Up(UIElement e) => e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        Button ByTip(string tip) => Within(NotesPage).OfType<Button>().First(b => b.IsVisible && b.ToolTip as string == tip);
        void Key(TextBox box, Key k) => box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, k) { RoutedEvent = PreviewKeyDownEvent });
        void Type(TextBox box, string s) { foreach (var c in s) { box.SelectedText = c.ToString(); box.CaretIndex = box.SelectionStart + 1; box.SelectionLength = 0; } }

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

        Up(Within(Cards()[1]).OfType<Border>().First(b => b.Uid == "tick:2"));
        await Task.Delay(300);
        check("a box ticked in the list is ticked in the note: " + notes[1].Text.Replace("\n", " / "), notes[1].Text == "Купить\n☐ хлеб\n☑ молоко\n☐ кофе" && _noteEditing == null && Within(NotesList).OfType<TextBlock>().Any(t => t.Text.EndsWith("1 из 3")));

        // ---- written in
        Up(Cards()[1]);
        await Task.Delay(700);
        var box = _noteBox!;
        check("a click opens it to be written in, with its tools", _noteEditing == notes[1] && box.IsVisible && Within(NotesPage).OfType<Button>().Any(b => b.ToolTip as string == "Галочки"));
        box.CaretIndex = box.Text.Length;
        Key(box, System.Windows.Input.Key.Enter);
        Type(box, "сыр");
        check("Enter goes on with the list: " + Shown(box), Shown(box) == "Купить / ☐ хлеб / ☑ молоко / ☐ кофе / ☐ сыр");
        Key(box, System.Windows.Input.Key.Enter); Key(box, System.Windows.Input.Key.Enter);
        Type(box, "[] чай");
        check("an empty item ends it, brackets typed make a box: " + Shown(box), Shown(box).EndsWith("☐ сыр / ☐ чай"));
        box.Select(0, 6);
        Click(ByTip("Заголовок"));
        box.Select(box.Text.IndexOf("хлеб"), 4);
        Click(ByTip("Жирный (Ctrl+B)"));
        check("the tools change what is chosen: " + Shown(box), Shown(box).StartsWith("# Купить / ☐ **хлеб** /"));
        box.CaretIndex = box.Text.Length;
        Click(ByTip("Дата и время"));
        await Task.Delay(700);
        Snap(folder, "notes-writing");
        Click(Within(NotesPage).OfType<Button>().First(b => b.Content as string == "Завтра" && b.IsVisible));
        await Task.Delay(300);
        check("a day is written in: " + Shown(box), Shown(box).TrimEnd().EndsWith("☐ чай " + NoteText.DayText(today.AddDays(1), false)));
        await Task.Delay(900);
        check("kept as it is typed", notes[1].Text == box.Text && notes[1].Changed != null);
        RenderNotes();
        check("the page drawn again leaves the field as it was", _noteBox == box && Within(NotesList).Contains(box));
        Key(box, System.Windows.Input.Key.Escape);
        await Task.Delay(500);
        check("Esc: written, and read again", _noteEditing == null && Cards().Count == 5 && !Within(NotesList).OfType<TextBox>().Any() && _mode == Mode.Expanded);
        Snap(folder, "notes-written");

        // ---- a new one from the button; nothing written, nothing kept
        Click(ByTip("Новый список с галочками"));
        await Task.Delay(500);
        check("a new list starts with a box", _noteBox?.Text == "☐ " && notes.Count == 6);
        EndNoteEdit(); RenderNotes();
        check("left empty, it is gone", notes.Count == 5);
        Click(ByTip("Новая заметка с датой и временем"));
        await Task.Delay(400);
        Type(_noteBox!, "звонок");
        EndNoteEdit(); RenderNotes();
        check("one with the time now: " + notes[0].Text, notes[0].Text.EndsWith(" звонок") && NoteText.Spans(notes[0].Text)[0].When is { } w && (DateTime.Now - w).Duration() < TimeSpan.FromMinutes(2));

        // ---- colours, pins, deleted and back
        Up(Cards().First(c => c.Children.Count > 0 && Within(c).OfType<TextBlock>().Any(t => t.Inlines.OfType<System.Windows.Documents.Run>().Any(r => r.Text == "одно"))));
        await Task.Delay(400);
        Click(Within(NotesPage).OfType<Button>().Last(b => b.ToolTip as string == "Цвет заметки"));
        check("a colour for the one being written in", _noteEditing?.Color == NoteColors[^1] && _noteBox != null);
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

        static string Shown(TextBox b) => string.Join(" / ", NoteText.Lines(b.Text));
    }
}
#endif
