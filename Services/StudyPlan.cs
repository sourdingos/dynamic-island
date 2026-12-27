namespace DynamicIsland.Services;

/// <summary>
/// Own: when a word comes again and which one is next. The scale is the teacher's: 5 forgotten … 0 known. A right answer takes one off, a wrong
/// one adds two, and the figure says how long the word is left alone.
/// </summary>
public static class StudyPlan
{
    public const int Forgotten = 5, NearlyKnown = 2;

    /// <summary>How long a word of score 0, 1 … 5 is left alone.</summary>
    public static readonly TimeSpan[] When =
        [TimeSpan.FromDays(21), TimeSpan.FromDays(7), TimeSpan.FromDays(3), TimeSpan.FromDays(1), TimeSpan.FromHours(3), TimeSpan.FromMinutes(30)];

    /// <summary>It has been shown with what it means: from now on it is asked for.</summary>
    public static void Begin(StudyWord w, DateTime now)
    {
        if (!w.New) return;
        (w.Begun, w.Last, w.Due, w.Score) = (now, now, now, Forgotten);
    }

    /// <summary>An answer. A right one long before its time says little: the word stays where it is, else ten minutes of the same five words would make them all known.</summary>
    public static void Answer(StudyWord w, bool right, DateTime now)
    {
        bool early = w.Due is { } due && now < due - When[w.Score] / 2;
        w.Begun ??= now;
        w.Last = now;
        if (right) w.Right++; else w.Wrong++;
        if (right && early) return;
        w.Score = right ? Math.Max(0, w.Score - 1) : Math.Min(Forgotten, w.Score + 2);
        w.Due = now + When[w.Score];
    }

    /// <summary>"I know it already": it is asked for once in a week, and then left alone for three.</summary>
    public static void Knows(StudyWord w, DateTime now) => (w.Begun, w.Last, w.Score, w.Due) = (w.Begun ?? now, now, 1, now + When[1]);

    /// <summary>As if it had never been shown.</summary>
    public static void Forget(StudyWord w) => (w.Begun, w.Last, w.Due, w.Score, w.Right, w.Wrong) = (null, null, null, Forgotten, 0, 0);

    /// <summary>What was before the last answer: "that is right too" takes a mistake back.</summary>
    public readonly record struct Was(int Score, DateTime? Begun, DateTime? Due, DateTime? Last, int Right, int Wrong)
    {
        public static Was Of(StudyWord w) => new(w.Score, w.Begun, w.Due, w.Last, w.Right, w.Wrong);
        public void Back(StudyWord w) => (w.Score, w.Begun, w.Due, w.Last, w.Right, w.Wrong) = (Score, Begun, Due, Last, Right, Wrong);
    }

    /// <summary>How much of a lesson is nearly known, 0…1.</summary>
    public static double Part(StudyLesson l) => l.Words.Count == 0 ? 1 : (double)l.Words.Count(w => w.Known) / l.Words.Count;

    /// <summary>Opens the lessons whose turn has come. True: something has changed.</summary>
    public static bool Open(StudySet set, DateTime now)
    {
        bool changed = false;
        for (int i = 0; i < set.Lessons.Count; i++)
        {
            var l = set.Lessons[i];
            if (l.Opened != null) continue;
            var before = i > 0 ? set.Lessons[i - 1] : null;
            if (before != null && before.Words.Count > 0 && !(set.Pace > 0 ? now.Date >= before.Opened!.Value.Date.AddDays(set.Pace) : Part(before) >= 0.8)) break;
            l.Opened = now;
            changed = true;
        }
        return changed;
    }

    /// <summary>A block of words with no empty line in it, longer than this, is cut into portions of about ten: a list out of another program has no empty lines at all.</summary>
    private const int PortionAtMost = 15, PortionOf = 10;

    public static int PortionsOf(int words) => words <= PortionAtMost ? 1 : (int)Math.Round((double)words / PortionOf);

    /// <summary>What is learnt together: the words that stand together in the list.</summary>
    public static IEnumerable<List<StudyWord>> Portions(StudyLesson l)
    {
        foreach (var block in l.Words.GroupBy(w => w.Portion).Select(b => b.ToList()))
        {
            int n = PortionsOf(block.Count);
            for (int i = 0; i < n; i++) yield return block[(i * block.Count / n)..((i + 1) * block.Count / n)];
        }
    }

    /// <summary>Those whose time has come, the most forgotten first.</summary>
    public static List<StudyWord> Due(IEnumerable<StudyWord> words, DateTime now) =>
        words.Where(w => w.Due <= now).OrderByDescending(w => w.Score).ThenBy(w => w.Due).ToList();

    /// <summary>The moments of a day at which words come by themselves (minutes after midnight): the day is cut into as many parts, and one moment is taken somewhere in each, so that two never stand close together.</summary>
    /// <param name="seed">The same day gives the same moments, however often the program is started.</param>
    public static List<int> Moments(int seed, int count, int from, int to, int gap = 30)
    {
        if (to <= from) to += Midnight;   // over midnight
        count = Math.Clamp(count, 0, Math.Max(1, (to - from) / gap));
        var random = new Random(seed);
        double part = (to - from) / (double)Math.Max(1, count), free = Math.Max(0, part - gap);
        return Enumerable.Range(0, count).Select(i => (int)(from + i * part + Math.Min(gap, part) / 2 + random.NextDouble() * free)).ToList();
    }

    public const int Midnight = 24 * 60;

    /// <summary>The same with equal steps between: every half an hour, every three hours.</summary>
    public static List<int> Steps(int every, int from, int to)
    {
        if (to <= from) to += Midnight;
        return every <= 0 ? [] : Enumerable.Range(0, (to - from) / every + 1).Select(i => from + i * every).Where(m => m < to).ToList();
    }

    /// <summary>The one whose turn it is: the last that has passed and hasn't been answered to, unless it is over long ago. -1: none.</summary>
    /// <param name="done">The last moment answered to today (-1: none).</param>
    /// <param name="late">So many minutes it waits for a good moment: the end of a game, somebody coming back.</param>
    public static int Reached(IReadOnlyList<int> moments, int minute, int done, int late = 40)
    {
        int last = -1;
        foreach (var m in moments) if (m <= minute && m > done) last = m;
        return last >= 0 && minute - last <= late ? last : -1;
    }

    /// <summary>How many days in a row there was something, today's or yesterday's the last.</summary>
    public static int Streak(IReadOnlyDictionary<DateOnly, StudyDay> days, DateOnly today)
    {
        bool Any(DateOnly d) => days.TryGetValue(d, out var day) && day.Answers > 0;
        int n = 0;
        for (var d = Any(today) ? today : today.AddDays(-1); Any(d); d = d.AddDays(-1)) n++;
        return n;
    }
}
