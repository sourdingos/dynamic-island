using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>
/// Own: what a note's plain text can hold: lines to tick off ("☐ хлеб", "☑ молоко"), lists ("• …", "1. …"), headings ("# …"), quotes
/// ("> …"), links, days and times ("24.12.2026 18:30"). It stays text: a note can be copied anywhere and read there, and older notes are
/// what they were (**bold** and the like in them: <see cref="RichText.Modern"/>). How its letters look is <see cref="RichText"/>'s.
/// Pure: a text and positions in it go in, a new text and a new position come out.
/// </summary>
public static partial class NoteText
{
    public const char Open = '☐', Done = '☑', Dot = '•';

    public enum Kind { Text, Todo, Done, Bullet, Number, Heading, Quote }

    /// <summary>A line taken apart: its mark as it is written (with what is before and after it) and the rest.</summary>
    public readonly record struct Line(Kind Kind, string Mark, string Text)
    {
        public bool IsItem => Kind is Kind.Todo or Kind.Done or Kind.Bullet or Kind.Number;
    }

    /// <summary>A piece of a line that looks the same throughout.</summary>
    public readonly record struct Span(string Text, Looks Look = Looks.Plain, string? Link = null, DateTime? When = null, bool Timed = false);

    [GeneratedRegex(@"^(\s*)(☐|☑|•|\d{1,3}[.)]|#{1,3}|>)(?:[ \t]+(.*))?$")] private static partial Regex Marked();
    [GeneratedRegex(@"(?<l>(?:https?://|www\.)[^\s<>""]+)|(?<![\d.])(?<d>\d{1,2}\.\d{1,2}\.\d{4}(?:,?[ ]+\d{1,2}:\d{2})?|\d{1,2}\.\d{1,2},?[ ]+\d{1,2}:\d{2})(?![\d:]|\.\d)")]
    private static partial Regex Pieces();

