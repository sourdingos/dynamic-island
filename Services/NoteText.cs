using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>
/// Own: what a note's plain text can hold: lines to tick off ("☐ хлеб", "☑ молоко"), lists ("• …", "1. …"), headings ("# …"),
/// **bold**, *italic*, ~~struck~~, links, days and times ("24.12.2026 18:30"). It stays text: a note can be copied anywhere and
/// read there, and older notes are what they were. Pure: positions in the text go in, a new text and a new position come out.
/// </summary>
public static partial class NoteText
{
    public const char Open = '☐', Done = '☑', Dot = '•';

    public enum Kind { Text, Todo, Done, Bullet, Number, Heading }

    /// <summary>A line taken apart: its mark as it is written (with what is before and after it) and the rest.</summary>
    public readonly record struct Line(Kind Kind, string Mark, string Text)
    {
        public bool IsItem => Kind is Kind.Todo or Kind.Done or Kind.Bullet or Kind.Number;
    }

    /// <summary>A piece of a line that looks the same throughout.</summary>
    public readonly record struct Span(string Text, bool Bold = false, bool Italic = false, bool Struck = false, string? Link = null, DateTime? When = null, bool Timed = false);

    [GeneratedRegex(@"^(\s*)(☐|☑|•|\d{1,3}[.)]|#{1,3})(?:[ \t]+(.*))?$")] private static partial Regex Marked();
    [GeneratedRegex(@"\*\*(?<b>\S(?:.*?\S)?)\*\*|~~(?<s>\S(?:.*?\S)?)~~|(?<![\w*])\*(?<i>[^\s*](?:[^*]*[^\s*])?)\*(?![\w*])|(?<l>(?:https?://|www\.)[^\s<>""]+)|(?<![\d.])(?<d>\d{1,2}\.\d{1,2}\.\d{4}(?:,?[ ]+\d{1,2}:\d{2})?|\d{1,2}\.\d{1,2},?[ ]+\d{1,2}:\d{2})(?![\d:]|\.\d)")]
    private static partial Regex Pieces();

    public static Line Read(string line)
    {
        var m = Marked().Match(line);
        if (!m.Success) return new(Kind.Text, "", line);
        var text = m.Groups[3].Value;
        return new(m.Groups[2].Value[0] switch { Open => Kind.Todo, Done => Kind.Done, Dot => Kind.Bullet, '#' => Kind.Heading, _ => Kind.Number }, line[..^text.Length], text);
    }

    public static string[] Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    /// <summary>How many of its lines to tick off are ticked, and how many there are.</summary>
    public static (int Done, int All) Progress(string text)
    {
        int done = 0, all = 0;
        foreach (var line in Lines(text))
            if (Read(line).Kind is var k and (Kind.Todo or Kind.Done)) { all++; if (k == Kind.Done) done++; }
        return (done, all);
    }

    /// <summary>A line as words alone, for a title or a notice.</summary>
    public static string Plain(string line)
    {
        var sb = new StringBuilder();
        foreach (var s in Spans(Read(line).Text)) sb.Append(s.Text);
        return sb.ToString().Trim();
    }

    // ---------------------------------------------------------------- how it looks

