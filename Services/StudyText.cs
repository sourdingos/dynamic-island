using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>One line of a pasted list as it was understood.</summary>
/// <param name="Doubt">Why it had better be looked at ("" where all is clear).</param>
public sealed record StudyLine(int Lesson, int Portion, string Term, string Meaning, string Note, StudyDoubt Doubt = StudyDoubt.None)
{
    /// <summary>False: no word came of it.</summary>
    public bool Fits => Term.Length > 0 && Meaning.Length > 0;
}

public enum StudyDoubt { None, NoMeaning, Guessed, Again }

/// <summary>A pasted list or a teacher's whole programme.</summary>
/// <param name="Name">"" where the text doesn't say.</param>
/// <param name="Pace">A lesson every so many days; 0: the next one once the last is nearly known.</param>
public sealed record StudyDraft(string Name, int Pace, List<string> Lessons, List<StudyLine> Lines);

/// <summary>
/// Own: a list of words the way teachers write it in a chat, or the way it comes out of another program: "queue - очередь", with a tab
/// or a dash between, "arise - arose - arisen - возникать" too. A line beginning with # names a lesson, an empty line begins the next portion.
/// </summary>
public static partial class StudyText
{
    [GeneratedRegex(@"^\s*(?:\d{1,3}\s*[.)]\s+|[•·*▪◦–—-]\s+)")] private static partial Regex Mark();
    [GeneratedRegex(@"\s+[-–—−]\s*|\s*[-–—−]\s+")] private static partial Regex Dash();
    [GeneratedRegex(@"\([^()]*\)|\[[^\[\]]*\]")] private static partial Regex Brackets();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^программа\s*:\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex NameLine();
    [GeneratedRegex(@"^темп\s*:\s*(\d{1,2})\b.*$", RegexOptions.IgnoreCase)] private static partial Regex PaceLine();

    private static bool Cyrillic(char c) => c is >= 'А' and <= 'я' or 'Ё' or 'ё';
    private static bool Latin(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '\u00C0' and <= '\u024F';
    private static bool HasCyrillic(string s) => Brackets().Replace(s, "").Any(Cyrillic);
    private static bool HasLatin(string s) => Brackets().Replace(s, "").Any(Latin);

    public static StudyDraft Read(string text)
    {
        var lessons = new List<string>();
        var lines = new List<StudyLine>();
        var seen = new Dictionary<string, int>();
        string name = "";
        int pace = 0, portion = 0;
        bool gap = true;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Replace('\u00A0', ' ').Replace("\u200B", "").Replace("\uFEFF", "").TrimEnd();
            if (line.Trim().Length == 0) { gap = true; continue; }
            var bare = line.Trim();
            if (bare.StartsWith('#'))
            {
                lessons.Add(bare.TrimStart('#', ' ').Trim() is { Length: > 0 } n ? n : "");
                portion = 0;
                gap = true;
                continue;
            }
            if (lines.Count == 0 && !bare.Contains('\t'))
            {
                if (NameLine().Match(bare) is { Success: true } m) { name = m.Groups[1].Value.Trim(); continue; }
                if (PaceLine().Match(bare) is { Success: true } p) { pace = int.Parse(p.Groups[1].Value); continue; }
            }
            if (lessons.Count == 0) lessons.Add("");
            if (gap) { portion++; gap = false; }
            var (term, meaning, note, doubt) = Split(line);
            var read = new StudyLine(lessons.Count - 1, portion - 1, term, meaning, note, doubt);
            if (read.Fits)
            {
                // the same word twice: one card with all its meanings, else each would be a wrong answer to the other
                var key = StudyWords.Norm(term);
                if (seen.TryGetValue(key, out int at))
                {
                    var more = StudyWords.Meanings(meaning).Where(x => !StudyWords.Meanings(lines[at].Meaning).Contains(x)).ToList();
                    lines[at] = lines[at] with { Meaning = more.Count > 0 ? lines[at].Meaning + ", " + string.Join(", ", more) : lines[at].Meaning, Doubt = StudyDoubt.Again };
                    continue;
                }
                seen[key] = lines.Count;
            }
            lines.Add(read);
        }
        return new StudyDraft(name, pace, lessons, lines);
    }

