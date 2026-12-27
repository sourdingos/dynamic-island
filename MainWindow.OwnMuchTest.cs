#if DEBUG   // a measurement: not in the release build
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; much": how long the island's thread is held by pages with much on them, and by one letter typed into a long note.</summary>
public partial class MainWindow
{
    /// <summary>From the call till all of it is laid out and handed over to be drawn.</summary>
    private async Task<double> Holds(Action act)
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var clock = Stopwatch.StartNew();
        act();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        return clock.Elapsed.TotalMilliseconds;
    }

    private async Task<string> Held(Action act, int times = 5)
    {
        var all = new List<double>();
        for (int i = 0; i < times; i++) all.Add(await Holds(act));
        return $"first {all[0]:0.0} ms, then {all.Skip(1).Order().ElementAt((times - 1) / 2):0.0}";
    }

    private async Task OwnMuchAsync(string folder, Action<string, bool> check)
    {
        _pinnedOpen = true;
        Expand();
        await Task.Delay(1500);
        // ---- every tab as it is
        foreach (var tab in PageTabs.Append(TabSettings))
        {
            if (tab.Visibility != Visibility.Visible) continue;
            var all = new List<double>();
            string by = "";
            for (int round = 0; round < 3; round++)
            {
                (tab == TabHome ? TabSettings : TabHome).IsChecked = true;
                await Task.Delay(650);
                using var watch = new PerfWatch(Dispatcher, frames: false);
                all.Add(await Holds(() => tab.IsChecked = true));
                await Task.Delay(650);
                _ = watch.Report();
                if (watch.Long.Count > 0 && watch.Long.Max(l => l.Ms) > 40) by += $"; time {round + 1}: " + string.Join(", ", watch.Long.OrderByDescending(l => l.Ms).Take(3).Select(l => $"{l.Ms:0} {l.Name}"));
            }
            Log.Write($"own: much, {tab.Name}: {string.Join(", ", all.Select(t => $"{t:0}"))} ms{by}");
        }
        // ---- what the tab «Система» and the settings ask Windows for on the island's thread
        foreach (var (name, ask) in new (string, Action)[]
        {
            ("the mixer", RefreshMixer), ("the microphone", () => _ = _audio.MicMuted), ("Discord's sound", () => _ = _audio.AppState("discord")), ("all of it", () => _ = RefreshSystemAsync(false)),
            ("the settings", RefreshSettingsPage), ("of them: the look's controls", RefreshLookControls), ("the programs to hide in", FillHideAppPicker), ("the theme editor", BuildThemeEditor), ("the hot keys", () => _ = CommandHotkeyHint()),
            ("the right to see frames", RefreshFpsAccess), ("the notices' hint", RefreshNotifyHint), ("started with Windows", () => _ = Autostart.IsEnabled),
            ("Claude's hooks", RefreshClaudeHooksUi), ("Codex' hooks", RefreshCodexHooksUi), ("Antigravity's hooks", RefreshAntigravityHooksUi),
        })
        {
            var clock = Stopwatch.StartNew();
            ask();
            double once = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            for (int i = 0; i < 5; i++) ask();
            Log.Write($"own: much, {name}: {once:0.0} ms, then {clock.Elapsed.TotalMilliseconds / 5:0.0}");
        }
        // ---- shelves
        var games = Games.Games.ToList();
        var titles = Mangas.Titles.ToList();
        foreach (int many in new[] { 20, 250 })
        {
            Games.Games.Clear();
            for (int i = 0; i < many; i++) Games.Games.Add(new Game { Name = "Игра " + i, State = i % 3 == 0 ? "playing" : "done" });
            Mangas.Titles.Clear();
            for (int i = 0; i < many; i++) Mangas.Titles.Add(new Manga { Name = "Тайтл " + i, State = i % 3 == 0 ? "reading" : "done", Read = i, Chapters = i + 20 });
            foreach (bool manga in new[] { false, true })
            {
                _settings.FunPart = manga ? "manga" : "games";
                TabHome.IsChecked = true;
                await Task.Delay(650);
                double first = await Holds(() => TabFun.IsChecked = true);
                await Task.Delay(900);
                TabHome.IsChecked = true;
                await Task.Delay(650);
                Log.Write($"own: much, {(manga ? "manga" : "games")} {many}: the tab {first:0} ms, again {await Holds(() => TabFun.IsChecked = true):0}, drawn again {await Held(ShowFunPage)}");
                await Task.Delay(400);
            }
        }
        Games.Games.Clear(); Games.Games.AddRange(games);
        Mangas.Titles.Clear(); Mangas.Titles.AddRange(titles);
        // ---- notes
        var notes = NotesStore.Notes.ToList();
        const string lorem = "☐ хлеб и молоко\n☑ позвонить маме 24.12.2026 18:30\n• пункт списка\nПросто слова, которые занимают строку, и ссылка https://example.com/page\n> цитата\n# Заголовок\n1. первое\n2. второе\nещё одна строка";
        foreach (int many in new[] { 10, 60, 250 })
        {
            NotesStore.Notes.Clear();
            for (int i = 0; i < many; i++) NotesStore.Notes.Add(new Note { Text = $"Заметка {i}\n{lorem}", Format = "b0+7 i20+5", Created = DateTime.Now.AddHours(-i) });
            TabHome.IsChecked = true;
            await Task.Delay(700);
            Log.Write($"own: much, notes {many}: the tab {await Holds(() => TabNotes.IsChecked = true):0.0} ms; drawn again {await Held(() => RenderNotes())}");
            await Task.Delay(500);
        }
        // ---- a long note typed in
        foreach (int lines in new[] { 5, 60, 400 })
        {
            NotesStore.Notes.Clear();
            NotesStore.Notes.Add(new Note { Text = string.Join("\n", Enumerable.Range(0, lines).Select(i => $"☐ строка номер {i}, в ней несколько слов")), Format = "b2+6 i30+5" });
            RenderNotes();
            await Task.Delay(300);
            double opens = await Holds(() => EditNote(NotesStore.Notes[0]));
            await Task.Delay(600);
            var box = _noteOpen!.Box;
            box.Focus();
            box.ToEnd();
            await Task.Delay(300);
            var letter = await Held(() => TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, box, "а")), 13);
            var moved = await Held(() => box.Select(Math.Max(0, box.Start - 1), 0), 13);
            var looks = await Held(() => { box.Select(3, 6); box.Toggle(Looks.Bold); }, 7);
            Log.Write($"own: much, a note of {lines} lines ({box.Value.Length} letters): opened in {opens:0.0} ms; a letter: {letter}; the caret moved: {moved}; made bold: {looks}");
            EndNoteEdit();
        }
        NotesStore.Notes.Clear();
        NotesStore.Notes.AddRange(notes);
        // ---- to-dos
        var todos = _settings.WidgetTodos.ToList();
        var history = TodoStore.History.ToList();
        foreach (var (now, past) in new[] { (10, 60), (60, 1000) })
        {
            _settings.WidgetTodos.Clear();
            for (int i = 0; i < now; i++) _settings.WidgetTodos.Add(new WidgetTodo { Id = "t" + i, Text = $"Дело номер {i}, про которое надо не забыть", Format = "b0+4", Created = DateTime.Now.AddDays(-i) });
            TodoStore.History.Clear();
            for (int i = 0; i < past; i++) TodoStore.History.Add(new DoneTodo { Id = "d" + i, Text = $"Сделано {i}", Created = DateTime.Now.AddHours(-i * 5 - 9), Done = DateTime.Now.AddHours(-i * 5) });
            TabHome.IsChecked = true;
            await Task.Delay(500);
            double opens = await Holds(() => OpenHomePart("todo"));
            await Task.Delay(900);
            double past_ = await Holds(() => PressWords(L.T("История")));
            await Task.Delay(300);
            Log.Write($"own: much, to-dos {now} and {past} done: opened in {opens:0.0} ms, the history in {past_:0.0} ms, looked at again: {await Held(() => TickHome())}");
            TabNotes.IsChecked = true;
            await Task.Delay(400);
        }
        _settings.WidgetTodos.Clear(); _settings.WidgetTodos.AddRange(todos);
        TodoStore.History.Clear(); TodoStore.History.AddRange(history);
        TabHome.IsChecked = true;
        await Task.Delay(300);
        check("measured", true);
    }

    /// <summary>A chip or a key with these words is pressed.</summary>
    private void PressWords(string words)
    {
        var one = Within(this).OfType<Border>().FirstOrDefault(b => b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == words);
        one?.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
    }
}
#endif
