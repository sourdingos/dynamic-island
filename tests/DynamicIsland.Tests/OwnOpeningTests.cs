using DynamicIsland.Services;
using Xunit;
using Kind = DynamicIsland.Services.OpeningClick.Kind;
using Event = DynamicIsland.Services.OpeningClick.Event;
using Replay = DynamicIsland.Services.OpeningClick.Replay;

namespace DynamicIsland.Tests;

/// <summary>What opens a see-through island: the click, and the keys.</summary>
public class OwnOpeningTests
{
    private const int Time = 400;

    /// <summary>Plays the events (in milliseconds) and tells which the window underneath got, whether the island opened and what was given back.</summary>
    private static (string Got, bool Opened, string Back) Play(OpeningClick click, params (Event E, int X, long At, bool Inside)[] events)
    {
        string got = "", back = "";
        bool opened = false;
        void Note(OpeningClick.Answer a)
        {
            opened |= a.Open;
            if (a.Back != Replay.None) back += a.Back + "@" + a.X + " ";
        }
        foreach (var (e, x, at, inside) in events)
        {
            Note(click.Late(at));
            var a = click.On(e, x, 10, at, inside);
            Note(a);
            if (!a.Take && e != Event.Move) got += e + " ";
        }
        Note(click.Late(events[^1].At + 10_000));
        return (got.Trim(), opened, back.Trim());
    }

    private static (Event, int, long, bool)[] Click(Event down, Event up, int x, long at, bool inside = true) => [(down, x, at, inside), (up, x, at + 40, inside)];

    [Fact]
    public void One_click_goes_to_the_window_underneath()
    {
        var r = Play(new(Kind.Double, Time), Click(Event.LeftDown, Event.LeftUp, 10, 0));
        Assert.Equal(("LeftDown LeftUp", false, ""), r);
    }

    [Fact]
    public void A_double_click_opens_and_the_window_gets_only_the_first()
    {
        var r = Play(new(Kind.Double, Time), [.. Click(Event.LeftDown, Event.LeftUp, 10, 0), .. Click(Event.LeftDown, Event.LeftUp, 12, 200)]);
        Assert.Equal(("LeftDown LeftUp", true, ""), r);
    }

    [Theory]
    [InlineData(12, 900, true)]     // too late
    [InlineData(60, 200, true)]     // somewhere else
    [InlineData(12, 200, false)]    // the island isn't there any more
    public void Two_clicks_that_are_no_double_click_are_the_windows(int x, long at, bool inside)
    {
        var r = Play(new(Kind.Double, Time), [.. Click(Event.LeftDown, Event.LeftUp, 10, 0), .. Click(Event.LeftDown, Event.LeftUp, x, at, inside)]);
        Assert.Equal(("LeftDown LeftUp LeftDown LeftUp", false, ""), r);
    }

    [Fact]
    public void A_click_that_began_elsewhere_does_not_count_as_the_first()
    {
        var r = Play(new(Kind.Double, Time), [.. Click(Event.LeftDown, Event.LeftUp, 10, 0, inside: false), .. Click(Event.LeftDown, Event.LeftUp, 10, 200)]);
        Assert.False(r.Opened);
    }

    [Fact]
    public void The_third_click_is_an_ordinary_one()
    {
        var click = new OpeningClick(Kind.Double, Time);
        Play(click, [.. Click(Event.LeftDown, Event.LeftUp, 10, 0), .. Click(Event.LeftDown, Event.LeftUp, 10, 150)]);
        Assert.Equal(("LeftDown LeftUp", false, ""), Play(click, Click(Event.LeftDown, Event.LeftUp, 10, 300)));
    }

    [Fact]
    public void A_right_click_opens_and_the_window_hears_nothing()
    {
        Assert.Equal(("", true, ""), Play(new(Kind.Right, Time), Click(Event.RightDown, Event.RightUp, 10, 0)));
        // left ones are not its business, and neither is one beside the island
        Assert.Equal(("LeftDown LeftUp", false, ""), Play(new(Kind.Right, Time), Click(Event.LeftDown, Event.LeftUp, 10, 0)));
        Assert.Equal(("RightDown RightUp", false, ""), Play(new(Kind.Right, Time), Click(Event.RightDown, Event.RightUp, 10, 0, inside: false)));
    }

    [Fact]
    public void A_right_click_let_go_elsewhere_opens_nothing()
    {
        var r = Play(new(Kind.Right, Time), (Event.RightDown, 10, 0, true), (Event.RightUp, 300, 200, false));
        Assert.Equal(("", false, ""), r);
    }

    [Fact]
    public void A_double_right_click_opens_and_the_window_hears_nothing()
    {
        var r = Play(new(Kind.RightDouble, Time), [.. Click(Event.RightDown, Event.RightUp, 10, 0), .. Click(Event.RightDown, Event.RightUp, 11, 200)]);
        Assert.Equal(("", true, ""), r);
    }

