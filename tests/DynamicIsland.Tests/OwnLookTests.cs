using System.Windows.Media;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>The plates by the user's two sliders: at 0 the theme's own look, to the byte.</summary>
public class OwnLookTests
{
    private static readonly Color Black = Colors.Black, Ocean = Color.FromRgb(0x0F, 0x2A, 0x44);

    /// <summary>What is seen: the plate over what lies under it.</summary>
    private static double Seen(Color plate, byte under) => (plate.R * plate.A + under * (255 - plate.A)) / 255.0;

    [Theory]
    [InlineData(true, 0x1E)]
    [InlineData(true, 0x0C)]
    [InlineData(true, 0x30)]
    [InlineData(false, 0xE8)]
    [InlineData(false, 0xA8)]
    public void Untouched_a_plate_is_the_themes_own(bool dark, byte alpha) =>
        Assert.Equal(Color.FromArgb(alpha, 255, 255, 255), new TileLook().Plate(Ocean, dark, alpha / 255.0));

    [Fact]
    public void Lighter_and_darker_go_the_way_they_say()
    {
        double was = -1;
        for (int light = -100; light <= 100; light += 10)
        {
            double now = Seen(new TileLook(light).Plate(Black, true, 0x1E / 255.0), 0);
            Assert.True(now > was, $"{light}: {now} after {was}");
            was = now;
        }
        Assert.Equal(0, Seen(new TileLook(-100).Plate(Black, true, 0x1E / 255.0), 0), 0.5);
        // white text still reads on the lightest one, dense or not
        foreach (int clear in new[] { 0, -50, -100 }) Assert.InRange(Seen(new TileLook(100, clear).Plate(Black, true, 0x30 / 255.0), 0), 60, 110);
        // on a light island: grey to white, dark text reads on both
        Assert.InRange(Seen(new TileLook(-100).Plate(Colors.White, false, 0xE8 / 255.0), 0xF6), 175, 200);
        Assert.Equal(255, new TileLook(100).Plate(Colors.White, false, 0xA8 / 255.0).A);
    }

    [Fact]
    public void A_dense_plate_hides_what_is_under_it_and_a_clear_one_is_gone()
    {
        foreach (var dark in new[] { true, false })
        {
            Assert.Equal(255, new TileLook(0, -100).Plate(Ocean, dark, 0x0C / 255.0).A);
            Assert.Equal(0, new TileLook(0, 100).Plate(Ocean, dark, 0xE8 / 255.0).A);
            Assert.Equal(0, new TileLook(50, 100).Rim(Colors.White).A);
            int was = 256;
            for (int clear = -100; clear <= 100; clear += 10)
            {
                int a = new TileLook(0, clear).Plate(Ocean, dark, 0x1E / 255.0).A;
                Assert.True(a < was, $"{dark} {clear}: {a} after {was}");
                was = a;
            }
        }
        // on the plain island a dense plate is about as light as the clear one was, and of the island's colour
        var solid = new TileLook(0, -100).Plate(Ocean, true, 0x1E / 255.0);
        Assert.InRange(Seen(solid, 0) - Seen(new TileLook().Plate(Ocean, true, 0x1E / 255.0), Ocean.R), 0, 20);
        Assert.True(solid.B > solid.R);
    }

    [Fact]
    public void Quiet_text_gets_clearer_as_the_plate_comes_nearer_to_it()
    {
        var grey = Color.FromRgb(0xB4, 0xB4, 0xBA);
        Assert.Equal(grey, new TileLook().Quiet(grey, true));
        Assert.Equal(grey, new TileLook(-80).Quiet(grey, true));
        Assert.True(new TileLook(100).Quiet(grey, true).R > 0xDC);
        Assert.True(new TileLook(-100).Quiet(Color.FromRgb(0x5E, 0x5E, 0x64), false).R < 0x38);
    }

    [Fact]
    public void Buttons_on_a_plate_stay_when_it_goes()
    {
        var own = Color.FromArgb(0x26, 255, 255, 255);
        Assert.Equal(own, new TileLook().Chip(own, true));
        Assert.Equal(own, new TileLook(0, 100).Chip(own, true));
        Assert.True(new TileLook(60).Chip(own, true).A > own.A);
        Assert.True(new TileLook(-100).Chip(own, true).A >= own.A / 2 - 1);
    }

    [Fact]
    public void A_plate_of_its_own_colour_is_that_colour_and_text_reads_on_it()
    {
        var text = (Dark: 1.0, Light: WallpaperLayout.Luminance(Color.FromRgb(0x1C, 0x1C, 0x1E)));
        foreach (var hex in new[] { "#30D158", "#0A84FF", "#FFD60A", "#FFFFFF", "#000000", "#FF375F" })
        {
            var tone = Theme.Parse(hex)!.Value;
            foreach (bool dark in new[] { true, false })
            {
                Assert.Equal(new TileLook().Plate(Ocean, dark, 0x1E / 255.0), new TileLook(0, 0, tone, 0).Plate(Ocean, dark, 0x1E / 255.0));   // none of it taken: the theme's own
                var c = new TileLook(0, -100, tone, 100).Plate(Ocean, dark, 0x1E / 255.0);
                Assert.Equal(255, c.A);
                Assert.True(WallpaperLayout.Contrast(WallpaperLayout.Luminance(c), dark ? text.Dark : text.Light) >= 3.9, $"{hex} {(dark ? "dark" : "light")}: {c}");
                var (h, s, _) = ColorTools.ToHsv(tone);
                var (h2, s2, _) = ColorTools.ToHsv(c);
                if (s > 0.2 && s2 > 0.05) Assert.True(Math.Abs((h - h2 + 540) % 360 - 180) < 12, $"{hex}: hue {h:0} became {h2:0}");
            }
        }
    }

    [Fact]
    public void The_more_of_the_colour_the_nearer_to_it()
    {
        var blue = Theme.Parse("#0A84FF")!.Value;
        double was = -1;
        for (int tint = 0; tint <= 100; tint += 10)
        {
            var c = new TileLook(0, 0, blue, tint).Plate(Black, true, 0x1E / 255.0);
            double now = Seen(c, 0) >= 0 ? (c.B - c.R) * c.A / 255.0 : 0;
            Assert.True(now > was, $"{tint}: {now} after {was}");
            was = now;
        }
        Assert.Equal(0, new TileLook(0, 100, blue, 80).Plate(Black, true, 0.1).A);   // no plates: none of any colour either
    }
}
