using System.Text.Json.Serialization;

namespace DynamicIsland.Services;

/// <summary>What was done on a day.</summary>
public sealed class StudyDay
{
    public int Right { get; set; }
    public int Wrong { get; set; }
    [JsonIgnore] public int Answers => Right + Wrong;
}

/// <summary>
/// Own: all that is learnt: the sets, how well each word is known, which words are right for one another, what was done each day. Kept in
/// study.json beside the settings, only on this computer.
/// </summary>
public sealed class StudyBook
{
    private sealed class Kept
    {
        public List<StudySet> Sets { get; set; } = [];
        public List<string> Alike { get; set; } = [];
        public Dictionary<DateOnly, StudyDay> Days { get; set; } = [];
    }

    private readonly ShelfFile<Kept> _file;
    private readonly Kept _kept;
    private bool _dirty;
    /// <summary>It grows with each change: what was counted before one is to be counted again.</summary>
    public int Changes { get; private set; }

    /// <summary>In the order in which their new words come.</summary>
    public List<StudySet> Sets => _kept.Sets;
    /// <summary>Pairs somebody has said "that is right too" of.</summary>
    public HashSet<string> Alike { get; }
    public Dictionary<DateOnly, StudyDay> Days => _kept.Days;
    /// <summary>There was no such file: the program is started for the first time.</summary>
    public bool Empty { get; }

    public StudyBook(string file)
    {
        _file = new ShelfFile<Kept>(file, "study");
        var had = _file.Read();   // (a list of one: it is written and read like the other shelves)
        Empty = had.Count == 0 && !KeptFile.Lost(file);
        _kept = had.FirstOrDefault() ?? new Kept();
        _kept.Sets ??= [];
        _kept.Alike ??= [];
        _kept.Days ??= [];
        _kept.Sets.RemoveAll(s => s == null);
        foreach (var s in Sets)
        {
            s.Name ??= "";
            s.Lessons ??= [];
            s.Lessons.RemoveAll(l => l == null);
            foreach (var l in s.Lessons)
            {
                l.Name ??= "";
                l.Words ??= [];
                l.Words.RemoveAll(w => w == null || w.Term.Length == 0);
                foreach (var w in l.Words) { w.Note ??= ""; w.Score = Math.Clamp(w.Score, 0, StudyPlan.Forgotten); }
            }
        }
        Alike = [.. _kept.Alike];
    }

    public static string DefaultFile => ShelfFile<StudySet>.In("study.json");

    public void Changed() { _dirty = true; Changes++; }

    public void Save(bool wait = false)
    {
        if (!_dirty || Settings.ReadOnly) return;
        _dirty = false;
        _kept.Alike = [.. Alike];
        _file.Write([_kept], wait);
    }

    // ================================================================ what is asked for

    /// <summary>The words asked for now: those of opened lessons in sets that aren't laid aside.</summary>
    public IEnumerable<StudyWord> Asked => Sets.Where(s => s.On).SelectMany(s => s.Lessons).Where(l => l.Opened != null).SelectMany(l => l.Words);

    public IEnumerable<StudyWord> Words => Sets.SelectMany(s => s.Words);

    /// <summary>The words it was learnt with, for the wrong answers.</summary>
    public List<StudyWord> Near(StudyWord w) => Sets.SelectMany(s => s.Lessons).FirstOrDefault(l => l.Words.Contains(w))?.Words ?? [];

    public List<StudyWord> Due(DateTime now) => StudyPlan.Due(Asked, now);

    /// <summary>
    /// The new words of today. <paramref name="aDay"/> 0: a portion, the words that stood together in the list (one begun today is finished, and no other begun);
    /// else so many. <paramref name="another"/>: one portion more, asked for by hand.
    /// </summary>
    public List<StudyWord> Fresh(DateTime now, int aDay, bool another = false)
    {
        if (aDay > 0)
        {
            int left = another ? aDay : aDay - Asked.Count(w => w.Begun?.Date == now.Date);
            return left <= 0 ? [] : [.. Asked.Where(w => w.New).Take(left)];
        }
        List<StudyWord>? first = null;
        bool begun = false;
        foreach (var l in Sets.Where(s => s.On).SelectMany(s => s.Lessons).Where(l => l.Opened != null))
            foreach (var portion in StudyPlan.Portions(l))
            {
                var fresh = portion.Where(w => w.New).ToList();
                bool today = portion.Any(w => w.Begun?.Date == now.Date);
                if (today && fresh.Count > 0) return fresh;   // begun today and not finished yet
                begun |= today;
                if (fresh.Count > 0) first ??= fresh;
            }
        return first == null || begun && !another ? [] : first;
    }

