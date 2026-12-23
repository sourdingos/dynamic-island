using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Home's grid, the order of what is on it, and the sites beside the programs.</summary>
public class OwnHomeTests
{
    // ---------------------------------------------------------------- the board

    private static readonly Dictionary<string, (int, int)> Cells = new() { ["Music"] = (5, 1), ["Weather"] = (3, 1), ["S"] = (2, 2), ["M"] = (4, 2), ["T"] = (2, 4), ["L"] = (4, 4), ["i"] = (1, 1), ["w"] = (2, 1) };
    private static (int, int) Size(string key) => Cells[key.TrimEnd('1', '2', '3', '4', '5', '6', '7', '8', '9')];
    private static HomeBoard.Kind KindOf(string key) => key[0] switch { '-' => HomeBoard.Kind.Across, '?' => HomeBoard.Kind.Guest, _ => HomeBoard.Kind.Tile };
    private static HomeBoard Board(string order, Dictionary<string, int[]>? kept = null) => HomeBoard.Of(order.Split(' '), KindOf, Size, kept ?? [], k => k is "Music" or "Weather");
    /// <summary>"0:M@4,0" the band, the tile, its column and row; those that fill as wide as they are seen.</summary>
    private static string Told(HomeBoard b) => string.Join(" ", b.Bands.SelectMany((x, i) => (x.Head.Length > 0 ? new[] { x.Head } : []).Concat(x.Shown().OrderBy(t => t.Row).ThenBy(t => t.Col).Select(t => $"{i}:{t.Key}@{t.Col},{t.Row}" + ((t.Cols, t.Rows) == Size(t.Key) ? "" : $"={t.Cols}x{t.Rows}")))));
    private static void Sound(HomeBoard b)
    {
        Assert.Equal("", b.Bands[0].Head);
        Assert.All(b.Bands.Skip(1), x => Assert.NotEqual("", x.Head));
        foreach (var band in b.Bands)
            foreach (var seen in new[] { band.Tiles, band.Shown() })
            {
                Assert.All(seen, t => { Assert.InRange(t.Col, 0, 7); Assert.InRange(t.Right, 1, 8); Assert.True(t.Row >= 0); });
                for (int i = 0; i < seen.Count; i++) for (int j = 0; j < i; j++) Assert.False(seen[i].Meets(seen[j]), Told(b));
            }
    }

    [Fact]
    public void Home_as_it_always_was()
    {
        Assert.Equal("-a 1:Music@0,0 1:Weather@5,0 -b", Told(Board("-a Music Weather ?missed -b")));
        // never changed, a tile takes the first free place; a small one slips into the hole a tall one leaves
        Assert.Equal("0:M1@0,0 0:S1@4,0 0:S2@6,0 0:M2@0,2", Told(Board("M1 S1 S2 M2")));
        Assert.Equal("0:T@0,0 0:M@2,0 0:S1@6,0 0:S2@2,2", Told(Board("T M S1 S2")));
        Assert.Equal("0:S1@0,0 -a 1:S2@0,0 -b", Told(Board("S1 -a S2 -b")));
    }

    [Fact]
    public void A_strip_takes_the_free_cells_to_its_right_and_gives_them_back()
    {
        Assert.Equal("0:Music@0,0=8x1", Told(Board("Music")));
        Assert.Equal("0:S1@0,0 0:Music@2,0=6x1 0:Weather@2,1=6x1", Told(Board("S1 Music Weather")));
        // a tile put where it had only spread to: the strip draws back, nobody is moved
        var b = Board("Music i").Move("i", 0, 6, 0);
        Assert.Equal("0:Music@0,0=6x1 0:i@6,0", Told(b));
        // its own size is its own: it spreads no more
        Assert.Equal("0:Music@0,0=4x1 0:i@6,0", Told(b.Resize("Music", 4, 1)));
    }

    [Fact]
    public void A_tile_goes_where_it_is_put_and_only_those_under_it_move()
    {
        var b = Board("S1 S2 S3 S4 M1");
        Assert.Equal("0:S1@0,0 0:S2@2,0 0:S3@4,0 0:S4@6,0 0:M1@0,2", Told(b));
        // to a free place, a hole stays behind it
        Assert.Equal("0:S2@2,0 0:S3@4,0 0:S4@6,0 0:M1@0,2 0:S1@5,2", Told(b.Move("S1", 0, 5, 2)));
        // onto another of its size: they change places
        Assert.Equal("0:S3@0,0 0:S2@2,0 0:S1@4,0 0:S4@6,0 0:M1@0,2", Told(b.Move("S1", 0, 4, 0)));
        // a wide one onto two small ones: they go into the room it left
        Assert.Equal("0:M1@0,0 0:S3@4,0 0:S4@6,0 0:S1@0,2 0:S2@2,2", Told(b.Move("M1", 0, 0, 0)));
        // past the last row, past the edge: no further than there is something to stand on
        Assert.Equal("0:S2@2,0 0:S3@4,0 0:S4@6,0 0:M1@0,2 0:S1@6,4", Told(b.Move("S1", 0, 9, 40)));
    }

    [Fact]
    public void Another_size_pushes_away_only_what_is_in_its_way()
    {
        var b = Board("S1 S2 S3 S4");
        Assert.Equal("0:S1@0,0=3x2 0:S3@4,0 0:S4@6,0 0:S2@2,2", Told(b.Resize("S1", 3, 2)));
        // at the right edge it grows to the left
        Assert.Equal("0:S1@0,0 0:S2@2,0 0:S4@4,0=4x3 0:S3@2,2", Told(b.Resize("S4", 4, 3)));
        Assert.Equal("0:S1@0,0=8x12", Told(Board("S1").Resize("S1", 40, 40)));
    }

