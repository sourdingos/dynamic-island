using System.Globalization;
using System.Text;

namespace DynamicIsland.Services;

/// <summary>Own: what was played from one day to another, for the page of statistics, for a picture of it and for a table. Pure.</summary>
public static class GameStats
{
    /// <summary>One game's part of it.</summary>
    public sealed record Share(Game Game, int Seconds, int Days, int Sessions);

    /// <summary>One column of the chart: a day, a week, a month or a year, cut where the span begins and ends.</summary>
    /// <param name="Parts">a game's <see cref="Game.Id"/> → its seconds</param>
    public sealed record Column(DateTime From, DateTime To, int Seconds, Dictionary<string, int> Parts);

    public sealed class Sum
    {
        public DateTime From { get; init; }
        public DateTime To { get; init; }
        /// <summary>The first day that was counted at all (null: nothing yet). Before it nothing is known, which is not the same as nothing played.</summary>
        public DateTime? Since { get; init; }
        public int Seconds { get; init; }
        /// <summary>Days of the span on which it was counted, and those of them on which something was played.</summary>
        public int Days { get; init; }
        public int Played { get; init; }
        /// <summary>The most first.</summary>
        public List<Share> Games { get; init; } = [];
        public List<Column> Columns { get; init; } = [];
        /// <summary>What a column is: "day", "week", "month", "year".</summary>
        public string Step { get; init; } = "day";
        public (DateTime Day, int Seconds)? Best { get; init; }
        public (Game Game, GameSession Session)? Longest { get; init; }
        public int Sessions { get; init; }
        public List<Game> Finished { get; init; } = [];
        /// <summary>As long a time right before it (null: it wasn't counted then, or not all of it).</summary>
        public int? Before { get; init; }

        public int PerDay => Days == 0 ? 0 : Seconds / Days;
    }

    /// <summary>The spans there are to choose from.</summary>
    public static readonly string[] Spans = ["week", "fortnight", "month", "quarter", "half", "year"];

    /// <summary>
    /// The days of one of these spans that ends with this day, it among them. A month is counted from date to date: on the 24th from the
    /// 25th of the month before.
    /// </summary>
    /// <param name="back">so many spans earlier, one right before another</param>
    public static (DateTime From, DateTime To) Span(string id, DateTime last, int back = 0)
    {
        for (last = last.Date; ; back--)
        {
            var from = id switch
            {
                "week" => last.AddDays(-6), "fortnight" => last.AddDays(-13), "quarter" => last.AddMonths(-3).AddDays(1), "half" => last.AddMonths(-6).AddDays(1), "year" => last.AddYears(-1).AddDays(1),
                _ => last.AddMonths(-1).AddDays(1),
            };
            if (back <= 0) return (from, last);
            last = from.AddDays(-1);
        }
    }

