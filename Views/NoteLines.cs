using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a note as it is read: its lines with their boxes (a click ticks one off right here), lists, headings, bold and struck
/// words, links that open, days as small labels. Built anew for another text; what the text can hold is <see cref="NoteText"/>'s.
/// </summary>
public sealed class NoteLines : StackPanel
{
    /// <summary>The box of this line was clicked.</summary>
    public event Action<int>? Ticked;
    /// <summary>A day in the text was clicked.</summary>
    public event Action<DateTime>? DayPicked;

    /// <summary>How many lines are left out for being too many.</summary>
    public int Hidden { get; private set; }

    /// <param name="most">no more lines than this (0: all)</param>
    public void Show(string text, int most = 0)
    {
        Children.Clear();
        var lines = NoteText.Lines(text);
        // one too many is shown rather than "one more line"
        int n = most > 0 && lines.Length > most + 1 ? most : lines.Length;
        Hidden = lines.Length - n;
        for (int i = 0; i < n; i++) Children.Add(Line(NoteText.Read(lines[i]), i));
    }

    private FrameworkElement Line(NoteText.Line line, int index)
    {
        if (line.Text.Length == 0 && line.Kind == NoteText.Kind.Text) return new Border { Height = 8 };
        var words = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = line.Kind == NoteText.Kind.Heading ? 15 : 13, LineHeight = line.Kind == NoteText.Kind.Heading ? double.NaN : 18 };
        if (line.Kind == NoteText.Kind.Heading) { words.FontWeight = FontWeights.SemiBold; words.Margin = new Thickness(0, 2, 0, 2); }
        words.SetResourceReference(TextBlock.ForegroundProperty, line.Kind == NoteText.Kind.Done ? "Fg3" : "Fg");
        foreach (var s in NoteText.Spans(line.Text)) words.Inlines.Add(Piece(s, line.Kind == NoteText.Kind.Done));
        if (!line.IsItem) return words;

        double indent = Math.Min(3, line.Mark.TakeWhile(char.IsWhiteSpace).Count() / 2) * 16;
        var row = new DockPanel { Margin = new Thickness(indent, 0, 0, 1) };
        FrameworkElement mark;
        if (line.Kind is NoteText.Kind.Todo or NoteText.Kind.Done) mark = Box(line.Kind == NoteText.Kind.Done, index, NoteText.Plain(line.Text));
        else
        {
            var t = new TextBlock { Text = line.Mark.Trim(), FontSize = 13, LineHeight = 18, MinWidth = 14, Margin = new Thickness(2, 0, 6, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            mark = t;
        }
        DockPanel.SetDock(mark, Dock.Left);
        row.Children.Add(mark);
        row.Children.Add(words);
        return row;
    }

    private FrameworkElement Box(bool done, int index, string name)
    {
        var frame = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.5) };
        if (done)
        {
            frame.SetResourceReference(Border.BackgroundProperty, "Accent");
            frame.BorderBrush = Brushes.Transparent;
            frame.Child = new Path { Data = Geometry.Parse("M 2.6,6.6 L 5.4,9.4 L 10.6,3.6"), Stroke = Brushes.White, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        }
        else frame.SetResourceReference(Border.BorderBrushProperty, "Fg3");
        // more room for the pointer than the box itself takes
        var hit = new Border { Background = Brushes.Transparent, Padding = new Thickness(1, 1, 8, 1), Cursor = Cursors.Hand, Child = frame, VerticalAlignment = VerticalAlignment.Top, Uid = "tick:" + index };
        System.Windows.Automation.AutomationProperties.SetName(hit, name);
        hit.MouseLeftButtonUp += (_, e) => { e.Handled = true; Ticked?.Invoke(index); };
        return hit;
    }