    /// <summary>
    /// What to ask now, <paramref name="count"/> words of it: those whose time has come, then <paramref name="fresh"/> ones, then, with
    /// <paramref name="more"/> (somebody sat down to practise), whatever comes soonest.
    /// </summary>
    public List<StudyWord> Next(int count, IReadOnlyList<StudyWord> fresh, bool more, DateTime now)
    {
        var next = Due(now).Take(count).ToList();
        next.AddRange(fresh.Take(count - next.Count));
        if (more && next.Count < count)
        {
            var have = next.ToHashSet();
            next.AddRange(Asked.Where(w => !w.New && !have.Contains(w)).OrderBy(w => w.Due).Take(count - next.Count));
        }
        return next;
    }

    // ================================================================ answers

    /// <summary>An answer, counted for the day. The lesson after this one may open with it.</summary>
    public StudyPlan.Was Answer(StudyWord w, bool right, DateTime now)
    {
        var was = StudyPlan.Was.Of(w);
        StudyPlan.Answer(w, right, now);
        Count(right, 1, now);
        Open(now);
        Changed();
        return was;
    }

    private void Count(bool right, int by, DateTime now)
    {
        var day = Days.TryGetValue(DateOnly.FromDateTime(now), out var had) ? had : Days[DateOnly.FromDateTime(now)] = new StudyDay();
        if (right) day.Right = Math.Max(0, day.Right + by); else day.Wrong = Math.Max(0, day.Wrong + by);
    }

    /// <summary>"That is right too": the two never meet in a question again, and the mistake was none.</summary>
    public void AlsoRight(StudyWord w, StudyWord chosen, StudyPlan.Was before, DateTime now)
    {
        Alike.Add(StudyWords.Pair(w, chosen));
        before.Back(w);
        Count(right: false, -1, now);
        Answer(w, right: true, now);
    }

    public void Begin(StudyWord w, DateTime now) { StudyPlan.Begin(w, now); Changed(); }

    public void Knows(StudyWord w, DateTime now) { StudyPlan.Knows(w, now); Open(now); Changed(); }

    public int Streak(DateTime now) => StudyPlan.Streak(Days, DateOnly.FromDateTime(now));

    public StudyDay Today(DateTime now) => Days.GetValueOrDefault(DateOnly.FromDateTime(now)) ?? new StudyDay();

    /// <summary>The last day with an answer.</summary>
    public DateOnly? LastDay => Days.Where(d => d.Value.Answers > 0).Select(d => (DateOnly?)d.Key).Max();

    // ================================================================ sets

    /// <summary>Lessons whose turn has come. True: one has opened.</summary>
    public bool Open(DateTime now)
    {
        bool any = false;
        foreach (var s in Sets.Where(s => s.On)) any |= StudyPlan.Open(s, now);
        if (any) Changed();
        return any;
    }

