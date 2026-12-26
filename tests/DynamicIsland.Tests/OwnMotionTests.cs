using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>The way from one size to another and what is felt under the cursor: the parts of it that can be worked out; and what an older settings file brings along.</summary>
public class OwnMotionTests
{
    // ================================================================ the cursor on its way

    [Theory]
    [InlineData(0, 50, 200, 50, true)]        // straight through
    [InlineData(0, 50, 90, 50, false)]        // stops short
    [InlineData(100, 200, 160, 61, true)]     // from below, ends just inside
    [InlineData(100, 200, 160, 71, false)]
    [InlineData(0, 0, 90, 90, false)]         // past the corner
    [InlineData(150, 50, 150, 50, true)]      // stands on it
    [InlineData(0, 40, 300, 40, true)]        // along its edge
    [InlineData(0, 39, 300, 39, false)]
    public void Does_the_way_cross_the_island(double ax, double ay, double bx, double by, bool crosses) =>
        Assert.Equal(crosses, MainWindow.Crosses(new Point(ax, ay), new Point(bx, by), new Rect(100, 40, 120, 30)));

    // ================================================================ so many frames a second

    [Theory]
    [InlineData(60, 30, 30)]
    [InlineData(60, 60, 60)]
    [InlineData(144, 60, 72)]     // every other picture of such a screen: evenly, and no fewer than asked for
    [InlineData(144, 30, 29)]
    [InlineData(75, 1000, 75)]    // as the screen
    [InlineData(60, 0, 60)]
    public void Pictures_of_the_screen_taken_for_the_capsule(int screen, int rate, int drawn)
    {
        double last = -1;
        int n = 0;
        for (int i = 0; i < screen; i++)
        {
            double now = i / (double)screen;
            if (!MainWindow.Due(now - last, rate)) continue;
            last = now;
            n++;
        }
        Assert.InRange(n, drawn - 1, drawn + 1);
    }

    // ================================================================ the ready shadow

    [Fact]
    public void Radii_that_look_the_same_have_one_picture()
    {
        var c = Colors.Black;
        Assert.Equal(SoftShadow.LookOf(31.2, 34, 9, c, 0.5), SoftShadow.LookOf(32, 34, 9, c, 0.501));
        Assert.NotEqual(SoftShadow.LookOf(18, 34, 9, c, 0.5), SoftShadow.LookOf(32, 34, 9, c, 0.5));
        Assert.Equal(60, SoftShadow.LookOf(400, 34, 9, c, 0.5).Radius);
        var look = SoftShadow.LookOf(32, 34, 9, c, 0.5);
        Assert.True(SoftShadow.Fits(700, 400, look));
        Assert.False(SoftShadow.Fits(200, 36, look));   // a pill: no room for the corners with their blur
    }

    // ================================================================ what an older file brings along

    [Fact]
    public void An_older_settings_file()
    {
        var s = new Settings { OwnVersion = 7, FastAnimations = true, ExpandOnHover = true };
        s.BringOwn();
        Assert.Equal((130, Settings.CurrentOwn, true), (s.AnimationSpeed, s.OwnVersion, s.ExpandOnHover));   // what was chosen in 6 and 7 stays
        s.AnimationSpeed = 100;
        s.BringOwn();
        Assert.Equal(100, s.AnimationSpeed);   // once only
        var old = new Settings { OwnVersion = 5, ExpandOnHover = true, YieldToCursor = true };
        old.BringOwn();
        Assert.Equal((false, false, 100), (old.ExpandOnHover, old.YieldToCursor, old.AnimationSpeed));
        // edited by hand
        var odd = new Settings { AnimationSpeed = 9000, AnimationBounce = -5, GameSpan = "decade", MangaOff = null!, ShelfLook = null! };
        odd.BringOwn();
        Assert.Equal((250, 0, "week"), (odd.AnimationSpeed, odd.AnimationBounce, odd.GameSpan));
        Assert.Empty(odd.MangaOff);
        Assert.Empty(odd.ShelfLook);
    }

    /// <summary>own.9 comes without a shadow, motion and playing along, with 30 pictures a second on the capsule: over what an older file holds, once, and nothing else of it is touched.</summary>
    [Fact]
    public void Four_settings_come_with_own_9()
    {
        static (bool, int, string?, bool) Four(Settings s) => (s.ShowShadow, s.CapsuleFps, s.MotionLevel, s.Reactive);
        Assert.Equal((false, 30, "off", false), Four(new Settings()));
        foreach (int version in new[] { 0, 5, 8 })
        {
            var his = new Settings
            {
                OwnVersion = version, ShowShadow = true, CapsuleFps = 1000, MotionLevel = "full", Reactive = true,
                AnimationSpeed = 170, AnimationBounce = 40, LiquidWaves = true, MusicWaves = false, Aura = "ocean", Backdrop = "rain", Decor = "leaves", Character = "rat", Roundness = 40, IdleOpacity = 60,
            };
            var was = System.Text.Json.JsonSerializer.SerializeToNode(his)!.AsObject();
            his.BringOwn();
            Assert.Equal((false, 30, "off", false), Four(his));
            var now = System.Text.Json.JsonSerializer.SerializeToNode(his)!.AsObject();
            string[] changed = [.. now.Where(p => !System.Text.Json.Nodes.JsonNode.DeepEquals(p.Value, was[p.Key])).Select(p => p.Key).Order()];
            string[] expected = ["CapsuleFps", "MotionLevel", "OwnVersion", "Reactive", "ShowShadow"];
            Assert.Equal(expected, changed);
            // what is chosen from here on stays
            (his.ShowShadow, his.CapsuleFps, his.MotionLevel, his.Reactive) = (true, 60, "calm", true);
            his.BringOwn();
            Assert.Equal((true, 60, "calm", true), Four(his));
        }
    }
}
