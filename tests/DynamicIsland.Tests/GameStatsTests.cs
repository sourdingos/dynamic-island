using System.Globalization;
using DynamicIsland.Services;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>What was played from one day to another: the spans, the columns of the chart, the numbers beside it, the table.</summary>
public class GameStatsTests
{
    private static readonly DateTime Today = new(2026, 12, 24);   // a Thursday

    private static Game G(string name, params (int DaysAgo, int Seconds)[] days)
    {
        var g = new Game { Name = name, State = "playing" };
        foreach (var (ago, s) in days) { g.Days[GameShelf.KeyOf(Today.AddDays(-ago))] = s; g.Sessions.Add(new GameSession { Start = Today.AddDays(-ago).AddHours(20), Seconds = s }); }
        return g;
    }

    [Theory]
    [InlineData("week", 0, "2026-12-18", "2026-12-24")]
    [InlineData("week", 2, "2026-12-04", "2026-12-10")]
    [InlineData("fortnight", 0, "2026-12-11", "2026-12-24")]
    [InlineData("month", 0, "2026-11-25", "2026-12-24")]
    [InlineData("month", 1, "2026-10-25", "2026-11-24")]
    [InlineData("quarter", 0, "2026-09-25", "2026-12-24")]
    [InlineData("half", 0, "2026-06-25", "2026-12-24")]
    [InlineData("year", 0, "2025-12-25", "2026-12-24")]
    [InlineData("year", 1, "2024-12-25", "2025-12-24")]
    public void Spans_end_today_and_follow_one_another(string id, int back, string from, string to)
    {
        var span = GameStats.Span(id, Today, back);
        Assert.Equal((from, to), (GameShelf.KeyOf(span.From), GameShelf.KeyOf(span.To)));
        if (back > 0) Assert.Equal(GameStats.Span(id, Today, back - 1).From.AddDays(-1), span.To);
    }

    [Fact]
    public void A_month_that_ends_on_the_31st()
    {
        // the 31st of March, a month ago there was no 31st
        Assert.Equal((new DateTime(2026, 3, 1), new DateTime(2026, 3, 31)), GameStats.Span("month", new DateTime(2026, 3, 31)));
        Assert.Equal((new DateTime(2024, 2, 29), new DateTime(2025, 2, 28)), GameStats.Span("year", new DateTime(2025, 2, 28)));
    }

    [Fact]
    public void Numbers_of_a_week()
    {
        List<Game> games = [G("A", (0, 3600), (2, 7200), (9, 900)), G("B", (2, 600)), new() { Name = "C", Ignored = true, Days = { [GameShelf.KeyOf(Today)] = 9999 } }, new() { Name = "D", Before = 600 }];
        games[1].State = "finished"; games[1].Finished = Today.AddDays(-1);
        var (from, to) = GameStats.Span("week", Today);
        var s = GameStats.Of(games, from, to, Today);
        Assert.Equal((11400, 7, 2, 1628), (s.Seconds, s.Days, s.Played, s.PerDay));
        Assert.Equal(["A 10800 2 2", "B 600 1 1"], s.Games.Select(g => $"{g.Game.Name} {g.Seconds} {g.Days} {g.Sessions}"));
        Assert.Equal((Today.AddDays(-2), 7800), s.Best);
        Assert.Equal(("A", 7200, 3), (s.Longest!.Value.Game.Name, s.Longest.Value.Session.Seconds, s.Sessions));
        Assert.Equal(["B"], s.Finished.Select(g => g.Name));
        Assert.Equal(("day", 7), (s.Step, s.Columns.Count));
        Assert.Equal(7800, s.Columns[4].Seconds);
        Assert.Equal(600, s.Columns[4].Parts[games[1].Id]);
        Assert.Equal(Today.AddDays(-9), s.Since);
        // the week before that wasn't counted from its beginning: nothing to compare with
        Assert.Null(s.Before);
        games[0].Days[GameShelf.KeyOf(Today.AddDays(-13))] = 100;
        Assert.Equal(1000, GameStats.Of(games, from, to, Today).Before);
    }