    public static List<Span> Spans(string text)
    {
        var all = new List<Span>();
        int at = 0;
        foreach (Match m in Pieces().Matches(text))
        {
            Span? piece = null;
            int length = m.Length;
            if (m.Groups["b"] is { Success: true } b) piece = new(b.Value, Bold: true);
            else if (m.Groups["s"] is { Success: true } s) piece = new(s.Value, Struck: true);
            else if (m.Groups["i"] is { Success: true } i) piece = new(i.Value, Italic: true);
            else if (m.Groups["l"] is { Success: true } l)
            {
                var url = l.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '»', '"', '\'');
                length = url.Length;
                piece = new(url, Link: url.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + url : url);
            }
            else if (m.Groups["d"] is { Success: true } d && Day(d.Value) is { } day) piece = new(d.Value, When: day.At, Timed: day.Timed);
            if (piece is not { } p) continue;   // 45.13.2026 is no day: it stays what it was
            if (m.Index > at) all.Add(new(text[at..m.Index]));
            all.Add(p);
            at = m.Index + length;
        }
        if (at < text.Length) all.Add(new(text[at..]));
        return all;
    }

    private static (DateTime At, bool Timed)? Day(string s)
    {
        var n = Regex.Matches(s, @"\d+").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
        bool year = n.Length is 3 or 5, timed = n.Length >= 4;
        int y = year ? n[2] : DateTime.Today.Year, h = timed ? n[^2] : 0, min = timed ? n[^1] : 0;
        if (n[1] is < 1 or > 12 || y is < 1900 or > 2999 || n[0] < 1 || n[0] > DateTime.DaysInMonth(y, n[1]) || h > 23 || min > 59) return null;
        return (new DateTime(y, n[1], n[0], h, min, 0), timed);
    }

    /// <summary>A day (and its time) as it is written into a note, so that it is found there again.</summary>
    public static string DayText(DateTime when, bool timed) => when.ToString(timed ? "dd.MM.yyyy HH:mm" : "dd.MM.yyyy", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- changing it

    /// <summary>The line with this number (from 0) ticked, or no longer.</summary>
    public static string Tick(string text, int line)
    {
        int at = 0;
        for (int i = 0; i < line; i++) { at = text.IndexOf('\n', at) + 1; if (at == 0) return text; }
        return TickAt(text, at) ?? text;
    }

    /// <summary>The box this position is on, or whose line it is on, ticked or no longer; null: there is none.</summary>
    public static string? TickAt(string text, int at)
    {
        var (start, end) = LineAt(text, at);
        int box = text.AsSpan(start, end - start).IndexOfAny(Open, Done);
        if (box < 0 || Read(text[start..end]).Kind is not (Kind.Todo or Kind.Done)) return null;
        box += start;
        return text[..box] + (text[box] == Open ? Done : Open) + text[(box + 1)..];
    }

    /// <summary>From where to where the line at this position goes, without its line break.</summary>
    private static (int Start, int End) LineAt(string text, int at)
    {
        at = Math.Clamp(at, 0, text.Length);
        int start = at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1, end = text.IndexOf('\n', at);
        if (end < 0) end = text.Length;
        if (end > start && text[end - 1] == '\r') end--;
        return (start, Math.Max(start, end));
    }

    /// <summary>Enter in a list: the next line gets the same mark; in an empty item, the list ends. Null: an ordinary line, an ordinary Enter.</summary>
    public static (string Text, int At)? Enter(string text, int at)
    {
        var (start, end) = LineAt(text, at);
        var line = Read(text[start..end]);
        if (!line.IsItem || at < start + line.Mark.Length) return null;
        if (line.Text.Trim().Length == 0) return (text[..start] + text[end..], start);
        var mark = line.Kind switch
        {
            Kind.Done => line.Mark.Replace(Done, Open),
            Kind.Number => Regex.Replace(line.Mark, @"\d+", m => (int.Parse(m.Value, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture)),
            _ => line.Mark,
        };
        if (!mark.EndsWith(' ')) mark += " ";
        string added = Environment.NewLine + mark;
        return (text[..at] + added + text[at..], at + added.Length);
    }

    /// <summary>A space has just been typed at this position: "[] ", "- [x] " become a box, "- " and "* " a list's dot. Null: nothing to change.</summary>
    public static (string Text, int At)? Typed(string text, int at)
    {
        var (start, _) = LineAt(text, at);
        var before = text[start..at];
        var m = Regex.Match(before, @"^(\s*)(?:(?:[-*] )?\[([ xхXХ]?)\]|([-*])) $");
        if (!m.Success) return null;
        var mark = m.Groups[1].Value + (m.Groups[3].Success ? Dot : m.Groups[2].Value.Trim().Length > 0 ? Done : Open) + " ";
        return (text[..start] + mark + text[at..], start + mark.Length);
    }

    /// <summary>The lines the selection touches become items of this kind; they are all of it already: ordinary lines again.</summary>
    public static (string Text, int Start, int Length) Mark(string text, int start, int length, Kind kind)
    {
        int from = LineAt(text, start).Start, to = LineAt(text, start + length).End;
        var nl = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = Lines(text[from..to]);
        bool Is(Line l) => l.Kind == kind || kind == Kind.Todo && l.Kind == Kind.Done;
        bool off = lines.All(l => l.Trim().Length == 0 || Is(Read(l))) && lines.Any(l => l.Trim().Length > 0);
        int n = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0 && lines.Length > 1) continue;
            var l = Read(lines[i]);
            if (!off && Is(l)) { n++; continue; }
            var words = l.Kind == Kind.Text ? l.Text.TrimStart() : l.Text;
            lines[i] = off ? words : kind switch { Kind.Todo => $"{Open} ", Kind.Done => $"{Done} ", Kind.Bullet => $"{Dot} ", Kind.Number => $"{++n}. ", Kind.Heading => "# ", _ => "" } + words;
        }
        var made = string.Join(nl, lines);
        // one line: the caret stays where it was among its words; several: all of them stay chosen
        var result = text[..from] + made + text[to..];
        if (lines.Length > 1) return (result, from, made.Length);
        int caret = Math.Clamp(start + length + made.Length - (to - from), from, from + made.Length);
        return (result, caret, 0);
    }

    /// <summary>What is chosen (or the word there) put between these marks, or taken out of them.</summary>
    public static (string Text, int Start, int Length) Wrap(string text, int start, int length, string mark)
    {
        if (length == 0)
        {
            while (start > 0 && char.IsLetterOrDigit(text[start - 1])) { start--; length++; }
            while (start + length < text.Length && char.IsLetterOrDigit(text[start + length])) length++;
        }
        while (length > 0 && char.IsWhiteSpace(text[start])) { start++; length--; }
        while (length > 0 && char.IsWhiteSpace(text[start + length - 1])) length--;
        int m = mark.Length;
        if (length >= 2 * m && text.AsSpan(start, m).SequenceEqual(mark) && text.AsSpan(start + length - m, m).SequenceEqual(mark))
            return (text[..start] + text[(start + m)..(start + length - m)] + text[(start + length)..], start, length - 2 * m);
        if (start >= m && start + length + m <= text.Length && text.AsSpan(start - m, m).SequenceEqual(mark) && text.AsSpan(start + length, m).SequenceEqual(mark))
            return (text[..(start - m)] + text[start..(start + length)] + text[(start + length + m)..], start - m, length);
        return (text[..start] + mark + text[start..(start + length)] + mark + text[(start + length)..], start + m, length);
    }

    /// <summary>The same without the lines that are ticked off.</summary>
    public static string WithoutDone(string text) => string.Join(text.Contains("\r\n") ? "\r\n" : "\n", Lines(text).Where(l => Read(l).Kind != Kind.Done));

    /// <summary>Written in where the caret is, with a space between it and the words around.</summary>
    public static (string Text, int At) Insert(string text, int at, string what)
    {
        at = Math.Clamp(at, 0, text.Length);
        if (at > 0 && !char.IsWhiteSpace(text[at - 1])) what = " " + what;
        what += at < text.Length && char.IsWhiteSpace(text[at]) ? "" : " ";
        return (text[..at] + what + text[at..], at + what.Length);
    }
}