    public static Line Read(string line)
    {
        var m = Marked().Match(line);
        if (!m.Success) return new(Kind.Text, "", line);
        var text = m.Groups[3].Value;
        return new(m.Groups[2].Value[0] switch { Open => Kind.Todo, Done => Kind.Done, Dot => Kind.Bullet, '#' => Kind.Heading, '>' => Kind.Quote, _ => Kind.Number }, line[..^text.Length], text);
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
    public static string Plain(string line) => RichText.Of(Read(line).Text).Modern().Text.Trim();

    // ---------------------------------------------------------------- how it looks

    /// <summary>A line (without its mark) in pieces: what looks alike, links, days.</summary>
    public static List<Span> Spans(RichText line)
    {
        line = line.Modern();
        var all = new List<Span>();
        int at = 0;
        void Words(int from, int to, string? link = null)
        {
            foreach (var (start, length, look, own) in line.Runs(from, to - from)) all.Add(new(line.Text.Substring(start, length), look, own ?? link));
        }
        foreach (Match m in Pieces().Matches(line.Text))
        {
            if (m.Index < at || Enumerable.Range(m.Index, m.Length).Any(i => (line.LookAt(i) & Looks.Mono) != 0 || line.LinkAt(i) != null)) continue;   // program text; a link of its own
            if (m.Groups["l"] is { Success: true } l)
            {
                var url = l.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '»', '"', '\'');
                Words(at, m.Index);
                Words(m.Index, at = m.Index + url.Length, url.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + url : url);
            }
            else if (Day(m.Value) is { } day)   // 45.13.2026 is no day: it stays what it was
            {
                Words(at, m.Index);
                all.Add(new(m.Value, line.LookAt(m.Index), When: day.At, Timed: day.Timed));
                at = m.Index + m.Length;
            }
        }
        Words(at, line.Length);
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

    /// <summary>The line with this number (from 0) ticked, or no longer. (As many letters as before: the looks beside them stay right.)</summary>
    public static string Tick(string text, int line)
    {
        int at = 0;
        for (int i = 0; i < line; i++) { at = text.IndexOf('\n', at) + 1; if (at == 0) return text; }
        return BoxAt(text, at) is { } box ? text[..box] + (text[box] == Open ? Done : Open) + text[(box + 1)..] : text;
    }

    /// <summary>Where the box of the line at this position is; null: it has none.</summary>
    public static int? BoxAt(string text, int at)
    {
        var (start, end) = LineAt(text, at);
        int box = text.AsSpan(start, end - start).IndexOfAny(Open, Done);
        return box >= 0 && Read(text[start..end]).Kind is Kind.Todo or Kind.Done ? start + box : null;
    }

    /// <summary>From where to where the line at this position goes, without its line break.</summary>
    public static (int Start, int End) LineAt(string text, int at)
    {
        at = Math.Clamp(at, 0, text.Length);
        int start = at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1, end = text.IndexOf('\n', at);
        if (end < 0) end = text.Length;
        if (end > start && text[end - 1] == '\r') end--;
        return (start, Math.Max(start, end));
    }

    /// <summary>Enter: a new line; in a list and a quote it goes on, in an empty item it ends; after a heading come ordinary words.</summary>
    public static (RichText Text, int At) Enter(RichText t, int start, int length = 0)
    {
        if (length > 0) t = t.Put(start, length, "");
        var (from, to) = LineAt(t.Text, start);
        var line = Read(t.Text[from..to]);
        bool on = (line.IsItem || line.Kind == Kind.Quote) && start >= from + line.Mark.Length;
        if (on && line.Text.Trim().Length == 0) return (t.Put(from, to - from, ""), from);   // an empty one: the list is over
        var mark = !on ? line.Kind == Kind.Heading && start >= from + line.Mark.Length && start < to ? line.Mark : "" : line.Kind switch
        {
            Kind.Done => line.Mark.Replace(Done, Open),   // the next one is still to do
            Kind.Number => Regex.Replace(line.Mark, @"\d+", m => (int.Parse(m.Value, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture)),
            _ => line.Mark,
        };
        if (mark.Length > 0 && !mark.EndsWith(' ')) mark += " ";
        return (t.Put(start, 0, "\n" + mark), start + 1 + mark.Length);
    }

    /// <summary>A space has just been typed at this position: "[] ", "- [x] " become a box, "- " and "* " a list's dot, "# " and "> " are signs too. Null: nothing to change.</summary>
    public static (RichText Text, int At)? Typed(RichText t, int at)
    {
        var (start, _) = LineAt(t.Text, at);
        var m = Regex.Match(t.Text[start..at], @"^(\s*)(?:(?:[-*] )?\[([ xхXХ]?)\]|([-*])|(#|>)) $");
        if (!m.Success) return null;
        var mark = m.Groups[1].Value + (m.Groups[4].Success ? m.Groups[4].Value : (m.Groups[3].Success ? Dot : m.Groups[2].Value.Trim().Length > 0 ? Done : Open).ToString()) + " ";
        return (t.Put(start, at - start, mark), start + mark.Length);
    }

    /// <summary>The lines the selection touches become items of this kind; they are all of it already: ordinary lines again.</summary>
    public static (RichText Text, int Start, int Length) Mark(RichText t, int start, int length, Kind kind)
    {
        int from = LineAt(t.Text, start).Start, to = LineAt(t.Text, start + length).End;
        var lines = t.Slice(from, to - from).Lines();
        bool Is(Line l) => l.Kind == kind || kind == Kind.Todo && l.Kind == Kind.Done;
        bool off = lines.All(l => l.Text.Trim().Length == 0 || Is(Read(l.Text))) && lines.Any(l => l.Text.Trim().Length > 0);
        int n = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Text.Trim().Length == 0 && lines.Length > 1) continue;
            var l = Read(lines[i].Text);
            if (!off && Is(l)) { n++; continue; }
            int cut = l.Kind == Kind.Text ? l.Text.Length - l.Text.TrimStart().Length : l.Mark.Length;
            lines[i] = lines[i].Put(0, cut, off ? "" : kind switch { Kind.Todo => $"{Open} ", Kind.Done => $"{Done} ", Kind.Bullet => $"{Dot} ", Kind.Number => $"{++n}. ", Kind.Heading => "# ", Kind.Quote => "> ", _ => "" });
        }
        var made = RichText.Join(lines);
        // one line: the caret stays where it was among its words; several: all of them stay chosen
        var result = t.Put(from, to - from, made);
        if (lines.Length > 1) return (result, from, made.Length);
        int by = made.Length - (to - from), first = Math.Clamp(start + by, from, from + made.Length);
        return (result, first, Math.Clamp(start + length + by, first, from + made.Length) - first);
    }

    /// <summary>As it is kept: without empty lines and items at its beginning and end, and spaces behind the last word.</summary>
    public static RichText Trimmed(RichText t)
    {
        var lines = t.Lines();
        bool Said(RichText l) => Read(l.Text).Text.Trim().Length > 0;
        int first = Array.FindIndex(lines, Said), last = Array.FindLastIndex(lines, Said);
        if (first < 0) return RichText.Empty;
        lines[last] = lines[last].Slice(0, lines[last].Text.TrimEnd().Length);
        return RichText.Join(lines[first..(last + 1)]);
    }

    /// <summary>The same without the lines that are ticked off.</summary>
    public static RichText WithoutDone(RichText t) => RichText.Join(t.Lines().Where(l => Read(l.Text).Kind != Kind.Done));

    /// <summary>Written in where the caret is, with a space between it and the words around.</summary>
    public static (RichText Text, int At) Insert(RichText t, int at, string what)
    {
        at = Math.Clamp(at, 0, t.Length);
        if (at > 0 && !char.IsWhiteSpace(t.Text[at - 1])) what = " " + what;
        what += at < t.Length && char.IsWhiteSpace(t.Text[at]) ? "" : " ";
        return (t.Put(at, 0, what), at + what.Length);
    }
}
