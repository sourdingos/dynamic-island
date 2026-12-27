using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>Own: a word to be learnt, or a phrase, with how well it is known.</summary>
public sealed class StudyWord
{
    private string _term = "", _meaning = "";
    private StudyFacts? _facts;

    /// <summary>"queue", "slow down", "the underground (брит) / the subway (амер.)", "arise - arose - arisen".</summary>
    public string Term { get => _term; set { _term = value ?? ""; _facts = null; } }
    /// <summary>As the teacher wrote it: "линия, очередь".</summary>
    public string Meaning { get => _meaning; set { _meaning = value ?? ""; _facts = null; } }
    /// <summary>A hint or an example, shown with the question: it tells which of several meanings is asked for.</summary>
    public string Note { get; set; } = "";
    /// <summary>The words that stood together in the list, with no empty line between, have one number: they are learnt together (<see cref="StudyPlan.Portions"/>).</summary>
    public int Portion { get; set; }

    /// <summary>5: forgotten or only begun … 0: known. It says when the word comes again (<see cref="StudyPlan.When"/>).</summary>
    public int Score { get; set; } = StudyPlan.Forgotten;
    /// <summary>When it was first shown; null: not yet.</summary>
    public DateTime? Begun { get; set; }
    public DateTime? Due { get; set; }
    public DateTime? Last { get; set; }
    public int Right { get; set; }
    public int Wrong { get; set; }

    [JsonIgnore] public bool New => Begun == null;
    /// <summary>Nearly known: it comes no more often than once in three days.</summary>
    [JsonIgnore] public bool Known => Begun != null && Score <= StudyPlan.NearlyKnown;
    [JsonIgnore] public StudyFacts Facts => _facts ??= StudyFacts.Of(this);
}

public sealed class StudyLesson
{
    public string Name { get; set; } = "";
    public List<StudyWord> Words { get; set; } = [];
    /// <summary>Since when its words are asked for; null: not yet.</summary>
    public DateTime? Opened { get; set; }
}

/// <summary>A list or a teacher's programme: lessons one after another.</summary>
public sealed class StudySet
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>A lesson every so many days; 0: the next one once the last is nearly known.</summary>
    public int Pace { get; set; }
    public DateTime Added { get; set; } = DateTime.Now;
    /// <summary>False: laid aside, its words aren't asked for.</summary>
    public bool On { get; set; } = true;
    public List<StudyLesson> Lessons { get; set; } = [];

    [JsonIgnore] public IEnumerable<StudyWord> Words => Lessons.SelectMany(l => l.Words);
}

/// <summary>What is worked out of a word once, to be compared with others.</summary>
/// <param name="Name">The term as it is compared: small letters, no brackets.</param>
/// <param name="Roots">The beginnings of the words of its meanings, without the endings.</param>
/// <param name="Said">The words of the term, articles left out.</param>
public sealed record StudyFacts(string Name, List<string> Meanings, HashSet<string> Roots, HashSet<string> Ways, HashSet<string> Said, char Kind)
{
    private static readonly HashSet<string> Articles = ["a", "an", "the", "to"];

    public static StudyFacts Of(StudyWord w)
    {
        var meanings = StudyWords.Meanings(w.Meaning);
        var name = StudyWords.Norm(w.Term);
        return new(name, meanings, StudyWords.Roots(meanings).ToHashSet(), StudyWords.Ways(w.Term).Select(StudyWords.Norm).ToHashSet(),
            name.Split([' ', '/'], StringSplitOptions.RemoveEmptyEntries).Where(x => !Articles.Contains(x)).ToHashSet(), StudyWords.Kind(w.Term, meanings));
    }
}

