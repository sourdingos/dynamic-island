using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>How a letter looks. (Hidden: a spoiler, read once it is clicked.)</summary>
[Flags]
public enum Looks : byte { Plain = 0, Bold = 1, Italic = 2, Under = 4, Struck = 8, Mono = 16, Hidden = 32 }

/// <summary>
/// Own: a text and how its letters look, as a messenger has it. The text itself stays plain: it is searched, copied and shown anywhere as
/// it is. The looks are kept beside it in a few words, "b0+5 i7+3 a12+4=https://…": which look, from which letter, how many. Lines end
/// in "\n". Never changed: every change makes a new one. Pure.
/// </summary>
public sealed partial class RichText
{
    private static readonly (char Letter, Looks Look)[] Letters = [('b', Looks.Bold), ('i', Looks.Italic), ('u', Looks.Under), ('s', Looks.Struck), ('m', Looks.Mono), ('h', Looks.Hidden)];
    public static readonly RichText Empty = new("", [], null);

    public string Text { get; }
    private readonly Looks[] _looks;
    private readonly string?[]? _links;
    private string? _format;

    private RichText(string text, Looks[] looks, string?[]? links) => (Text, _looks, _links) = (text, looks, links);

    public int Length => Text.Length;

    [GeneratedRegex(@"^([a-z])(\d{1,9})\+(\d{1,9})(?:=(\S+))?$")] private static partial Regex One();

    /// <summary>As it was kept. What isn't understood in the looks, or lies outside the text, is left out.</summary>
    public static RichText Of(string? text, string? format = null)
    {
        text ??= "";
        var looks = new Looks[text.Length];
        string?[]? links = null;
        foreach (var word in (format ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (One().Match(word) is not { Success: true } m) continue;
            int from = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), to = Math.Min(text.Length, from + int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
            if (m.Groups[1].Value == "a")
            {
                if (Address(m.Groups[4].Value) is not { } url) continue;
                links ??= new string?[text.Length];
                for (int i = from; i < to; i++) links[i] = url;
            }
            else if (Letters.FirstOrDefault(l => l.Letter == m.Groups[1].Value[0]).Look is var look && look != Looks.Plain)
                for (int i = from; i < to; i++) looks[i] |= look;
        }
        if (!text.Contains('\r')) return new(text, looks, links);
        var sb = new StringBuilder(text.Length);
        var kept = new List<int>(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') continue;
            sb.Append(text[i] == '\r' ? '\n' : text[i]);
            kept.Add(i);
        }
        return new(sb.ToString(), kept.Select(i => looks[i]).ToArray(), links == null ? null : kept.Select(i => links[i]).ToArray());
    }

    /// <summary>What is kept beside the text ("": it is plain).</summary>
    public string Format => _format ??= Written();

    private string Written()
    {
        var sb = new StringBuilder();
        void One(char letter, int from, int to, string url = "")
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(letter).Append(from.ToString(CultureInfo.InvariantCulture)).Append('+').Append((to - from).ToString(CultureInfo.InvariantCulture));
            if (url.Length > 0) sb.Append('=').Append(url);
        }
        foreach (var (letter, look) in Letters)
            for (int i = 0; i < Length; i++)
            {
                if ((_looks[i] & look) == 0) continue;
                int from = i;
                while (i < Length && (_looks[i] & look) != 0) i++;
                One(letter, from, i);
            }
        for (int i = 0; _links != null && i < Length; i++)
        {
            if (_links[i] is not { } url) continue;
            int from = i;
            while (i + 1 < Length && _links[i + 1] == url) i++;
            One('a', from, i + 1, url);
        }
        return sb.ToString();
    }

    public Looks LookAt(int i) => i >= 0 && i < Length ? _looks[i] : Looks.Plain;
    public string? LinkAt(int i) => _links != null && i >= 0 && i < Length ? _links[i] : null;

    public bool Same(RichText other) => ReferenceEquals(this, other) || Text == other.Text && Format == other.Format;

