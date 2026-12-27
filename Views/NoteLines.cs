using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a note as it is read: its lines with their boxes (a click ticks one off right here), lists, headings, quotes, words with their
/// looks (<see cref="RichInlines"/>), days as small labels. Built anew for another text; what the text can hold is <see cref="NoteText"/>'s.
/// </summary>
public sealed class NoteLines : StackPanel
{
    /// <summary>The box of this line was clicked.</summary>
    public event Action<int>? Ticked;
    /// <summary>A day in the text was clicked.</summary>
    public event Action<DateTime>? DayPicked;

    /// <summary>How many lines are left out for being too many.</summary>
    public int Hidden { get; private set; }
    /// <summary>As it is shown it is right till then: a day in it is over, or the next one begins ("сегодня").</summary>
    public DateTime Till { get; private set; } = DateTime.MaxValue;

    /// <param name="most">no more lines than this (0: all)</param>
    public void Show(RichText text, int most = 0)
    {
        Children.Clear();
        Till = DateTime.MaxValue;
        var lines = text.Lines();
        // one too many is shown rather than "one more line"
        int n = most > 0 && lines.Length > most + 1 ? most : lines.Length;
        Hidden = lines.Length - n;
        for (int i = 0; i < n; i++) Children.Add(Line(lines[i], i));
    }

    private FrameworkElement Line(RichText whole, int index)
    {
        var line = NoteText.Read(whole.Text);
        if (line.Text.Length == 0 && line.Kind == NoteText.Kind.Text) return new Border { Height = 8 };
        var words = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = line.Kind == NoteText.Kind.Heading ? 15 : 13, LineHeight = line.Kind == NoteText.Kind.Heading ? double.NaN : 18 };
        if (line.Kind == NoteText.Kind.Heading) { words.FontWeight = FontWeights.SemiBold; words.Margin = new Thickness(0, 2, 0, 2); }
        words.SetResourceReference(TextBlock.ForegroundProperty, line.Kind == NoteText.Kind.Done ? "Fg3" : "Fg");
        bool done = line.Kind == NoteText.Kind.Done;
        foreach (var s in NoteText.Spans(whole.Slice(line.Mark.Length, line.Text.Length))) words.Inlines.Add(s.When is { } when ? Day(when, s.Timed, done) : RichInlines.Piece(s, done));
        if (line.Kind == NoteText.Kind.Quote)
        {
            var said = new Border { Child = words, BorderThickness = new Thickness(2.5, 0, 0, 0), Padding = new Thickness(9, 0, 0, 0), Margin = new Thickness(1, 0, 0, 0) };
            said.SetResourceReference(Border.BorderBrushProperty, "Accent");
            return said;
        }
        if (!line.IsItem) return words;

        double indent = Math.Min(3, line.Mark.TakeWhile(char.IsWhiteSpace).Count() / 2) * 16;
        var row = new DockPanel { Margin = new Thickness(indent, 0, 0, 1) };
        FrameworkElement mark;
        if (line.Kind is NoteText.Kind.Todo or NoteText.Kind.Done) mark = Box(done, index, NoteText.Plain(line.Text));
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
        hit.MouseLeftButtonDown += (_, e) => e.Handled = true;   // (pressed elsewhere, the note opens to be written in)
        hit.MouseLeftButtonUp += (_, e) => { e.Handled = true; Ticked?.Invoke(index); };
        return hit;
    }

    /// <summary>"чт, 24 дек., 18:30": red once it is over and the line isn't done, the accent's colour today.</summary>
    private InlineUIContainer Day(DateTime when, bool timed, bool done)
    {
        bool over = timed ? when < DateTime.Now : when < DateTime.Today, today = when.Date == DateTime.Today;
        var next = timed && today && !over ? when : DateTime.Today.AddDays(1);
        if (next < Till) Till = next;
        var text = new TextBlock { Text = DayWords(when, timed), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, done ? "Fg3" : over ? "Danger" : today ? "Accent" : "Fg2");
        var plate = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 0, 6, 1), Margin = new Thickness(1, 0, 1, 0), Child = text, Cursor = over ? null : Cursors.Hand };
        plate.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        if (!over)
        {
            plate.ToolTip = L.T("Напомнить в этот день");
            plate.MouseLeftButtonDown += (_, e) => e.Handled = true;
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