    [Fact]
    public void Kept_places_are_kept_and_a_new_tile_takes_a_hole()
    {
        var b = Board("S1 S2 S3").Move("S2", 0, 4, 1).Tidy();
        var again = HomeBoard.Of(b.Order(), KindOf, Size, b.Places(), _ => false);
        Assert.Equal(Told(b), Told(again));
        Assert.Equal("0:S1@0,0 0:S4@2,0 0:S2@4,1 0:S3@4,3", Told(HomeBoard.Of(["S1", "S2", "S3", "S4"], KindOf, Size, new Dictionary<string, int[]> { ["S1"] = [0, 0], ["S2"] = [4, 1], ["S3"] = [4, 3] }, _ => false)));
        // two said to stand in one place (a file written by hand): the second finds another
        Sound(HomeBoard.Of(["S1", "S2"], KindOf, Size, new Dictionary<string, int[]> { ["S1"] = [3, 0], ["S2"] = [4, 1, 99, -2] }, _ => false));
    }

    [Fact]
    public void Blocks_across_part_Home_and_can_be_taken_elsewhere()
    {
        var b = Board("-a S1 S2 M1 -b S3");
        Assert.Equal("-a 1:S1@0,0 1:S2@2,0 1:M1@4,0 -b 2:S3@0,0", Told(b));
        // to the top: what it stood over goes on under the band above it
        Assert.Equal("-b -a 2:S1@0,0 2:S2@2,0 2:M1@4,0 2:S3@0,2", Told(b.MoveAcross("-b", 0, 0)));
        // between two rows, never through a tile
        var rows = Board("-a M1 M2 T1 S1 -b");
        Assert.Equal("-a 1:M1@0,0 1:M2@4,0 1:T1@0,2 1:S1@2,2 -b", Told(rows));
        Assert.Equal("-a 1:M1@0,0 1:M2@4,0 -b 2:T1@0,0 2:S1@2,0", Told(rows.MoveAcross("-b", 1, 2)));
        Assert.Equal("-a 1:M1@0,0 1:M2@4,0 -b 2:T1@0,0 2:S1@2,0", Told(rows.MoveAcross("-b", 1, 3)));
        // a guest has a place without parting anything
        var g = Board("S1 S2 ?n S3 M1 M2");
        Assert.Equal(["S1", "S2", "S3", "?n", "M1", "M2"], g.MoveAcross("?n", 0, 2).Order());
        Assert.Single(g.Bands);
    }

    [Fact]
    public void Empty_rows_close_up_and_holes_only_when_asked()
    {
        var b = Board("S1 S2 M1").Move("S1", 0, 6, 2);
        Assert.Equal("0:S2@2,0 0:M1@4,0 0:S1@6,2", Told(b.Tidy()));
        Assert.Equal("0:S2@0,0 0:M1@2,0 0:S1@6,0", Told(b.Close()));
        Assert.Equal("0:S1@0,0", Told(HomeBoard.Of(["S1"], KindOf, Size, new Dictionary<string, int[]> { ["S1"] = [0, 7] }, _ => false).Tidy()));
    }

    [Fact]
    public void A_block_is_taken_apart_and_put_together_where_it_stood()
    {
        var b = Board("S1 -a Music Weather -b");
        var parts = b.Split("-a", [("w1", 2, 1), ("w2", 2, 1), ("w3", 2, 1), ("i1", 1, 1), ("i2", 1, 1), ("i3", 1, 1)]);
        Assert.Equal("0:S1@0,0 0:w1@0,2 0:w2@2,2 0:w3@4,2 0:i1@6,2 0:i2@7,2 0:i3@0,3 0:Music@0,4 0:Weather@5,4 -b", Told(parts));
        Assert.Equal("0:S1@0,0 -a 1:Music@0,0 1:Weather@5,0 -b", Told(parts.Gather(k => k[0] is 'w' or 'i', "-a").Tidy()));
    }

    [Fact]
    public void Whatever_is_done_no_two_tiles_meet_and_none_is_lost()
    {
        var rnd = new Random(5);
        string[] kinds = ["S", "M", "T", "L", "i", "w"];
        for (int round = 0; round < 120; round++)
        {
            var keys = Enumerable.Range(1, rnd.Next(1, 9)).Select(i => kinds[rnd.Next(kinds.Length)] + i).ToList();
            keys.Insert(rnd.Next(keys.Count + 1), "Music"); keys.Insert(rnd.Next(keys.Count + 1), "-a"); keys.Insert(rnd.Next(keys.Count + 1), "?g"); keys.Insert(rnd.Next(keys.Count + 1), "-b");
            var b = Board(string.Join(" ", keys));
            Sound(b);
            for (int step = 0; step < 25; step++)
            {
                var key = keys[rnd.Next(keys.Count)];
                b = key[0] is '-' or '?' ? b.MoveAcross(key, rnd.Next(4), rnd.Next(9)) : rnd.Next(3) == 0 ? b.Resize(key, rnd.Next(1, 9), rnd.Next(1, 5)) : b.Move(key, rnd.Next(4), rnd.Next(9), rnd.Next(12));
                if (rnd.Next(4) == 0) b = b.Tidy();
                if (rnd.Next(25) == 0) b = b.Close();
                Sound(b);
                Assert.Equal(keys.Order(), b.Order().Order());
                var again = HomeBoard.Of(b.Order(), KindOf, Size, b.Places(), k => k == "Music");
                Assert.Equal(Told(b), Told(again));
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
