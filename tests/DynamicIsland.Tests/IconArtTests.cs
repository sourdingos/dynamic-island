using System.Windows.Media;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Own: which icons can be a whole circle, and which are only laid on one.</summary>
public class IconArtTests
{
    /// <summary>A picture of 64 × 64 with the colour where asked, empty elsewhere.</summary>
    private static byte[] Draw(Func<double, double, bool> there, Color c)
    {
        var px = new byte[64 * 64 * 4];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                if (there(x + 0.5, y + 0.5)) { int i = (y * 64 + x) * 4; (px[i], px[i + 1], px[i + 2], px[i + 3]) = (c.B, c.G, c.R, 255); }
        return px;
    }

    private static readonly Color Blue = Color.FromRgb(0x20, 0x90, 0xF0);

    [Fact]
    public void A_square_with_empty_edges_round_it_is_found_and_fills_the_circle()
    {
        var s = IconArt.Read(Draw((x, y) => x is > 8 and < 56 && y is > 8 and < 56, Blue), 64, 64);
        Assert.Equal((8, 8, 48, 48), (s.Box.X, s.Box.Y, s.Box.Width, s.Box.Height));
        Assert.True(s.Solid);
        Assert.True(s.Main.B > 200 && s.Main.R < 60, s.Main.ToString());   // not darkened by the empty pixels
    }

    [Fact]
    public void A_disc_fills_it_too_and_a_ring_or_a_letter_does_not()
    {
        Assert.True(IconArt.Read(Draw((x, y) => (x - 32) * (x - 32) + (y - 32) * (y - 32) < 30 * 30, Blue), 64, 64).Solid);
        Assert.False(IconArt.Read(Draw((x, y) => ((x - 32) * (x - 32) + (y - 32) * (y - 32)) is < 30 * 30 and > 18 * 18, Blue), 64, 64).Solid);
        Assert.False(IconArt.Read(Draw((x, y) => x is > 26 and < 38 || y is > 8 and < 20, Blue), 64, 64).Solid);
        Assert.False(IconArt.Read(Draw((x, y) => y is > 20 and < 44, Blue), 64, 64).Solid);   // a wide one would be stretched
        Assert.False(IconArt.Read(new byte[64 * 64 * 4], 64, 64).Solid);
    }

    [Fact]
    public void A_letter_is_not_lost_on_a_circle_of_its_own_colour()
    {
        foreach (var c in new[] { Blue, Color.FromRgb(0xFF, 0x9F, 0x0A), Color.FromRgb(0x20, 0x20, 0x28), Colors.White })
        {
            var s = IconArt.Read(Draw((x, y) => x is > 26 and < 38 || y is > 8 and < 20, c), 64, 64);
            Assert.True(WallpaperLayout.Contrast(WallpaperLayout.Luminance(s.Main), WallpaperLayout.Luminance(IconArt.Behind(s))) > 2.5, $"{c}: {IconArt.Behind(s)}");
        }
    }

    [Fact]
    public void What_is_written_on_a_colour_can_be_read()
    {
        Assert.Equal(Colors.White, IconArt.InkOn(Color.FromRgb(0x0A, 0x84, 0xFF)));
        Assert.Equal(Colors.White, IconArt.InkOn(Colors.Black));
        Assert.NotEqual(Colors.White, IconArt.InkOn(Color.FromRgb(0xFF, 0xD6, 0x0A)));
        Assert.NotEqual(Colors.White, IconArt.InkOn(Colors.White));
    }
}