    private Inline Piece(NoteText.Span s, bool done)
    {
        if (s.When is { } when) return Day(when, s.Timed, done);
        Inline piece = new Run(s.Text);
        if (s.Link is { } link)
        {
            var a = new Hyperlink(piece) { TextDecorations = null, Cursor = Cursors.Hand, ToolTip = link, Focusable = false };
            a.SetResourceReference(TextElement.ForegroundProperty, "Accent");
            a.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = true; SafeShell.OpenUrl(link); };
            return a;
        }
        if (s.Bold) piece.FontWeight = FontWeights.Bold;
        if (s.Italic) piece.FontStyle = FontStyles.Italic;
        if (s.Struck || done) piece.TextDecorations = TextDecorations.Strikethrough;
        return piece;
    }

    /// <summary>"чт, 24 дек., 18:30": red once it is over and the line isn't done, the accent's colour today.</summary>
    private InlineUIContainer Day(DateTime when, bool timed, bool done)
    {
        bool over = timed ? when < DateTime.Now : when < DateTime.Today, today = when.Date == DateTime.Today;
        var text = new TextBlock { Text = DayWords(when, timed), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, done ? "Fg3" : over ? "Danger" : today ? "Accent" : "Fg2");
        var plate = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 0, 6, 1), Margin = new Thickness(1, 0, 1, 0), Child = text, Cursor = over ? null : Cursors.Hand };
        plate.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        if (!over)
        {
            plate.ToolTip = L.T("Напомнить в этот день");
            plate.MouseLeftButtonUp += (_, e) => { e.Handled = true; DayPicked?.Invoke(timed ? when : when.Date.AddHours(9)); };
        }
        return new InlineUIContainer(plate) { BaselineAlignment = BaselineAlignment.Center };
    }

    internal static string DayWords(DateTime when, bool timed)
    {
        var day = when.Date == DateTime.Today ? L.T("сегодня") : when.Date == DateTime.Today.AddDays(1) ? L.T("завтра") : when.Date == DateTime.Today.AddDays(-1) ? L.T("вчера")
            : when.ToString(when.Year == DateTime.Today.Year ? "ddd, d MMM" : "d MMM yyyy", Loc.Culture);
        return timed ? $"{day}, {when:HH:mm}" : day;
    }
}

/// <summary>Own: a field a note is typed in knows what a note can hold: Enter goes on with a list, "[] " and "- " become marks, a click on a box ticks it.</summary>
public static class NoteTyping
{
    /// <param name="enter">Enter goes on with a list here (where Enter does something else, only Shift+Enter does).</param>
    public static void Attach(TextBox box, bool enter = true)
    {
        // ☐ and ☑ of one face: left to Windows they come from two, and the ticked one is larger
        box.IsVisibleChanged += (_, _) =>
        {
            if (box.IsVisible && Window.GetWindow(box)?.FontFamily.Source is { } face && !face.Contains("Segoe UI Symbol")) box.FontFamily = new FontFamily(face + ", Segoe UI Symbol");
        };
        bool own = false;
        void Put(string text, int start, int length = 0)
        {
            own = true;
            // as one step for Ctrl+Z, which setting the text would forget altogether
            Replace(box, text);
            own = false;
            box.Select(Math.Clamp(start, 0, box.Text.Length), Math.Clamp(length, 0, box.Text.Length - Math.Clamp(start, 0, box.Text.Length)));
        }
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.Handled || Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || !enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
            if (box.SelectionLength > 0 || NoteText.Enter(box.Text, box.CaretIndex) is not { } next) return;
            e.Handled = true;
            Put(next.Text, next.At);
        };
        box.TextChanged += (_, e) =>
        {
            if (own || e.Changes.Count != 1 || e.Changes.First() is not { AddedLength: 1, RemovedLength: 0 } one || one.Offset >= box.Text.Length || box.Text[one.Offset] != ' ') return;
            if (NoteText.Typed(box.Text, one.Offset + 1) is { } made) Put(made.Text, made.At);
        };
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            int at = box.GetCharacterIndexFromPoint(e.GetPosition(box), false);
            if (at < 0 || at >= box.Text.Length || box.Text[at] is not (NoteText.Open or NoteText.Done)) return;
            if (NoteText.TickAt(box.Text, at) is not { } ticked || ticked[at] == box.Text[at]) return;
            e.Handled = true;
            int caret = box.CaretIndex;
            Put(ticked, caret);
        };
    }

    /// <summary>The field's text becomes this one by changing only what differs: the way back (Ctrl+Z) stays.</summary>
    public static void Replace(TextBox box, string text)
    {
        var old = box.Text;
        int from = 0, back = 0;
        while (from < old.Length && from < text.Length && old[from] == text[from]) from++;
        while (back < old.Length - from && back < text.Length - from && old[old.Length - 1 - back] == text[text.Length - 1 - back]) back++;
        if (from == old.Length && from == text.Length) return;
        box.Select(from, old.Length - back - from);
        box.SelectedText = text[from..(text.Length - back)];
    }
}
