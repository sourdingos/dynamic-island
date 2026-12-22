using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Home's grid, the order of what is on it, and the sites beside the programs.</summary>
public class OwnHomeTests
{
    private static readonly (int, int) Full = (0, 0), S = (2, 2), M = (4, 2), T = (2, 4), L = (4, 4), Music = (5, 1), Weather = (3, 1);

    private static string Places(params (int, int)[] tiles) => Places(false, tiles);
    private static string Places(bool strips, params (int, int)[] tiles) => string.Join(" ", HomeLayout.Pack(tiles, strips ? i => tiles[i].Item2 == 1 : null)
        .Select(s => s.Rows == 0 ? $"{s.Band}:-" : $"{s.Band}:{s.Col},{s.Row}x{s.Cols}"));

    [Fact]
    public void Home_as_it_always_was() => Assert.Equal("0:- 1:0,0x5 1:5,0x3 2:-", Places(Full, Music, Weather, Full));

    [Fact]
    public void Tiles_take_the_first_free_place()
    {
        Assert.Equal("0:0,0x4 0:4,0x2 0:6,0x2 0:0,2x4", Places(M, S, S, M));
        // a small one slips into the hole a tall one leaves
        Assert.Equal("0:0,0x2 0:2,0x4 0:6,0x2 0:2,2x2", Places(T, M, S, S));
        Assert.Equal("0:0,0x4 0:4,0x4 0:4,2x2", Places(L, M, S));
    }

    [Fact]
    public void What_comes_after_a_wide_block_stands_below_it() => Assert.Equal("0:0,0x2 1:- 2:0,0x2 3:- 4:-", Places(S, Full, S, Full, Full));

    [Fact]
    public void A_strip_takes_the_free_cells_to_its_right()
    {
        Assert.Equal("0:0,0x8", Places(true, Music));
        Assert.Equal("0:0,0x5 0:5,0x3", Places(true, Music, Weather));
        Assert.Equal("0:0,0x2 0:2,0x6 0:2,1x3 0:5,1x2", Places(true, S, Music, Weather, S));
        Assert.Equal("0:0,0x8 1:- 2:0,0x8", Places(true, Weather, Full, Music));
    }

    [Fact]
    public void No_two_tiles_ever_overlap()
    {
        var rnd = new Random(5);
        (int, int)[] kinds = [S, M, T, L, Music, Weather, (6, 4), (4, 6), Full];
        for (int round = 0; round < 200; round++)
        {
            var tiles = Enumerable.Range(0, rnd.Next(1, 14)).Select(_ => kinds[rnd.Next(kinds.Length)]).ToList();
            var slots = HomeLayout.Pack(tiles, i => tiles[i].Item2 == 1);
            Assert.Equal(tiles.Count, slots.Count);
            var taken = new HashSet<(int, int, int)>();
            foreach (var s in slots)
            {
                Assert.InRange(s.Col + s.Cols, 1, HomeLayout.Columns);
                if (s.Rows == 0) { Assert.True(taken.Add((s.Band, -1, -1))); continue; }
                for (int x = s.Col; x < s.Col + s.Cols; x++) for (int y = s.Row; y < s.Row + s.Rows; y++) Assert.True(taken.Add((s.Band, x, y)));
            }
        }
    }

    [Fact]
    public void The_order_from_before_the_widgets_is_kept()
    {
        Assert.Equal(HomeLayout.Blocks, HomeLayout.Order(null, null, false, []));
        Assert.Equal(["ActionsGrid", "HomeWeather", "HomeMusic", "ClaudePlanTile", "HomeMissed", "HomeApps"], HomeLayout.Order(null, null, true, []));
        // the user had moved the apps to the top, and the weather before the music
        Assert.Equal(["HomeApps", "ActionsGrid", "HomeWeather", "HomeMusic", "ClaudePlanTile", "HomeMissed"],
            HomeLayout.Order(null, ["HomeApps", "ActionsGrid", "HomeStrips", "ClaudePlanTile", "HomeMissed"], true, []));
    }