    [Fact]
    public void Days_before_it_began_to_count_are_not_days_without_play()
    {
        var s = GameStats.Of([G("A", (3, 4000), (0, 4000))], Today.AddMonths(-3), Today, Today);
        Assert.Equal((4, 2000), (s.Days, s.PerDay));
        var none = GameStats.Of([], Today.AddDays(-6), Today, Today);
        Assert.Equal((0, 0, 0, 7), (none.Seconds, none.Days, none.PerDay, none.Columns.Count));
        Assert.Null(none.Best);
        Assert.Null(none.Since);
        // a span that ended before that
        Assert.Equal(0, GameStats.Of([G("A", (0, 60))], Today.AddDays(-20), Today.AddDays(-10), Today).Days);
    }

    [Theory]
    [InlineData(7, "day", 7)]
    [InlineData(31, "day", 31)]
    [InlineData(32, "week", 5)]   // (it begins on a Monday)
    [InlineData(91, "week", 14)]
    [InlineData(365, "month", 13)]
    [InlineData(1500, "year", 5)]
    public void Columns_cover_all_of_it_without_gaps(int days, string step, int columns)
    {
        var all = Enumerable.Range(0, days).Select(i => (i, 60)).ToArray();
        var s = GameStats.Of([G("A", all)], Today.AddDays(1 - days), Today, Today);
        Assert.Equal((step, columns, days * 60), (s.Step, s.Columns.Count, s.Seconds));
        Assert.Equal(s.Seconds, s.Columns.Sum(c => c.Seconds));
        Assert.Equal((s.From, s.To), (s.Columns[0].From, s.Columns[^1].To));
        Assert.All(s.Columns.Zip(s.Columns.Skip(1)), p => Assert.Equal(p.First.To.AddDays(1), p.Second.From));
        if (step == "week") Assert.All(s.Columns.Skip(1), c => Assert.Equal(DayOfWeek.Monday, c.From.DayOfWeek));
    }

    [Fact]
    public void Days_the_other_way_round_and_days_to_come()
    {
        var s = GameStats.Of([G("A", (0, 60), (1, 60))], Today.AddDays(5), Today.AddDays(-1), Today);
        Assert.Equal((Today.AddDays(-1), Today, 120), (s.From, s.To, s.Seconds));
    }

    [Fact]
    public void A_table_a_spreadsheet_reads()
    {
        var ru = CultureInfo.GetCultureInfo("ru-RU");
        var s = GameStats.Of([G("A; \"B\"", (0, 5400), (2, 3600)), G("=1+1", (0, 36))], Today.AddDays(-2), Today, Today);
        var lines = GameStats.Table(s, ru, "День", "Всего").Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        string sep = ru.TextInfo.ListSeparator;
        Assert.Equal(string.Join(sep, "День", "Всего", "\"A; \"\"B\"\"\"", "'=1+1"), lines[0]);
        Assert.Equal(["22.12.2026", "1", "1", ""], lines[1].Split(sep));
        Assert.Equal(["23.12.2026", "", "", ""], lines[2].Split(sep));
        Assert.Equal(["24.12.2026", "1,51", "1,5", "0,01"], lines[3].Split(sep));
        Assert.Equal(["Всего", "2,51", "2,5", "0,01"], lines[4].Split(sep));
        // where the sign between columns is the decimal sign too, another one stands between them
        var odd = (CultureInfo)ru.Clone();
        odd.TextInfo.ListSeparator = ",";
        Assert.True(GameStats.Table(s, odd, "День", "Всего").StartsWith("День;Всего;"));
    }

    [Theory]
    [InlineData(0, 600, 600)]
    [InlineData(1500, 600, 1800)]
    [InlineData(11000, 7200, 14400)]
    [InlineData(300000, 108000, 324000)]
    public void The_scale_goes_in_round_steps(double most, double step, double top) => Assert.Equal((step, top), StackBars.TicksFor(most));

    [Theory]
    [InlineData("2026-12-18", "2026-12-24", "18–24 декабря")]
    [InlineData("2026-11-25", "2026-12-24", "25 ноября – 24 декабря")]
    [InlineData("2025-12-25", "2026-12-24", "25 декабря 2025 – 24 декабря 2026")]
    [InlineData("2025-03-01", "2025-05-31", "1 марта – 31 мая 2025")]
    [InlineData("2026-12-24", "2026-12-24", "24 декабря")]
    [InlineData("2025-12-24", "2025-12-24", "24 декабря 2025")]
    public void Days_in_words(string from, string to, string words)
    {
        Loc.Init("ru");
        Assert.Equal(words, MainWindow.DaysWords(DateTime.Parse(from), DateTime.Parse(to), Today));
    }
}
