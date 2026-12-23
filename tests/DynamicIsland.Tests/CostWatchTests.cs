using DynamicIsland.Services;
using Xunit;
using static DynamicIsland.Services.CostWatch.Verdict;

namespace DynamicIsland.Tests;

/// <summary>Own: what goes on by itself is stopped only when it is really what keeps the processor busy.</summary>
public class CostWatchTests
{
    [Fact]
    public void Light_enough_it_goes_on_for_ever()
    {
        var w = new CostWatch();
        for (int i = 0; i < 100; i++) Assert.Equal(GoOn, w.Look(0.2));
    }

    [Fact]
    public void A_short_burst_is_no_reason()
    {
        var w = new CostWatch();
        for (int round = 0; round < 5; round++)
        {
            Assert.Equal(GoOn, w.Look(2)); Assert.Equal(GoOn, w.Look(2)); Assert.Equal(GoOn, w.Look(2));
            Assert.Equal(GoOn, w.Look(0.1));   // it was something else, and it is over
        }
    }

    [Fact]
    public void Too_dear_four_times_running_it_is_tried_without_and_stopped()
    {
        var w = new CostWatch();
        Assert.Equal([GoOn, GoOn, GoOn, TryWithout], [w.Look(1.6), w.Look(1.8), w.Look(1.7), w.Look(1.7)]);
        Assert.Equal(TooDear, w.Look(0.1));
        Assert.Equal(1.7, w.Weighed.With, 3);
        Assert.Equal(0.1, w.Weighed.Without, 3);
    }

    [Fact]
    public void Without_it_just_as_busy_it_is_not_to_blame_and_is_left_alone_from_then_on()
    {
        var w = new CostWatch();
        for (int i = 0; i < 4; i++) w.Look(1.2);
        Assert.Equal(NotToBlame, w.Look(1.1));
        for (int i = 0; i < 20; i++) Assert.Equal(GoOn, w.Look(3));
    }
}