    /// <summary>The one that a list of this name would change.</summary>
    public StudySet? Named(string name) => name.Trim().Length == 0 ? null : Sets.Find(s => string.Equals(s.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>A name no list has yet, for one that came without: the second of a day mustn't take the place of the first.</summary>
    public string Free(string name)
    {
        var free = name;
        for (int i = 2; Named(free) != null; i++) free = $"{name} ({i})";
        return free;
    }

    /// <summary>Which of a set's words the lines of a list are: by the word; one whose word was mistyped, by what it means.</summary>
    private static Dictionary<StudyLine, StudyWord> Same(StudyDraft draft, StudySet set)
    {
        var same = new Dictionary<StudyLine, StudyWord>(ReferenceEqualityComparer.Instance);
        var taken = new HashSet<StudyWord>();
        ILookup<string, StudyWord> byTerm = set.Words.ToLookup(w => w.Facts.Name), byMeaning = set.Words.ToLookup(w => StudyWords.Norm(w.Meaning));
        var lines = draft.Lines.Where(l => l.Fits).Select(l => (Line: l, Term: StudyWords.Norm(l.Term))).ToList();
        var terms = lines.Select(l => l.Term).ToHashSet();
        foreach (var (line, term) in lines)
            if ((byTerm[term].FirstOrDefault(w => !taken.Contains(w)) ?? byMeaning[StudyWords.Norm(line.Meaning)].FirstOrDefault(w => !taken.Contains(w) && !terms.Contains(w.Facts.Name))) is { } w) { same[line] = w; taken.Add(w); }
        return same;
    }

    /// <summary>How many words of a set would go with this list in its place.</summary>
    public static int Gone(StudyDraft draft, StudySet set) => set.Words.Count() - Same(draft, set).Count;

    /// <summary>
    /// A list becomes a set. <paramref name="into"/>: a set that is there already is made anew by it (the teacher has sent it corrected): the words
    /// become as they are now, and what is known of them stays.
    /// </summary>
    public StudySet Take(StudyDraft draft, string name, int pace, StudySet? into, DateTime now)
    {
        var set = into ?? new StudySet { Added = now };
        var same = Same(draft, set);
        var opened = set.Lessons.Where(l => l.Opened != null).Select(l => (l.Name, l.Opened)).ToList();
        var lessons = new List<StudyLesson>();
        for (int i = 0; i < draft.Lessons.Count; i++)
        {
            var lesson = new StudyLesson { Name = draft.Lessons[i] };
            foreach (var line in draft.Lines.Where(l => l.Lesson == i && l.Fits))
            {
                var w = same.GetValueOrDefault(line) ?? new StudyWord();
                (w.Term, w.Meaning, w.Note, w.Portion) = (line.Term, line.Meaning, line.Note, line.Portion);
                lesson.Words.Add(w);
            }
            if (lesson.Words.Count > 0) lessons.Add(lesson);
        }
        // a lesson that was open stays open, by its name, or because its words have been begun
        for (int i = 0; i < lessons.Count; i++)
        {
            var l = lessons[i];
            l.Opened = (l.Name.Length > 0 ? opened.Find(o => o.Name == l.Name).Opened : null) ?? (l.Words.Exists(w => !w.New) ? l.Words.Min(w => w.Begun) : null);
            if (l.Opened != null) for (int j = 0; j < i; j++) lessons[j].Opened ??= l.Opened;   // those before it too
        }
        (set.Name, set.Pace, set.Lessons) = (name.Trim(), pace, lessons);
        if (into == null) Sets.Insert(0, set);
        if (set.On) StudyPlan.Open(set, now);
        Changed();
        return set;
    }

    public void Remove(StudySet set) { Sets.Remove(set); Changed(); }

    /// <summary>Its new words come before those of the others.</summary>
    public void First(StudySet set) { if (Sets.Remove(set)) Sets.Insert(0, set); Changed(); }

    /// <summary>As if it had just been added.</summary>
    public void Anew(StudySet set, DateTime now)
    {
        foreach (var w in set.Words) StudyPlan.Forget(w);
        foreach (var l in set.Lessons) l.Opened = null;
        StudyPlan.Open(set, now);
        Changed();
    }

    // ================================================================ how far it has got

    /// <param name="Known">Nearly known or known.</param>
    /// <param name="Begun">Begun and not yet known.</param>
    public readonly record struct Far(int Known, int Begun, int New)
    {
        public int All => Known + Begun + New;
    }

    public static Far How(IEnumerable<StudyWord> words)
    {
        int known = 0, begun = 0, fresh = 0;
        foreach (var w in words) if (w.New) fresh++; else if (w.Known) known++; else begun++;
        return new Far(known, begun, fresh);
    }

    /// <summary>The words that give the most trouble: more than one mistake, and not known yet.</summary>
    public List<StudyWord> Hard(int count, IEnumerable<StudyWord>? among = null) =>
        [.. (among ?? Asked).Where(w => w.Wrong > 0 && !w.Known).OrderByDescending(w => w.Wrong - w.Right / 3.0).ThenByDescending(w => w.Score).Take(count)];
}
