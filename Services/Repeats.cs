namespace DynamicIsland.Services;

/// <summary>Own: how a reminder comes again ("" once, "day", "weekdays", "week", "month", "year") and when. Pure.</summary>
public static class Repeats
{
    public static readonly string[] All = ["", "day", "weekdays", "week", "month", "year"];

    public static string Name(string repeat) => repeat switch
    {
        "day" => L.T("Каждый день"), "weekdays" => L.T("По будням"), "week" => L.T("Каждую неделю"),
        "month" => L.T("Каждый месяц"), "year" => L.T("Каждый год"), _ => L.T("Один раз"),
    };

    /// <summary>
    /// The next time after a moment, counted from the time it was first set for: the 31st comes back as the last day of a
    /// shorter month and as the 31st again after it. Null: it doesn't repeat.
    /// </summary>
    public static DateTime? Next(DateTime first, string repeat, DateTime after)
    {
        switch (repeat)
        {
            case "day" or "weekdays":
            {
                var at = first > after ? first : after.Date + first.TimeOfDay;
                while (at <= after || repeat == "weekdays" && at.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) at = at.AddDays(1);
                return at;
            }
            case "week":
            {
                if (first > after) return first;
                int weeks = (int)((after - first).TotalDays / 7);
                var at = first.AddDays(7 * weeks);
                return at > after ? at : at.AddDays(7);
            }
            case "month":
            {
                if (first > after) return first;
                int months = (after.Year - first.Year) * 12 + after.Month - first.Month;
                var at = first.AddMonths(months);
                return at > after ? at : first.AddMonths(months + 1);
            }
            case "year":
            {
                if (first > after) return first;
                var at = first.AddYears(after.Year - first.Year);
                return at > after ? at : first.AddYears(after.Year - first.Year + 1);
            }
            default: return null;
        }
    }
}