    /// <summary>What stands on either side of the line.</summary>
    private static (string Term, string Meaning, string Note, StudyDoubt Doubt) Split(string line)
    {
        // a tab is never part of a word: whatever dashes there are belong to one of the sides
        if (line.TrimStart().Split('\t', StringSplitOptions.TrimEntries) is { Length: > 1 } cells && cells[0].Length > 0 && cells.Skip(1).FirstOrDefault(c => c.Length > 0) is { } second)
            return Sides(Mark().Replace(cells[0], ""), second, string.Join(" ", cells.Skip(1).Where(c => c.Length > 0).Skip(1)), StudyDoubt.None);
        line = Mark().Replace(line, "").Trim();
        var cuts = Dash().Matches(line).Where(m => m.Index > 0 && m.Index + m.Length < line.Length).Select(m => (m.Index, End: m.Index + m.Length)).ToList();
        if (cuts.Count == 0 && line.IndexOf('=') is > 0 and var eq && eq < line.Length - 1) cuts.Add((eq, eq + 1));
        if (cuts.Count > 0)
        {
            // several dashes: the one where one alphabet ends and the other begins ("arise - arose - arisen - возникать")
            int turn = cuts.FindIndex(c => HasLatin(line[..c.Index]) && !HasCyrillic(line[..c.Index]) && HasCyrillic(line[c.End..]) && !HasLatin(FirstPart(line[c.End..]))
                                           || HasCyrillic(line[..c.Index]) && !HasLatin(line[..c.Index]) && HasLatin(line[c.End..]) && !HasCyrillic(line[c.End..]));
            var (at, end) = cuts[Math.Max(0, turn)];
            return Sides(line[..at], line[end..], "", StudyDoubt.None);
        }
        // no dash at all: where the letters change, if they change once
        int first = -1;
        for (int i = 0; i < line.Length && first < 0; i++) if (Cyrillic(line[i])) first = i;
        if (first > 0 && HasLatin(line[..first]) && !HasLatin(line[first..]) && line[..first].TrimEnd(' ', ':', '-', '–', '—') is { Length: > 0 } head)
            return Sides(head, line[first..], "", StudyDoubt.Guessed);
        return (line, "", "", StudyDoubt.NoMeaning);
    }

    private static string FirstPart(string s) => Dash().Match(s) is { Success: true, Index: > 0 } m ? s[..m.Index] : s;

    /// <summary>The English side comes first, however it was written.</summary>
    private static (string, string, string, StudyDoubt) Sides(string a, string b, string note, StudyDoubt doubt)
    {
        a = Tidy(a);
        b = Tidy(b);
        if (HasCyrillic(a) && !HasLatin(a) && HasLatin(b) && !HasCyrillic(b)) (a, b) = (b, a);
        return a.Length == 0 || b.Length == 0 ? (a.Length > 0 ? a : b, "", note, StudyDoubt.NoMeaning) : (a, b, note, doubt);
    }

    /// <summary>One space where there were many, one before a bracket, no comma left at its end.</summary>
    private static string Tidy(string s) => Spaces().Replace(Regex.Replace(s, @"(?<=\S)(?=[(\[])", " "), " ").Trim().TrimEnd(',', ';', ':', '=').Trim();

    /// <summary>The same list as text again: to be sent to somebody, or changed and pasted anew.</summary>
    public static string Write(StudySet set)
    {
        var text = new System.Text.StringBuilder();
        if (set.Name.Length > 0) text.Append("Программа: ").AppendLine(set.Name);
        if (set.Pace > 0) text.Append("Темп: ").AppendLine(set.Pace.ToString());
        if (text.Length > 0) text.AppendLine();
        foreach (var lesson in set.Lessons)
        {
            if (lesson.Name.Length > 0 || set.Lessons.Count > 1) text.Append("# ").AppendLine(lesson.Name);
            int portion = -1;
            foreach (var w in lesson.Words)
            {
                if (portion >= 0 && w.Portion != portion) text.AppendLine();
                portion = w.Portion;
                // a tab where a dash of its own would mislead
                bool tab = Dash().IsMatch(w.Term) || w.Note.Length > 0;
                text.Append(w.Term).Append(tab ? "\t" : " - ").Append(w.Meaning).AppendLine(w.Note.Length > 0 ? "\t" + w.Note : "");
            }
            text.AppendLine();
        }
        return text.ToString().TrimEnd() + Environment.NewLine;
    }
}
