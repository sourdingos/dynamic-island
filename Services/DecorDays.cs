namespace DynamicIsland.Services;

/// <summary>Own: which decoration a day of the year has, when the user leaves it to the calendar. Pure.</summary>
public static class DecorDays
{
    public const string NewYearGarland = "newyear";

    public static string For(DateTime d) => (d.Month, d.Day) switch
    {
        _ when NewYear.InSeason(d) => NewYearGarland,   // 1 December … 14 January
        (2, >= 10 and <= 15) => "hearts",
        (1 or 2, _) => "night",
        (>= 3 and <= 5, _) => "sakura",
        (>= 6 and <= 8, _) => "ivy",
        (10, >= 25) => "halloween",
        _ => "leaves",
    };
}