    [Fact]
    public void A_new_widget_comes_after_the_last_tile_and_one_taken_away_is_forgotten()
    {
        Assert.Equal(["ActionsGrid", "HomeMusic", "HomeWeather", "w:notes", "ClaudePlanTile", "HomeMissed", "HomeApps"], HomeLayout.Order(null, null, false, ["w:notes"]));
        var kept = new List<string> { "w:clock", "ActionsGrid", "HomeMusic", "HomeWeather", "w:notes", "HomeApps", "ClaudePlanTile", "HomeMissed" };
        Assert.Equal(["w:clock", "ActionsGrid", "HomeMusic", "HomeWeather", "w:notes", "w:todo", "HomeApps", "ClaudePlanTile", "HomeMissed"], HomeLayout.Order(kept, null, false, ["w:clock", "w:notes", "w:todo"]));
        Assert.Equal(["w:clock", "ActionsGrid", "HomeMusic", "HomeWeather", "HomeApps", "ClaudePlanTile", "HomeMissed"], HomeLayout.Order(kept, null, false, ["w:clock"]));
        // a block missing from a kept order (written by hand, or by an older version) finds its place
        Assert.Equal(["ActionsGrid", "HomeMusic", "HomeWeather", "ClaudePlanTile", "HomeMissed", "HomeApps"], HomeLayout.Order(["HomeMusic", "HomeApps"], null, false, []).OrderBy(k => Array.IndexOf(HomeLayout.Blocks, k)));
    }

    [Fact]
    public void A_button_of_its_own_stands_among_the_widgets()
    {
        Assert.Equal(["ActionsGrid", "HomeMusic", "HomeWeather", "w:notes", "a:region", "ClaudePlanTile", "HomeMissed", "HomeApps"], HomeLayout.Order(null, null, false, ["w:notes", "a:region"]));
        // the block taken apart: its buttons where it stood, the next one after the last tile
        var kept = new List<string> { "a:region", "a:qr", "ActionsGrid", "HomeMusic", "HomeWeather", "ClaudePlanTile", "HomeMissed", "HomeApps" };
        Assert.Equal(["a:region", "a:qr", "ActionsGrid", "HomeMusic", "HomeWeather", "a:mic", "ClaudePlanTile", "HomeMissed", "HomeApps"], HomeLayout.Order(kept, null, false, ["a:region", "a:qr", "a:mic"]));
        // three with their names and two icons fill a row of eight
        Assert.Equal("0:0,0x2 0:2,0x2 0:4,0x2 0:6,0x1 0:7,0x1 0:0,1x5", Places((2, 1), (2, 1), (2, 1), (1, 1), (1, 1), Music));
    }

    [Theory]
    [InlineData("ya.ru", "https://ya.ru")]
    [InlineData("  music.yandex.ru/home ", "https://music.yandex.ru/home")]
    [InlineData("https://mail.google.com/mail/u/0/#inbox", "https://mail.google.com/mail/u/0/#inbox")]
    [InlineData("http://192.168.0.1.nip.io:8080/", "http://192.168.0.1.nip.io:8080/")]
    [InlineData("яндекс.рф", "https://яндекс.рф")]
    public void An_address_is_recognised(string typed, string address) => Assert.Equal(address, SiteLinks.AddressFrom(typed));

    [Theory]
    [InlineData("")]
    [InlineData("chrome")]
    [InlineData("notepad.exe")]
    [InlineData("report.docx")]
    [InlineData("visual studio 2026")]
    [InlineData("3.14")]
    [InlineData("file:///C:/Windows")]
    [InlineData("javascript:alert(1)")]
    public void A_name_or_a_file_is_not_an_address(string typed) => Assert.Null(SiteLinks.AddressFrom(typed));

    [Fact]
    public void A_site_has_a_name_a_letter_and_always_the_same_colours()
    {
        Assert.Equal("youtube.com", SiteLinks.NameOf("https://www.youtube.com/feed/subscriptions"));
        Assert.Equal("Y", SiteLinks.Badge("https://www.youtube.com/").Letter);
        Assert.Equal(SiteLinks.Badge("https://vk.com/feed"), SiteLinks.Badge("https://vk.com/im"));
        Assert.True(SiteLinks.IsSite("https://vk.com/"));
        Assert.False(SiteLinks.IsSite(@"C:\Windows\explorer.exe"));
        Assert.False(SiteLinks.IsSite("shell:AppsFolder\\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"));
    }
}