    /// <summary>An address as it can be opened ("site.ru" → "https://site.ru"); null: it is none that may be.</summary>
    public static string? Address(string typed)
    {
        typed = typed.Trim().Replace(" ", "%20");
        if (typed.Length == 0 || typed.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))) return null;
        if (!typed.Contains("://")) typed = "https://" + typed;
        return SafeShell.IsWebUrl(typed, out var u) && (u!.Host.Contains('.') || u.IsLoopback) ? typed : null;   // what is no page of the web is never opened
    }

    // ================================================================ parts of it

    public RichText Slice(int start, int length)
    {
        start = Math.Clamp(start, 0, Length);
        length = Math.Clamp(length, 0, Length - start);
        return length == Length ? this : new(Text.Substring(start, length), _looks[start..(start + length)], _links?[start..(start + length)]);
    }

    /// <summary>Its lines, without their ends.</summary>
    public RichText[] Lines()
    {
        var all = new List<RichText>();
        int at = 0;
        while (true)
        {
            int end = Text.IndexOf('\n', at);
            all.Add(Slice(at, (end < 0 ? Length : end) - at));
            if (end < 0) return [.. all];
            at = end + 1;
        }
    }

    public static RichText Join(IEnumerable<RichText> lines)
    {
        var b = new Builder();
        bool first = true;
        foreach (var l in lines) { if (!first) b.Add("\n"); first = false; b.Add(l); }
        return b.Made();
    }

    /// <summary>Pieces that look the same throughout.</summary>
    public IEnumerable<(int Start, int Length, Looks Look, string? Link)> Runs(int start = 0, int length = int.MaxValue)
    {
        int end = (int)Math.Min(Length, (long)start + length);
        for (int i = start; i < end;)
        {
            int from = i;
            while (i < end && _looks[i] == _looks[from] && LinkAt(i) == LinkAt(from)) i++;
            yield return (from, i - from, _looks[from], LinkAt(from));
        }
    }

    /// <summary>One is put together piece by piece.</summary>
    public sealed class Builder
    {
        private readonly StringBuilder _text = new();
        private readonly List<Looks> _looks = [];
        private readonly List<string?> _links = [];
        private bool _linked;

        public void Add(string text, Looks look = Looks.Plain, string? link = null)
        {
            _text.Append(text);
            for (int i = 0; i < text.Length; i++) { _looks.Add(look); _links.Add(link); }
            _linked |= link != null && text.Length > 0;
        }

        public void Add(RichText t)
        {
            _text.Append(t.Text);
            _looks.AddRange(t._looks);
            _links.AddRange(t._links ?? new string?[t.Length]);
            _linked |= t._links != null;
        }

        public RichText Made() => new(_text.ToString(), [.. _looks], _linked ? [.. _links] : null);
    }

    // ================================================================ changing it

    /// <summary>So many letters from there taken out, others put in their place.</summary>
    public RichText Put(int at, int removed, RichText added)
    {
        at = Math.Clamp(at, 0, Length);
        removed = Math.Clamp(removed, 0, Length - at);
        var b = new Builder();
        b.Add(Slice(0, at)); b.Add(added); b.Add(Slice(at + removed, Length - at - removed));
        return b.Made();
    }

    public RichText Put(int at, int removed, string added) => Put(at, removed, Of(added));

    /// <summary>Do all of these letters have this look? (Spaces have none to see.)</summary>
    public bool Is(int start, int length, Looks look)
    {
        bool any = false;
        for (int i = Math.Max(0, start); i < Math.Min(Length, start + length); i++)
        {
            if (char.IsWhiteSpace(Text[i])) continue;
            if ((_looks[i] & look) == 0) return false;
            any = true;
        }
        return any;
    }

    /// <summary>These letters get this look, or lose it. Line ends and what a line is marked with ("☐ ") have none.</summary>
    public RichText Make(int start, int length, Looks look, bool on)
    {
        var looks = (Looks[])_looks.Clone();
        foreach (int i in Words(start, length)) looks[i] = on ? looks[i] | look : looks[i] & ~look;
        return new(Text, looks, _links);
    }

    public RichText Link(int start, int length, string? url)
    {
        var links = _links == null ? new string?[Length] : (string?[])_links.Clone();
        foreach (int i in Words(start, length)) links[i] = url;
        return new(Text, _looks, links.Any(l => l != null) ? links : null);
    }

    /// <summary>The whole of the link this letter is in; nothing: it is in none.</summary>
    public (int Start, int Length) LinkAround(int at)
    {
        if (LinkAt(at) == null && at > 0) at--;
        if (LinkAt(at) is not { } url) return (at, 0);
        int from = at, to = at;
        while (from > 0 && LinkAt(from - 1) == url) from--;
        while (to < Length && LinkAt(to) == url) to++;
        return (from, to - from);
    }

    /// <summary>These letters are plain again; so are the lines they stand in, if those were headings or quotes.</summary>
    public (RichText Text, int Start, int Length) Bare(int start, int length)
    {
        var looks = (Looks[])_looks.Clone();
        var links = (string?[]?)_links?.Clone();
        for (int i = Math.Max(0, start); i < Math.Min(Length, start + length); i++) { looks[i] = Looks.Plain; if (links != null) links[i] = null; }
        var made = new RichText(Text, looks, links != null && links.Any(l => l != null) ? links : null);
        int at = 0, end = start + length;
        var lines = made.Lines();
        for (int n = 0; n < lines.Length; n++)
        {
            int long_ = lines[n].Length;
            if (at <= end && at + long_ >= start && NoteText.Read(lines[n].Text) is { Kind: NoteText.Kind.Heading or NoteText.Kind.Quote } l)
            {
                int m = l.Mark.Length;
                lines[n] = lines[n].Slice(m, long_ - m);
                if (start > at) start = Math.Max(at, start - m);
                end = Math.Max(start, end - m);
                long_ -= m;
            }
            at += long_ + 1;
        }
        return (Join(lines), start, end - start);
    }

    /// <summary>The places of the letters in there, without line ends and lines' marks.</summary>
    private IEnumerable<int> Words(int start, int length)
    {
        int end = Math.Min(Length, start + length), at = 0;
        foreach (var line in Text.Split('\n'))
        {
            int mark = NoteText.Read(line).Mark.Length;
            for (int i = Math.Max(start, at + mark); i < Math.Min(end, at + line.Length); i++) yield return i;
            at += line.Length + 1;
            if (at >= end) yield break;
        }
    }

    /// <summary>The word this place is in the middle of (nothing: in none).</summary>
    public (int Start, int Length) WordAt(int at, bool edges = false)
    {
        static bool In(char c) => char.IsLetterOrDigit(c) || c is '_';
        bool before = at > 0 && at <= Length && In(Text[at - 1]), after = at >= 0 && at < Length && In(Text[at]);
        if (edges ? !before && !after : !before || !after) return (at, 0);
        int from = at, to = at;
        while (from > 0 && In(Text[from - 1])) from--;
        while (to < Length && In(Text[to])) to++;
        return (from, to - from);
    }

    // ================================================================ older notes, and other programs

    [GeneratedRegex(@"\*\*(?<b>\S(?:.*?\S)??)\*\*|~~(?<s>\S(?:.*?\S)??)~~|(?<![\w*])\*(?<i>[^\s*](?:[^*]*[^\s*])?)\*(?![\w*])|(?:https?://|www\.)[^\s<>""]+")] private static partial Regex OldMarks();

    /// <summary>**bold**, *italic*, ~~struck~~, as they were written before there were looks (and can still be typed): without the signs, looking so.</summary>
    public RichText Modern()
    {
        if (Text.AsSpan().IndexOfAny('*', '~') < 0) return this;
        var now = this;
        for (int pass = 0; pass < 4; pass++)   // one inside another
        {
            bool any = false;
            var lines = now.Lines();
            for (int n = 0; n < lines.Length; n++)
            {
                var line = lines[n];
                var b = new Builder();
                int at = 0;
                foreach (Match m in OldMarks().Matches(line.Text))
                {
                    var (inner, look) = m.Groups["b"].Success ? (m.Groups["b"], Looks.Bold) : m.Groups["s"].Success ? (m.Groups["s"], Looks.Struck) : (m.Groups["i"], Looks.Italic);
                    if (!inner.Success || Enumerable.Range(m.Index, m.Length).Any(i => (line.LookAt(i) & Looks.Mono) != 0)) continue;   // an address; program text
                    b.Add(line.Slice(at, m.Index - at));
                    var said = line.Slice(inner.Index, inner.Length);
                    b.Add(new RichText(said.Text, said._looks.Select(l => l | look).ToArray(), said._links));
                    at = m.Index + m.Length;
                }
                if (at == 0) continue;
                b.Add(line.Slice(at, line.Length - at));
                lines[n] = b.Made();
                any = true;
            }
            if (!any) return now;
            now = Join(lines);
        }
        return now;
    }

    /// <summary>For other programs: the words alone, without the signs of headings and quotes.</summary>
    public string Bare()
    {
        var lines = Modern().Lines().Select(l => NoteText.Read(l.Text) is { Kind: NoteText.Kind.Heading or NoteText.Kind.Quote } r ? r.Text : l.Text);
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>For programs that take it: the same with its looks.</summary>
    public string Html()
    {
        var sb = new StringBuilder();
        foreach (var line in Modern().Lines())
        {
            var read = NoteText.Read(line.Text);
            var (open, close) = read.Kind switch { NoteText.Kind.Heading => ("<h3>", "</h3>"), NoteText.Kind.Quote => ("<blockquote>", "</blockquote>"), _ => ("<div>", "</div>") };
            int from = read.Kind is NoteText.Kind.Heading or NoteText.Kind.Quote ? read.Mark.Length : 0;
            sb.Append(open);
            if (line.Length == from) sb.Append("<br>");
            foreach (var (start, length, look, link) in line.Runs(from))
            {
                var tags = new List<string>();
                if (link != null) sb.Append($"<a href=\"{WebUtility.HtmlEncode(link)}\">");
                foreach (var (l, tag) in new[] { (Looks.Bold, "b"), (Looks.Italic, "i"), (Looks.Under, "u"), (Looks.Struck, "s"), (Looks.Mono, "code") }) if ((look & l) != 0) { sb.Append('<').Append(tag).Append('>'); tags.Insert(0, tag); }
                sb.Append(WebUtility.HtmlEncode(line.Text.Substring(start, length)));
                foreach (var tag in tags) sb.Append("</").Append(tag).Append('>');
                if (link != null) sb.Append("</a>");
            }
            sb.Append(close);
        }
        return sb.ToString();
    }

    /// <summary>Html as Windows' clipboard wants it: with the places, in bytes, where it begins and ends.</summary>
    public static string ForClipboard(string html)
    {
        const string head = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        const string before = "<html><body><!--StartFragment-->", after = "<!--EndFragment--></body></html>";
        int at = string.Format(CultureInfo.InvariantCulture, head, 0, 0, 0, 0).Length, from = at + before.Length, to = from + Encoding.UTF8.GetByteCount(html);
        return string.Format(CultureInfo.InvariantCulture, head, at, to + after.Length, from, to) + before + html + after;
    }
}