    public static Sum Of(IReadOnlyCollection<Game> games, DateTime from, DateTime to, DateTime today)
    {
        (from, to) = from <= to ? (from.Date, to.Date) : (to.Date, from.Date);
        if (to > today.Date) to = today.Date;
        if (from > to) from = to;
        var all = games.Where(g => !g.Ignored).Select(g => (Game: g, Days: g.Days.Where(d => d.Value > 0).Select(d => (Day: DayOf(d.Key), Seconds: d.Value)).Where(d => d.Day != null).Select(d => (Day: d.Day!.Value, d.Seconds)).ToList())).ToList();
        var counted = all.SelectMany(g => g.Days).Select(d => d.Day).ToList();
        DateTime? since = counted.Count == 0 ? null : counted.Min();

        int long_ = (to - from).Days + 1;
        var earlier = (From: from.AddDays(-long_), To: from.AddDays(-1));
        int Between(DateTime a, DateTime b) => all.Sum(g => g.Days.Where(d => d.Day >= a && d.Day <= b).Sum(d => d.Seconds));

        var shares = new List<Share>();
        var byDay = new Dictionary<DateTime, Dictionary<string, int>>();
        foreach (var (g, days) in all)
        {
            var mine = days.Where(d => d.Day >= from && d.Day <= to).ToList();
            if (mine.Count == 0) continue;
            shares.Add(new Share(g, mine.Sum(d => d.Seconds), mine.Count, g.Sessions.Count(s => s.Start.Date >= from && s.Start.Date <= to)));
            foreach (var (day, seconds) in mine)
            {
                if (!byDay.TryGetValue(day, out var parts)) byDay[day] = parts = [];
                parts[g.Id] = seconds;
            }
        }
        var totals = byDay.ToDictionary(d => d.Key, d => d.Value.Values.Sum());

        string step = StepOf(from, to);
        var columns = new List<Column>();
        for (var start = from; start <= to;)
        {
            var next = step switch { "day" => start.AddDays(1), "week" => start.AddDays(7 - ((int)start.DayOfWeek + 6) % 7), "month" => new DateTime(start.Year, start.Month, 1).AddMonths(1), _ => new DateTime(start.Year + 1, 1, 1) };
            var end = next.AddDays(-1) < to ? next.AddDays(-1) : to;
            var parts = new Dictionary<string, int>();
            foreach (var (_, day) in byDay.Where(d => d.Key >= start && d.Key <= end)) foreach (var (id, s) in day) parts[id] = parts.GetValueOrDefault(id) + s;
            columns.Add(new Column(start, end, parts.Values.Sum(), parts));
            start = next;
        }
        var sessions = all.SelectMany(g => g.Game.Sessions.Where(s => s.Start.Date >= from && s.Start.Date <= to).Select(s => (g.Game, Session: s))).ToList();
        var best = totals.Count == 0 ? default : totals.MaxBy(d => d.Value);
        var known = since is { } s0 && s0 > from ? s0 : from;
        return new Sum
        {
            From = from, To = to, Since = since, Seconds = shares.Sum(s => s.Seconds), Days = since == null || known > to ? 0 : (to - known).Days + 1, Played = totals.Count,
            Games = [.. shares.OrderByDescending(s => s.Seconds).ThenBy(s => s.Game.Name, StringComparer.CurrentCultureIgnoreCase)], Columns = columns, Step = step,
            Best = totals.Count == 0 ? null : (best.Key, best.Value), Longest = sessions.Count == 0 ? null : sessions.MaxBy(s => s.Session.Seconds), Sessions = sessions.Count,
            Finished = [.. all.Select(g => g.Game).Where(g => g.State == "finished" && g.Finished is { } f && f.Date >= from && f.Date <= to).OrderBy(g => g.Finished)],
            Before = since != null && since <= earlier.From ? Between(earlier.From, earlier.To) : null,
        };
    }

    /// <summary>No more columns than can be told apart: days up to a month, weeks up to half a year, months, years.</summary>
    internal static string StepOf(DateTime from, DateTime to) => ((to - from).Days + 1) switch { <= 31 => "day", <= 190 => "week", <= 1130 => "month", _ => "year" };

    private static DateTime? DayOf(string key) => DateTime.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>
    /// The same for a spreadsheet: a row for each day, a column for each game (the most played first), in hours. Written the way
    /// spreadsheets of this language read it: with its own sign between columns and its own decimal sign.
    /// </summary>
    public static string Table(Sum s, CultureInfo culture, string day, string all)
    {
        string sep = culture.TextInfo.ListSeparator.Trim() is { Length: > 0 } l ? l : ";";
        if (sep == culture.NumberFormat.NumberDecimalSeparator) sep = ";";
        string Cell(string text)
        {
            if (text.Length > 0 && "=+-@".Contains(text[0])) text = "'" + text;   // a name, not a formula
            return text.Contains(sep) || text.Contains('"') || text.Contains('\n') ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
        }
        string Hours(int seconds) => seconds == 0 ? "" : (seconds / 3600.0).ToString("0.##", culture);
        var t = new StringBuilder();
        void Row(IEnumerable<string> cells) => t.Append(string.Join(sep, cells)).Append("\r\n");
        Row(s.Games.Select(g => Cell(g.Game.Name)).Prepend(Cell(all)).Prepend(Cell(day)));
        for (var d = s.Since is { } since && since > s.From ? since : s.From; d <= s.To; d = d.AddDays(1))
        {
            var key = GameShelf.KeyOf(d);
            var hours = s.Games.Select(g => g.Game.Days.GetValueOrDefault(key)).ToList();
            Row(hours.Select(Hours).Prepend(Hours(hours.Sum())).Prepend(d.ToString("d", culture)));
        }
        Row(s.Games.Select(g => Hours(g.Seconds)).Prepend(Hours(s.Seconds)).Prepend(Cell(all)));
        return t.ToString();
    }
}
