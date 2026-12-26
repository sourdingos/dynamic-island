using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a line with its looks as it is read: a link opens, a spoiler is covered until it is clicked, program text is copied by a click.
/// (Where it is written: <see cref="FormatBox"/>.)
/// </summary>
public static class RichInlines
{
    /// <param name="accent">the brush of links, <paramref name="cover"/>: of what lies over a spoiler (names of resources)</param>
    public static void Fill(TextBlock into, RichText line, bool struck = false, string accent = "Accent", string cover = "Fg3")
    {
        into.Inlines.Clear();
        foreach (var s in NoteText.Spans(line)) into.Inlines.Add(Piece(s, struck, accent, cover));
    }

    public static Inline Piece(NoteText.Span s, bool struck = false, string accent = "Accent", string cover = "Fg3")
    {
        Inline piece = new Run(s.Text);
        if ((s.Look & Looks.Bold) != 0) piece.FontWeight = FontWeights.Bold;
        if ((s.Look & Looks.Italic) != 0) piece.FontStyle = FontStyles.Italic;
        if ((s.Look & Looks.Mono) != 0) piece.FontFamily = FormatBox.MonoFace;
        bool under = (s.Look & Looks.Under) != 0, line = struck || (s.Look & Looks.Struck) != 0;
        if (under || line)
        {
            var lines = new TextDecorationCollection();
            if (under) lines.Add(TextDecorations.Underline);
            if (line) lines.Add(TextDecorations.Strikethrough);
            piece.TextDecorations = lines;
        }
        if ((s.Look & Looks.Hidden) != 0) { Cover(piece, cover, s.Link, accent); return piece; }
        if (s.Link is { } link)
        {
            var a = new Hyperlink(piece) { TextDecorations = piece.TextDecorations, Cursor = Cursors.Hand, ToolTip = link, Focusable = false };
            a.SetResourceReference(TextElement.ForegroundProperty, accent);
            a.PreviewMouseLeftButtonDown += (_, e) => e.Handled = true;
            a.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = true; SafeShell.OpenUrl(link); };
            return a;
        }
        if ((s.Look & Looks.Mono) != 0)
        {
            piece.Cursor = Cursors.Hand;
            piece.ToolTip = L.T("Нажмите, чтобы скопировать");
            piece.MouseLeftButtonDown += (_, e) => e.Handled = true;
            piece.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (!FormatBox.Copy(RichText.Of(s.Text))) return;
                piece.SetResourceReference(TextElement.ForegroundProperty, accent);   // a wink: it is done
                var back = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                back.Tick += (_, _) => { back.Stop(); piece.ClearValue(TextElement.ForegroundProperty); };
                back.Start();
            };
        }
        return piece;
    }

    /// <summary>A spoiler: words under a plate of their own size; a click takes it off (and once more a link there opens).</summary>
    private static void Cover(Inline piece, string cover, string? link, string accent)
    {
        piece.SetResourceReference(TextElement.BackgroundProperty, cover);
        piece.Foreground = Brushes.Transparent;
        piece.Cursor = Cursors.Hand;
        piece.ToolTip = L.T("Скрытый текст: нажмите, чтобы прочитать");
        bool open = false;
        piece.MouseLeftButtonDown += (_, e) => e.Handled = true;
        piece.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (open) { if (link != null) SafeShell.OpenUrl(link); return; }
            open = true;
            piece.ClearValue(TextElement.BackgroundProperty);
            if (link != null) piece.SetResourceReference(TextElement.ForegroundProperty, accent); else { piece.ClearValue(TextElement.ForegroundProperty); piece.Cursor = null; }
            piece.ToolTip = link;
        };
    }
}
