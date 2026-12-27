namespace DynamicIsland.Services;

/// <summary>A question with several answers, one of them right.</summary>
/// <param name="Back">From Russian into English.</param>
public sealed record StudyChoice(StudyWord Word, bool Back, List<StudyWord> Options)
{
    public string Asked => Back ? Word.Meaning : Word.Term;
    public string Said(StudyWord w) => Back ? w.Term : w.Meaning;
}

/// <summary>A word cut into letters, or a phrase into words, to be put together again.</summary>
/// <param name="Parts">In their order. " " among letters: a gap between two words, which is there from the start.</param>
public sealed record StudyBuild(StudyWord Word, string[] Parts, string[] Tiles, bool Letters);

/// <summary>"queue = остров": is it so?</summary>
public sealed record StudyTruth(StudyWord Word, StudyWord Shown, bool Right);

/// <summary>Own: questions about words, made so that there is one right answer: whatever could pass for it too is never among the others.</summary>
public static class StudyAsk
{
    private static List<T> Mixed<T>(IEnumerable<T> all, Random random)
    {
        var list = all.ToList();
        for (int i = list.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
        return list;
    }

    /// <summary>Wrong answers for a word: like it (a verb to a verb, a phrase to a phrase), from near it, none that would be right, no two alike.</summary>
    public static List<StudyWord> Others(StudyWord word, IReadOnlyList<StudyWord> near, IReadOnlyList<StudyWord> all, int count, ISet<string>? alike, Random random)
    {
        var chosen = new List<StudyWord>();
        char kind = word.Facts.Kind;
        var close = near.ToHashSet();
        foreach (var w in Mixed(near.Concat(all.Where(a => !close.Contains(a))), random).OrderBy(w => w.Facts.Kind == kind ? 0 : 1).ThenBy(w => close.Contains(w) ? 0 : 1))
        {
            if (chosen.Count == count) break;
            if (!StudyWords.Clash(w, word, alike) && !chosen.Exists(c => StudyWords.Clash(c, w, alike))) chosen.Add(w);
        }
        return chosen;
    }

    /// <summary>One right answer among up to four. Null: there is nothing to put beside it yet.</summary>
    public static StudyChoice? Choice(StudyWord word, bool back, IReadOnlyList<StudyWord> near, IReadOnlyList<StudyWord> all, ISet<string>? alike, Random random)
    {
        var others = Others(word, near, all, 3, alike, random);
        return others.Count == 0 ? null : new StudyChoice(word, back, Mixed(others.Append(word), random));
    }

    /// <summary>Words of which each has one partner only: <paramref name="first"/> among them if they can be found.</summary>
    public static List<StudyWord> Pairs(IReadOnlyList<StudyWord> first, IReadOnlyList<StudyWord> near, int count, ISet<string>? alike, Random random)
    {
        var chosen = new List<StudyWord>();
        foreach (var w in first.Concat(Mixed(near, random)))
        {
            if (chosen.Count == count) break;
            if (!chosen.Exists(c => StudyWords.Clash(c, w, alike))) chosen.Add(w);
        }
        return chosen;
    }

    /// <summary>Null: too short or too long to be put together from pieces.</summary>
    public static StudyBuild? Build(StudyWord word, Random random)
    {
        var forms = StudyWords.Forms(word.Term);
        var way = StudyWords.Ways(word.Term).FirstOrDefault() ?? "";
        var words = way.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // two words are two tiles, which is no puzzle: letters then too
        var (parts, letters) = forms.Length > 0 ? (forms, false) : words.Length > 2 ? (words, false) : (way.Select(c => c.ToString()).ToArray(), true);
        var loose = parts.Where(p => p != " ").ToList();
        if (loose.Count is < 2 or > 16 || loose.Distinct().Count() < 2) return null;
        var tiles = Mixed(loose, random);
        for (int i = 0; i < 20 && tiles.SequenceEqual(loose); i++) tiles = Mixed(loose, random);
        return new StudyBuild(word, parts, [.. tiles], letters);
    }

    /// <summary>Half of them are so. Null: there is no other word yet.</summary>
    public static StudyTruth? Truth(StudyWord word, IReadOnlyList<StudyWord> near, IReadOnlyList<StudyWord> all, ISet<string>? alike, Random random)
    {
        var other = Others(word, near, all, 1, alike, random).FirstOrDefault();
        bool right = other == null || random.Next(2) == 0;
        return other == null ? null : new StudyTruth(word, right ? word : other, right);
    }
}
