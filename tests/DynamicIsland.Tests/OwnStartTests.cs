using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Reminders counted from the computer being switched on or waking up.</summary>
public class OwnStartTests
{
    private static readonly DateTime At = new(2026, 12, 26, 9, 0, 0);

    [Fact]
    public void Each_kind_waits_for_its_own_moment()
    {
        var waiting = new List<StartReminder>
        {
            new() { Title = "почта", Wake = false, Minutes = 10 }, new() { Title = "вода", On = false, Minutes = 0 }, new() { Title = "оба", Minutes = 30, Each = false, Note = "n1" },
        };
        var set = new List<Reminder>();
        Assert.True(StartReminders.Begin(waiting, set, woke: false, At));
        Assert.Equal([("почта", At.AddMinutes(10), "on+10"), ("оба", At.AddMinutes(30), "on+30")], set.Select(r => (r.Title, r.When, r.Since)));
        Assert.Equal("n1", set[1].Note);
        Assert.Equal(["почта", "вода"], waiting.Select(w => w.Title));   // the one for once has had its turn

        // it went to sleep before the first could ring; woken, only what waits for that begins
        Assert.True(StartReminders.Begin(waiting, set, woke: true, At.AddHours(1)));
        Assert.Equal(["почта", "оба", "вода"], set.Select(r => r.Title));
        Assert.Equal(At.AddHours(1), set[2].When);

        // switched on again the next day: the one left over from yesterday isn't rung as missed, it begins anew
        set[2].Notified = true;
        Assert.True(StartReminders.Begin(waiting, set, woke: false, At.AddDays(1)));
        Assert.Equal(At.AddDays(1).AddMinutes(10), Assert.Single(set.Where(r => r.Title == "почта")).When);
        Assert.Equal(3, set.Count);
        Assert.False(StartReminders.Begin([], set, woke: false, At));
    }

    [Theory]
    [InlineData(true, true, 10, true, "Каждый раз через 10 мин после включения и после сна")]
    [InlineData(true, false, 0, true, "Каждый раз сразу после включения")]
    [InlineData(false, true, 60, false, "Один раз, через 1 ч после сна")]
    [InlineData(true, false, 135, false, "Один раз, через 2 ч 15 мин после включения")]
    [InlineData(true, false, 90, true, "Каждый раз через 90 мин после включения")]
    public void It_is_said_in_words(bool on, bool wake, int minutes, bool each, string words) =>
        Assert.Equal(words, StartReminders.Words(new() { On = on, Wake = wake, Minutes = minutes, Each = each }));

    [Fact]
    public void And_as_it_rings()
    {
        Assert.Equal("через 5 мин после сна", StartReminders.Said("wake+5"));
        Assert.Equal("сразу после включения", StartReminders.Said("on+0"));
        Assert.Equal("", StartReminders.Said(""));
        Assert.Equal("", StartReminders.Said("чушь"));
    }

    [Theory]
    [InlineData("проверить почту через 10 минут после включения", "проверить почту", true, false, 10, false)]
    [InlineData("каждый раз через полчаса после включения компьютера размяться", "размяться", true, false, 30, true)]
    [InlineData("выпить воды сразу после выхода из сна", "выпить воды", false, true, 0, false)]
    [InlineData("через час после пробуждения сделать паузу", "сделать паузу", false, true, 60, false)]
    [InlineData("через 2 часа после запуска ПК, созвон", "созвон", true, false, 120, false)]
    [InlineData("после включения открыть отчёт", "открыть отчёт", true, false, 0, false)]
    [InlineData("check mail 5 minutes after startup", "check mail", true, false, 5, false)]
    public void Typed_in_words(string text, string title, bool on, bool wake, int minutes, bool each)
    {
        var s = StartReminders.Parse(text)!;
        Assert.Equal((title, on, wake, minutes, each), (s.Title, s.On, s.Wake, s.Minutes, s.Each));
    }

    [Theory]
    [InlineData("позвонить завтра в 9")]
    [InlineData("через 10 минут выключить чайник")]
    [InlineData("после обеда купить хлеб")]
    [InlineData("после включения99")]
    [InlineData("через 9000 минут после включения")]
    public void Other_words_are_left_alone(string text) => Assert.Null(StartReminders.Parse(text));

    [Fact]
    public void Switched_on_anew_or_only_started_again()
    {
        var at = new DateTime(2026, 12, 26, 9, 0, 0);
        Assert.False(StartReminders.Anew(null, at));   // the first time here, or a profile from another computer: it may have been on for hours
        Assert.False(StartReminders.Anew(at.AddMilliseconds(300), at));
        Assert.True(StartReminders.Anew(at.AddDays(-1), at));
    }

    [Fact]
    public void The_moment_of_signing_in_is_known()
    {
        var at = StartReminders.SignedInAt();
        Assert.True(at <= DateTime.Now && at > DateTime.Now.AddDays(-400));
        Assert.True(Math.Abs((StartReminders.SignedInAt() - at).TotalSeconds) < 2);   // the same each time it is asked for
    }
}
