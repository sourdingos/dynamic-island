using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: words are added to «Учёба»: a list pasted from a chat, a file, a teacher's whole programme. As it is written the page says what was understood of it
/// and what had better be looked at, before anything is kept. The same page is where a list is corrected: what is known of its words stays.
/// </summary>
public partial class MainWindow
{
    private TextBox? _studyText;

    private UIElement StudyAddPage(StudySet? into)
    {
        var box = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Height = 196, FontSize = 13, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 9, 10, 9),
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, MaxLength = 400_000, SpellCheck = { IsEnabled = false },
        };
        foreach (var (p, r) in new[] { (Control.ForegroundProperty, "Fg"), (System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Fg"), (System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "AccentBlue") }) box.SetResourceReference(p, r);
        AutomationProperties.SetName(box, L.T("Список слов"));
        _studyText = box;
        var hint = StudyWords(L.T("Слово, тире, перевод. Каждое с новой строки:") + "\n\nqueue - очередь\nline - линия, очередь\nslow down - сбавить темп\n\n" + L.T("Пустая строка начинает новую порцию. Строка с # называет урок:") + "\n# " + L.T("Урок 2. В магазине"), 12.5, ink: "Fg3");
        (hint.IsHitTestVisible, hint.VerticalAlignment, hint.Margin) = (false, VerticalAlignment.Top, new Thickness(12, 9, 12, 0));
        var field = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Child = new Grid { Children = { hint, box } } };
        field.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        field.SetResourceReference(Border.BorderBrushProperty, "TileStroke");

        var name = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, Width = 250, MaxLength = 80, Text = into?.Name ?? "" };
        AutomationProperties.SetName(name, L.T("Название"));
        bool named = into != null, filling = false;
        int pace = into?.Pace ?? 0;
        bool paced = into != null;
        var paces = new WrapPanel();
        var paceRow = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Children = { StudyWords(L.T("Следующий урок открывается"), 12, ink: "Fg2"), paces } };
        var said = new StackPanel { Margin = new Thickness(2, 10, 2, 0) };
        var save = new Button { Style = (Style)FindResource("AccentPill"), Padding = new Thickness(18, 8, 18, 8), Focusable = false };
        StudyDraft draft = StudyText.Read("");
        HashSet<string> slips = [];
        name.TextChanged += (_, _) => { if (filling) return; named = name.Text.Trim().Length > 0; Tell(); };

        void ShowPaces()
        {
            paces.Children.Clear();
            foreach (var (days, text) in new[] { (0, L.T("когда прошлый почти выучен")), (3, L.T("раз в 3 дня")), (7, L.T("раз в неделю")) }.Concat(pace is 0 or 3 or 7 ? [] : new[] { (pace, L.F("раз в {0}", Counted(pace, L.T("день"), L.T("дня"), L.T("дней")))) }))
            {
                var (chip, light) = OnOffChip(text, () => { pace = days; paced = true; ShowPaces(); });
                light(pace == days);
                chip.Margin = new Thickness(0, 5, 6, 0);
                paces.Children.Add(chip);
            }
        }

        StudySet? Same() => into ?? Study.Named(name.Text);

        void Tell()
        {
            said.Children.Clear();
            int fit = draft.Lines.Count(l => l.Fits);
            void Line(string text, string colour = "", string ink = "Fg2")
            {
                var t = StudyWords(text, 12.5, ink: ink);
                if (colour.Length == 0) { t.Margin = new Thickness(0, 1, 0, 1); said.Children.Add(t); return; }
                var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = TintText(colour), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 8, 0) };
                DockPanel.SetDock(dot, Dock.Left);
                said.Children.Add(new DockPanel { Margin = new Thickness(0, 1, 0, 1), Children = { dot, t } });
            }
            if (draft.Lines.Count > 0)
            {
                int lessons = draft.Lines.Where(l => l.Fits).Select(l => l.Lesson).Distinct().Count(), portions = draft.Lines.Where(l => l.Fits).CountBy(l => (l.Lesson, l.Portion)).Sum(p => StudyPlan.PortionsOf(p.Value));
                Line(L.T("Понято:") + " " + WordsOf(fit) + (lessons > 1 ? ", " + Counted(lessons, L.T("урок"), L.T("урока"), L.T("уроков")) : "") + (portions > 1 ? ", " + Counted(portions, L.T("порция"), L.T("порции"), L.T("порций")) : "") + ".", ink: "Fg");
                // what is worth a look, the worst first
                var doubts = draft.Lines.Select(l => (Line: l, Said: l.Doubt switch
                    {
                        StudyDoubt.NoMeaning => (0, StudyWrong, L.F("«{0}»: не вижу перевода, строка не войдёт.", Shorten(l.Term, 50))),
                        StudyDoubt.Guessed => (1, StudyBegun, L.F("«{0}» и «{1}»: тире не было, разделено там, где сменился алфавит.", l.Term, l.Meaning)),
                        StudyDoubt.Again => (3, StudyBlue, L.F("«{0}» встретилось дважды, переводы объединены: {1}.", l.Term, l.Meaning)),
                        _ => slips.Count > 0 && StudySlips(l).Where(slips.Contains).ToList() is { Count: > 0 } s ? (2, StudyBegun, L.F("Похоже на опечатку: {0}.", string.Join(", ", s))) : (9, "", ""),
                    })).Where(d => d.Said.Item1 < 9).OrderBy(d => d.Said.Item1).ToList();
                foreach (var d in doubts.Take(6)) Line(d.Said.Item3, d.Said.Item2);
                if (doubts.Count > 6) Line(L.F("И ещё строк, на которые стоит взглянуть: {0}.", doubts.Count - 6));
                var alike = StudyAlike(draft);
                if (alike.Count > 0) Line(L.F("Одинаковый перевод: {0}. В одном вопросе они не встретятся.", string.Join("; ", alike.Take(3))), StudyRight);
            }
            if (fit > 0 && Same() is { } same)
            {
                if (into == null) Line(L.F("Список «{0}» уже есть: слова в нём обновятся, а выученное останется.", same.Name), StudyBlue);
                if (StudyBook.Gone(draft, same) is > 0 and var gone) Line(L.F("Из списка уйдёт {0}: в новом тексте их нет.", WordsOf(gone)), StudyBegun);
            }
            paceRow.Visibility = draft.Lessons.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            save.Content = Same() != null ? L.T("Обновить список") : fit > 0 ? L.F("Добавить {0}", WordsOf(fit)) : L.T("Добавить");
            save.IsEnabled = fit > 0;
            save.Opacity = fit > 0 ? 1 : 0.45;
            Remeasure();
        }

        void Read()
        {
            draft = StudyText.Read(box.Text);
            if (!named)
            {
                filling = true;
                name.Text = draft.Name.Length > 0 ? draft.Name : draft.Lessons.Count == 1 && draft.Lessons[0].Length > 0 ? draft.Lessons[0] : draft.Lines.Count > 0 ? Study.Free(L.F("Список от {0}", DateTime.Now.ToString("d MMMM", Loc.Culture))) : "";
                filling = false;
            }
            if (!paced && draft.Pace > 0) { pace = draft.Pace; }
            ShowPaces();
            Tell();
        }
        var pause = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        int asked = 0;
        pause.Tick += async (_, _) =>
        {
            pause.Stop();
            Read();
            int n = ++asked;
            var found = await StudySpell(draft);
            if (n != asked || !box.IsLoaded || found.SetEquals(slips)) return;
            slips = found;
            Tell();
        };
        box.TextChanged += (_, _) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; pause.Stop(); pause.Start(); };
        box.Unloaded += (_, _) => pause.Stop();

        Button Tool(string text, Action click)
        {
            var b = new Button { Style = (Style)FindResource("ToolChip"), Content = text, Margin = new Thickness(0, 0, 6, 0), Focusable = false };
            b.Click += (_, _) => click();
            return b;
        }
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                Tool(L.T("Вставить из буфера"), () =>
                {
                    string text = "";
                    try { text = Clipboard.GetText(); } catch (System.Runtime.InteropServices.ExternalException ex) { Log.Write("study: paste: " + ex.Message); }
                    if (text.Trim().Length == 0) { ShowToast("\uE77F", L.T("В буфере нет текста"), L.T("Скопируйте список в чате и нажмите ещё раз")); return; }
                    box.Text = box.Text.Trim().Length == 0 ? text : box.Text.TrimEnd() + "\n\n" + text;
                }),
                Tool(L.T("Открыть файл…"), () => { if (PickPath(folder: false, L.T("Список слов: текст, таблица или документ Word"), L.T("Списки слов") + "|" + StudyFile.Kinds + "|" + L.T("Все файлы") + "|*.*") is { } path) OpenStudyFile(path); }),
            },
        };
        save.Click += (_, _) =>
        {
            pause.Stop();
            Read();
            if (!draft.Lines.Any(l => l.Fits)) return;
            var had = Same();
            var set = Study.Take(draft, name.Text.Trim().Length > 0 ? name.Text : L.T("Без названия"), pace, had, DateTime.Now);
            Study.Save();
            Log.Write($"study: a list {(had != null ? "changed" : "added")}: {set.Words.Count()} words, {set.Lessons.Count} lessons");
            GoStudy(into != null ? "set:" + set.Id : "");
            ShowToast("\uE7BE", had != null ? L.T("Список обновлён") : L.T("Слова добавлены"), set.Name + ": " + WordsOf(set.Words.Count()));
        };
        DockPanel.SetDock(save, Dock.Right);
        var bottom = new DockPanel { Margin = new Thickness(0, 12, 0, 2), Children = { save, AtelierPlaceholder(name, L.T("Название")) } };
        ((Grid)bottom.Children[1]).HorizontalAlignment = HorizontalAlignment.Left;
        if (into != null) box.Text = StudyText.Write(into);
        ShowPaces();
        Read();
        pause.Stop();
        if (into != null) pause.Start();
        var page = new StackPanel { Margin = new Thickness(0, 0, 2, 0), Children = { field, tools, said, paceRow, bottom } };
        page.Loaded += (_, _) => { if (!(Settings.ReadOnly && App.TestRun)) { if (!IsActive) Activate(); Dispatcher.BeginInvoke(() => { if (box.IsVisible) Keyboard.Focus(box); }, DispatcherPriority.Input); } };
        return page;
    }

    /// <summary>A file chosen, or dropped on the island.</summary>
    private void OpenStudyFile(string path)
    {
        string text;
        try { text = StudyFile.Read(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            Log.Write("study: a file: " + ex.GetType().Name + ": " + ex.Message);
            ShowToast("\uE783", L.T("Файл не открылся"), ex.Message, ms: 5000);
            return;
        }
        if (_studyView != "add") OpenStudyTab("add");
        else if (_mode != Mode.Expanded) OpenTab(TabStudy);
        _studyText!.Text = text;
        _studyText.CaretIndex = 0;
    }

    /// <summary>"queue, line": words that mean the same, and so are kept apart.</summary>
    private static List<string> StudyAlike(StudyDraft draft)
    {
        var by = new Dictionary<string, List<string>>();
        foreach (var l in draft.Lines.Where(l => l.Fits))
            foreach (var m in Services.StudyWords.Meanings(l.Meaning)) { if (!by.TryGetValue(m, out var terms)) by[m] = terms = []; if (!terms.Contains(l.Term)) terms.Add(l.Term); }
        return [.. by.Where(b => b.Value.Count > 1).Select(b => string.Join(", ", b.Value.Take(4)) + " (" + b.Key + ")").Distinct()];
    }

    // ================================================================ slips of the pen

    private static readonly Regex OneWord = new(@"[\p{L}]+(?:['’-][\p{L}]+)*", RegexOptions.Compiled);
    /// <summary>What Windows' own dictionaries said of a word (null: they don't know that language).</summary>
    private static readonly Dictionary<string, bool> Spelt = [];

    private static IEnumerable<string> StudySlips(StudyLine l) =>
        OneWord.Matches(l.Term + " " + l.Meaning).Select(m => m.Value).Where(w => w.Length > 3 && !char.IsUpper(w[0]));

    /// <summary>The words Windows' dictionaries don't know. Asked aside; nothing leaves the computer.</summary>
    private static async Task<HashSet<string>> StudySpell(StudyDraft draft)
    {
        var words = draft.Lines.Where(l => l.Fits).SelectMany(StudySlips).Distinct().Take(3000).ToList();
        if (words.Count == 0) return [];
        try
        {
            return await Task.Run(() =>
            {
                lock (Spelt)
                {
                    var ask = words.Where(w => !Spelt.ContainsKey(w)).ToList();
                    if (ask.Count > 0)
                    {
                        var spelling = new Spelling();
                        string? ru = spelling.DictionaryFor(0x0419), en = spelling.DictionaryFor(0x0409);
                        foreach (var w in ask)
                        {
                            var tag = w.Any(c => c is >= '\u0400' and <= '\u04FF') ? ru : en;
                            Spelt[w] = tag == null || spelling.IsWord(tag, w);
                        }
                    }
                    return words.Where(w => !Spelt[w]).ToHashSet();
                }
            });
        }
        catch (Exception ex) { Log.Write("study: spelling: " + ex.GetType().Name + ": " + ex.Message); return []; }
    }
}