/// <summary>What two words have to do with one another: whether one could pass for the answer to the other.</summary>
public static partial class StudyWords
{
    [GeneratedRegex(@"\([^()]*\)|\[[^\[\]]*\]")] private static partial Regex Brackets();
    [GeneratedRegex(@"[«»„“”""'’.!?…]")] private static partial Regex Marks();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"\s[-–—−]\s")] private static partial Regex Dash();

    /// <summary>Small letters, ё as е, without quotes and what stands in brackets.</summary>
    public static string Norm(string s) => Spaces().Replace(Marks().Replace(Brackets().Replace(s, " "), ""), " ").Trim().ToLowerInvariant().Replace('ё', 'е');

    /// <summary>"линия, очередь" is two meanings. A comma inside brackets divides nothing.</summary>
    public static List<string> Meanings(string s) =>
        Brackets().Replace(s, " ").Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries).Select(Norm).Where(x => x.Length > 0).Distinct().ToList();

    /// <summary>The ways to say it: "the underground / the subway / metro" is three, "arise - arose - arisen" is one.</summary>
    public static List<string> Ways(string term) =>
        Brackets().Replace(term, " ").Split('/', StringSplitOptions.RemoveEmptyEntries).Select(t => Spaces().Replace(t, " ").Trim()).Where(t => t.Length > 0).ToList();

    /// <summary>The three forms of an irregular verb ("arise - arose - arisen"), else none.</summary>
    public static string[] Forms(string term) =>
        Dash().IsMatch(term) && Ways(term) is [var one] && Dash().Split(one) is { Length: 3 } f && f.All(x => x.Length > 0 && !x.Contains(' ')) ? f : [];

    /// <summary>The beginnings of its words, without the endings: "пешком" and "идти пешком" have one in common, "вкусный" and "вкусно" too.</summary>
    public static IEnumerable<string> Roots(IEnumerable<string> meanings) =>
        meanings.SelectMany(m => m.Split(' ', '-')).Where(w => w.Length > 3).Select(w => w[..Math.Max(4, w.Length - 3)]);

    /// <summary>
    /// The two can't be in one question: a meaning in common, a word in common, the same word in English or one inside the other ("sit", "sit down"),
    /// or somebody has said "that is right too". It holds both ways: neither can be a wrong answer to the other.
    /// </summary>
    public static bool Clash(StudyWord a, StudyWord b, ISet<string>? alike = null)
    {
        if (ReferenceEquals(a, b)) return true;
        StudyFacts x = a.Facts, y = b.Facts;
        return x.Meanings.Exists(y.Meanings.Contains) || x.Roots.Overlaps(y.Roots) || x.Ways.Overlaps(y.Ways)
            || x.Said.Count > 0 && y.Said.Count > 0 && (x.Said.IsSubsetOf(y.Said) || y.Said.IsSubsetOf(x.Said))
            || alike is { Count: > 0 } && alike.Contains(Pair(a, b));
    }

    /// <summary>The name under which a pair is remembered as alike, whichever comes first.</summary>
    public static string Pair(StudyWord a, StudyWord b)
    {
        string x = a.Facts.Name, y = b.Facts.Name;
        return string.CompareOrdinal(x, y) <= 0 ? x + "|" + y : y + "|" + x;
    }

    /// <summary>They end as verbs do.</summary>
    private static readonly HashSet<string> NotVerbs = ["кровать", "мать", "печать", "память", "сеть", "часть", "гости", "части", "власть", "область", "честь", "смерть", "нефть", "кисть", "треть", "почти", "пять", "девять", "десять", "шесть", "путь", "опять", "суть", "плоть", "грудь", "страсть", "месть", "лесть", "весть"];

    /// <summary>"f" forms of a verb, "p" a phrase, "v" a verb, "a" an adjective, "w" any other word: a wrong answer is to look like the right one.</summary>
    public static char Kind(string term, List<string> meanings)
    {
        if (Forms(term).Length > 0) return 'f';
        var head = meanings.Count > 0 ? meanings[0].Split(' ')[0] : "";
        bool Ends(params string[] with) => Array.Exists(with, e => head.Length > e.Length && head.EndsWith(e, StringComparison.Ordinal));
        if (Ends("ть", "ться", "ти", "тись", "чься") && !Ends("ость", "ости") && !NotVerbs.Contains(head)) return 'v';
        if (Ends("ый", "ий", "ой")) return 'a';
        return Ways(term) is [var way, ..] && way.Split(' ') is { Length: > 1 } said && (said.Length > 2 || said[0].ToLowerInvariant() is not ("the" or "a" or "an" or "to")) ? 'p' : 'w';
    }
}