    [Fact]
    public void One_right_click_is_given_back_when_no_second_one_comes()
    {
        var click = new OpeningClick(Kind.RightDouble, Time);
        Assert.True(click.On(Event.RightDown, 10, 10, 0, true).Take);
        Assert.True(click.Waiting);
        Assert.True(click.On(Event.RightUp, 10, 10, 40, true).Take);
        Assert.Equal(default, click.Late(Time - 1));
        Assert.Equal(new OpeningClick.Answer(Back: Replay.Click, X: 10, Y: 10), click.Late(Time));
        Assert.False(click.Busy);
    }

    [Fact]
    public void A_right_button_held_or_dragged_is_given_back_pressed()
    {
        // held: only the press is given back, the release goes to the window by itself
        var r = Play(new(Kind.RightDouble, Time), (Event.RightDown, 10, 0, true), (Event.RightUp, 10, 900, true));
        Assert.Equal(("RightUp", false, "Press@10"), r);
        // dragged
        r = Play(new(Kind.RightDouble, Time), (Event.RightDown, 10, 0, true), (Event.Move, 13, 30, true), (Event.Move, 40, 60, true), (Event.RightUp, 90, 300, false));
        Assert.Equal(("RightUp", false, "Press@10"), r);
    }

    [Fact]
    public void Two_right_clicks_apart_are_both_given_back()
    {
        var r = Play(new(Kind.RightDouble, Time), [.. Click(Event.RightDown, Event.RightUp, 10, 0), .. Click(Event.RightDown, Event.RightUp, 80, 200)]);
        Assert.Equal(("", false, "Click@10 Click@80"), r);
    }

    [Fact]
    public void With_no_click_chosen_everything_is_the_windows() =>
        Assert.Equal(("LeftDown LeftUp LeftDown LeftUp RightDown RightUp", false, ""), Play(new(Kind.None, Time),
            [.. Click(Event.LeftDown, Event.LeftUp, 10, 0), .. Click(Event.LeftDown, Event.LeftUp, 10, 100), .. Click(Event.RightDown, Event.RightUp, 10, 200)]));

    // ------------------------------------------------------------------ the keys

    [Theory]
    [InlineData("Ctrl+Alt+O", 0x3, 0x4F)]
    [InlineData("Ctrl+Shift+Space", 0x6, 0x20)]
    [InlineData("Alt+Q", 0x1, 0x51)]
    [InlineData("F8", 0, 0x77)]
    [InlineData("Win+Alt+Num+", 0x9, 0x6B)]
    [InlineData("Ctrl+-", 0x2, 0xBD)]
    [InlineData("ctrl+alt+o", 0x3, 0x4F)]
    [InlineData("Ctrl+#173", 0x2, 173)]
    public void A_shortcut_is_read(string text, int mods, int vk) => Assert.Equal(new Hotkeys.Combo((uint)mods, (uint)vk), Hotkeys.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl")]
    [InlineData("Выключено")]
    public void Anything_else_is_no_shortcut(string? text) => Assert.Null(Hotkeys.Parse(text));

    [Fact]
    public void Every_key_has_a_name_that_reads_back()
    {
        for (uint vk = 1; vk < 256; vk++)
            for (uint mods = 0; mods < 16; mods++)
                Assert.Equal(new Hotkeys.Combo(mods, vk), Hotkeys.Parse(Hotkeys.Name(new(mods, vk))));
    }

    [Fact]
    public void Keys_for_typing_need_a_modifier()
    {
        Assert.True(Hotkeys.NeedsModifier(new(0, 0x41)));              // A
        Assert.True(Hotkeys.NeedsModifier(new(Hotkeys.Shift, 0x41)));  // a capital one
        Assert.True(Hotkeys.NeedsModifier(new(0, 0x20)));              // the space bar
        Assert.True(Hotkeys.NeedsModifier(new(0, 0x2E)));              // Delete
        Assert.False(Hotkeys.NeedsModifier(new(Hotkeys.Alt, 0x41)));
        Assert.False(Hotkeys.NeedsModifier(new(0, 0x77)));             // F8
        Assert.False(Hotkeys.NeedsModifier(new(0, 0x13)));             // Pause
        Assert.True(Hotkeys.IsModifier(0xA2) && Hotkeys.IsModifier(0x5B) && !Hotkeys.IsModifier(0x41));
    }

    [Fact]
    public void As_installed_the_cursor_over_it_changes_nothing()
    {
        var s = new Settings();
        Assert.False(s.Ghost);
        Assert.False(s.ExpandOnHover);
        Assert.False(s.YieldToCursor);
        Assert.Null(s.NewYearMode);
        Assert.Equal("Ctrl+Alt+O", s.OpenHotkey);
        Assert.NotNull(Hotkeys.Parse(s.OpenHotkey));
    }
}
