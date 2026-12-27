namespace DynamicIsland.Services;

/// <summary>
/// Own: which reminder about learning is due now, and which moment a word is to come at. Only reckoned here; whether it is a good moment for a card (no game,
/// no call, somebody at the computer) is for the island to say.
/// </summary>
public static class StudyNotices
{
    public enum Kind { None, LessonSoon, LessonTomorrow, Started, Repeat, LongAgo }

    /// <summary>The next lesson from now on; null: there are none.</summary>
    public static DateTime? NextLesson(IEnumerable<StudyHour> hours, DateTime now)
    {
        DateTime? next = null;
        foreach (var h in hours)
        {
            var at = now.Date.AddDays(((int)h.Day - (int)now.DayOfWeek + 7) % 7).AddMinutes(h.At);
            if (at <= now) at = at.AddDays(7);
            if (next == null || at < next) next = at;
        }
        return next;
    }

    /// <param name="waiting">Words to repeat and new ones.</param>
    /// <param name="last">The last day with an answer; without one, the day the words were added (null: there are no words).</param>
    /// <param name="startedDue">When the reminder after the computer was switched on is to come (null: it isn't).</param>
    public static Kind Due(Settings s, DateTime now, int waiting, DateTime? last, DateTime? startedDue)
    {
        if (last == null) return Kind.None;   // nothing to learn yet
        if (s.StudyLessonRemind && NextLesson(s.StudyLessons, now) is { } lesson)
        {
            if (lesson - now <= TimeSpan.FromHours(1) && !(s.StudyLessonTold == lesson && s.StudyLessonToldTwice)) return Kind.LessonSoon;
            if (lesson.Date == now.Date.AddDays(1) && now.Hour >= 18 && s.StudyLessonTold != lesson) return Kind.LessonTomorrow;
        }
        if (waiting > 0 && startedDue <= now && now - startedDue < TimeSpan.FromHours(1)) return Kind.Started;
        int minute = (int)now.TimeOfDay.TotalMinutes;
        if (waiting > 0 && s.StudyRemind && (s.StudyAgainAt is { } again && again.Date == now.Date ? now >= again && now - again < TimeSpan.FromHours(3)
            : s.StudyRemindedOn.Date != now.Date && minute >= s.StudyRemindAt && minute < s.StudyRemindAt + 180)) return Kind.Repeat;
        if (s.StudyLongAgo && now.Hour is >= 10 and < 21 && (now.Date - last.Value.Date).Days >= 3 && (now.Date - s.StudyLongAgoOn.Date).Days >= 7) return Kind.LongAgo;
        return Kind.None;
    }

    /// <summary>It has been shown: not again for the same thing.</summary>
    public static void Told(Settings s, Kind kind, DateTime now)
    {
        switch (kind)
        {
            case Kind.LessonSoon: (s.StudyLessonTold, s.StudyLessonToldTwice) = (NextLesson(s.StudyLessons, now) ?? now, true); break;
            case Kind.LessonTomorrow: (s.StudyLessonTold, s.StudyLessonToldTwice, s.StudyRemindedOn) = (NextLesson(s.StudyLessons, now) ?? now, false, now); break;   // one card an evening is enough
            case Kind.Repeat or Kind.Started: (s.StudyRemindedOn, s.StudyAgainAt) = (now, null); break;
            case Kind.LongAgo: (s.StudyLongAgoOn, s.StudyRemindedOn) = (now, now); break;
        }
    }

    // ================================================================ the word by itself

    /// <summary>The day a moment belongs to, and its minute: where the hours go over midnight, the small hours are still yesterday.</summary>
    public static (DateTime Day, int Minute) Clock(Settings s, DateTime now)
    {
        int minute = (int)now.TimeOfDay.TotalMinutes;
        return s.StudyTo <= s.StudyFrom && minute < s.StudyTo ? (now.Date.AddDays(-1), minute + StudyPlan.Midnight) : (now.Date, minute);
    }

    public static List<int> Moments(Settings s, DateTime day, int seed = 0) =>
        s.StudyEvery > 0 ? StudyPlan.Steps(s.StudyEvery, s.StudyFrom, s.StudyTo) : StudyPlan.Moments(seed + day.Year * 400 + day.DayOfYear, s.StudyTimes, s.StudyFrom, s.StudyTo);

    /// <summary>After so many cards in a row that nobody answered it is quiet till tomorrow.</summary>
    public const int MissedAtMost = 3;

    public static bool Quiet(Settings s, DateTime now) => s.StudyQuietOn.Date == Clock(s, now).Day && s.StudyQuietOn != default;

    /// <summary>The moment whose turn it is, -1: none.</summary>
    public static int Reached(Settings s, DateTime now, int seed = 0)
    {
        if (!s.StudyPops || Quiet(s, now)) return -1;
        var (day, minute) = Clock(s, now);
        return StudyPlan.Reached(Moments(s, day, seed), minute, s.StudyDoneOn.Date == day ? s.StudyDoneAt : -1);
    }

    /// <summary>This moment is over, whether a word came or there was none to come.</summary>
    public static void Done(Settings s, DateTime now, int moment) => (s.StudyDoneOn, s.StudyDoneAt) = (Clock(s, now).Day, moment);

    /// <summary>How many are still to come today, and the next one (minutes after midnight, -1: none).</summary>
    public static (int Left, int Next) Ahead(Settings s, DateTime now, int seed = 0)
    {
        if (!s.StudyPops || Quiet(s, now)) return (0, -1);
        var (day, minute) = Clock(s, now);
        int done = s.StudyDoneOn.Date == day ? s.StudyDoneAt : -1;
        var ahead = Moments(s, day, seed).Where(m => m > done && m >= minute - 40).ToList();
        return (ahead.Count, ahead.Count > 0 ? ahead[0] % StudyPlan.Midnight : -1);
    }

    /// <summary>A card went without an answer. True: that was one too many, and it is quiet now.</summary>
    public static bool Missed(Settings s, DateTime now)
    {
        if (++s.StudyMissed < MissedAtMost) return false;
        s.StudyMissed = 0;
        s.StudyQuietOn = Clock(s, now).Day;
        return true;
    }
}
