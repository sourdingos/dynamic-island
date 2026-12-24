using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Covers of games: what the shops keep of them, what the open pages answer, which of it is the same game, and how a banner becomes a cover.</summary>
public class GameCoversTests
{
    /// <summary>An internet of our own: by a part of the address, what is said; a picture for whatever ends like one.</summary>
    private sealed class Net(params (string Part, string Says)[] all) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop)
        {
            var url = Uri.UnescapeDataString(ask.RequestUri!.ToString());
            lock (Asked) Asked.Add(url);
            if (all.Any(a => a.Says == "down" && url.Contains(a.Part))) throw new HttpRequestException("no way there");
            if (url.Contains("gone")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            foreach (var (part, says) in all)
                if (url.Contains(part)) return Task.FromResult(says == "500" ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : new(HttpStatusCode.OK) { Content = new StringContent(says) });
            if (!url.EndsWith(".jpg") && !url.EndsWith(".png")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            var c = new ByteArrayContent(Encoding.UTF8.GetBytes(url)); c.Headers.ContentType = new("image/jpeg");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = c });
        }
    }

    private static string From(byte[]? picture) => picture == null ? "" : Encoding.UTF8.GetString(picture);

    [Theory]
    [InlineData("The Witcher® 3: Wild Hunt - Complete Edition", "Witcher III Wild Hunt", true)]
    [InlineData("Path of Exile 2", "Path of Exile", false)]
    [InlineData("PATH OF EXILE™ 2", "Path of Exile II", true)]
    [InlineData("League of Legends", "Convergence: A League of Legends Story", false)]
    [InlineData("Divinity: Original Sin 2 - Definitive Edition", "Divinity Original Sin 2", true)]
    [InlineData("Мир танков", "Мир Танков", true)]
    [InlineData("The Game", "The Edition", false)]
    [InlineData("", "", false)]
    public void Is_it_the_same_game(string a, string b, bool same) => Assert.Equal(same, GameCovers.SameGame(a, b));

    private const string SteamFound = """{"total":2,"items":[{"type":"app","name":"Moonlit Watch: Prologue","id":111,"tiny_image":"x"},{"type":"app","name":"Moonlit Watch","id":222,"platforms":{"windows":true}}]}""";
    private const string SteamItems = """{"response":{"store_items":[{"item_type":0,"id":222,"success":1,"name":"Moonlit Watch","appid":222,"assets":{"asset_url_format":"steam/apps/222/${FILENAME}?t=17","library_capsule":"ab12/library_capsule.jpg","library_capsule_2x":"ab12/library_capsule_2x.jpg","header":"ab12/header.jpg"}},{"id":111,"appid":111,"success":1}]}}""";

    [Fact]
    public async Task Steam_is_asked_by_name_and_only_the_very_same_is_taken()
    {
        var net = new Net(("storesearch", SteamFound), ("GetItems", SteamItems.Replace("?t=17", "")));
        using var c = new GameCovers(net);
        var got = await c.FirstAsync(new Game { Name = "Moonlit Watch", Shop = "epic", Launch = "com.epicgames.launcher://apps/x" }, online: true, default);
        Assert.Equal("https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/222/ab12/library_capsule.jpg", From(got));
        Assert.Contains(net.Asked, u => u.Contains("term=Moonlit Watch"));
        Assert.DoesNotContain(net.Asked, u => u.Contains("gog.com") || u.Contains("wikipedia"));   // found: nobody else is troubled
        // nobody is asked where it isn't wished
        var quiet = new Net(("storesearch", SteamFound));
        using var q = new GameCovers(quiet);
        Assert.Null(await q.FirstAsync(new Game { Name = "Moonlit Watch" }, online: false, default));
        Assert.Empty(quiet.Asked);
    }

    [Fact]
    public async Task A_picture_with_a_name_of_its_own_unknown_the_old_address_is_tried()
    {
        using var c = new GameCovers(new Net(("storesearch", SteamFound), ("GetItems", "500")));
        Assert.EndsWith("/steam/apps/222/library_600x900.jpg", From(await c.FirstAsync(new Game { Name = "Moonlit Watch" }, true, default)));
        // a game of Steam's own is asked by its number, whatever it is called here
        using var own = new GameCovers(new Net(("GetItems", SteamItems.Replace("?t=17", ""))));
        Assert.Contains("/222/ab12/", From(await own.FirstAsync(new Game { Name = "как я её назвал", Shop = "steam", ShopId = "222" }, true, default)));
    }

    [Fact]
    public async Task A_network_that_is_not_reached_is_left_for_another()
    {
        var net = new Net(("fastly", "down"), ("storesearch", SteamFound), ("GetItems", SteamItems.Replace("?t=17", "")));
        using var c = new GameCovers(net);
        Assert.Contains("//shared.akamai.steamstatic.com/", From(await c.FirstAsync(new Game { Name = "Moonlit Watch" }, true, default)));
        Assert.Single(net.Asked, u => u.Contains("fastly"));
        await c.FirstAsync(new Game { Name = "Moonlit Watch" }, true, default);
        Assert.Single(net.Asked, u => u.Contains("fastly"));   // the way that is open is remembered
        // a picture that isn't there is not looked for in all the networks
        var none = new Net(("library_", "500"), ("header", "500"), ("storesearch", SteamFound), ("GetItems", SteamItems.Replace("?t=17", "")), ("gog", "{}"), ("wikipedia", "{}"));
        using var q = new GameCovers(none);
        Assert.Null(await q.FirstAsync(new Game { Name = "Moonlit Watch" }, true, default));
        Assert.DoesNotContain(none.Asked, u => u.Contains("akamai"));
    }

    private const string Gog = """{"products":[{"id":"1","title":"Moonlit Watch 2","productType":"game","coverHorizontal":"https://images.gog-statics.com/2h.png","coverVertical":"https://images.gog-statics.com/2v.jpg"},{"id":"2","title":"Moonlit Watch","coverHorizontal":"https://images.gog-statics.com/1h.png","coverVertical":"https://images.gog-statics.com/1v.jpg"}]}""";
    private const string Wiki = """{"query":{"pages":[{"pageid":5,"title":"Moonlit Watch (film)","index":1,"description":"2011 film","thumbnail":{"source":"https://upload.wikimedia.org/film.jpg"}},{"pageid":6,"title":"Moonlit Watch (video game)","index":2,"description":"2009 multiplayer online battle arena video game","thumbnail":{"source":"https://upload.wikimedia.org/game.png","width":640,"height":300}},{"pageid":7,"title":"Moonlit Watch 2","index":3,"description":"2019 video game"}]}}""";

    [Fact]
    public async Task Whom_one_shop_does_not_know_another_or_the_encyclopedia_does()
    {
        using var gog = new GameCovers(new Net(("storesearch", """{"total":0,"items":[]}"""), ("catalog.gog.com", Gog)));
        Assert.Equal("https://images.gog-statics.com/1v.jpg", From(await gog.FirstAsync(new Game { Name = "Moonlit Watch" }, true, default)));
        var net = new Net(("storesearch", "500"), ("catalog.gog.com", """{"products":[]}"""), ("wikipedia.org", Wiki));
        using var wiki = new GameCovers(net);
        Assert.Equal("https://upload.wikimedia.org/game.png", From(await wiki.FirstAsync(new Game { Name = "Moonlit Watch" }, true, default)));
        Assert.Equal(["Steam"], wiki.Silent);
        Assert.Contains(net.Asked, u => u.StartsWith("https://en.wikipedia.org"));
        // a Russian name: the Russian one first
        var ru = new Net(("storesearch", """{"items":[]}"""), ("catalog.gog.com", "{}"), ("ru.wikipedia.org", """{"query":{"pages":[{"title":"Лунный дозор (игра)","index":1,"description":"компьютерная игра 2020 года","thumbnail":{"source":"https://upload.wikimedia.org/ru.jpg"}}]}}"""));
        using var r = new GameCovers(ru);
        Assert.Equal("https://upload.wikimedia.org/ru.jpg", From(await r.FirstAsync(new Game { Name = "Лунный дозор" }, true, default)));
        Assert.Contains(ru.Asked, u => u.Contains("l=russian"));
    }

    [Fact]
    public async Task The_player_may_choose_from_what_is_only_like_it()
    {
        using var c = new GameCovers(new Net(("storesearch", SteamFound), ("GetItems", SteamItems), ("catalog.gog.com", Gog), ("wikipedia.org", Wiki)));
        var all = await c.AllAsync(new Game { Name = "whatever" }, "Moonlit Watch", default);
        Assert.Equal(["Moonlit Watch", "Moonlit Watch", "Moonlit Watch"], all.Take(3).Select(o => o.Name));
        Assert.All(all.Take(3), o => Assert.True(o.Same));
        Assert.Equal(["Steam", "GOG", "Wikipedia"], all.Take(3).Select(o => o.Source));
        Assert.Contains(all, o => o.Name == "Moonlit Watch: Prologue" && !o.Same);
    }

    [Fact]
    public void What_the_shops_programs_keep_here()
    {
        var kept = Convert.ToBase64String(Encoding.UTF8.GetBytes("""[{"id":"other","title":"Something"},{"id":"a1b2","title":"Moonlit Watch","keyImages":[{"type":"DieselGameBox","url":"https://cdn1.epicgames.com/wide.jpg"},{"type":"DieselGameBoxTall","url":"https://cdn1.epicgames.com/tall.jpg"},{"type":"CodeRedemption","url":"https://cdn1.epicgames.com/code.jpg"}]}]"""));
        Assert.Equal(["https://cdn1.epicgames.com/tall.jpg", "https://cdn1.epicgames.com/wide.jpg"], GameCovers.FromEpicCatalog(kept, "a1b2", "?"));
        Assert.Equal(2, GameCovers.FromEpicCatalog(kept, "", "MOONLIT WATCH").Count);
        Assert.Empty(GameCovers.FromEpicCatalog(kept, "zz", "Another"));
        Assert.Equal("a1b2", GameCovers.EpicItem("com.epicgames.launcher://apps/space%3Aa1b2%3AApp?action=launch&silent=true"));
        Assert.Equal(["GraphicsLogo480.png", "Assets\\Splash.png", "StoreLogo.png"], GameCovers.FromXboxConfig("""<Game configVersion="1"><Identity Name="A"/><ShellVisuals DefaultDisplayName="X" StoreLogo="StoreLogo.png" SplashScreenImage="Assets/Splash.png" Square480x480Logo="GraphicsLogo480.png" Square150x150Logo="..\evil.png"/></Game>"""));
    }

    [Fact]
    public void The_games_own_program_is_found_in_its_folder()
    {
        var home = Path.Combine(Path.GetTempPath(), "covers-" + Guid.NewGuid().ToString("N"));
        void Put(string file, int kb) { var f = Path.Combine(home, file); Directory.CreateDirectory(Path.GetDirectoryName(f)!); using var s = File.Create(f); s.SetLength(kb * 1024L); }
        try
        {
            Put("LeagueClient.exe", 18000); Put(@"Game\League of Legends.exe", 30000); Put("CrashReporter.exe", 90000); Put(@"Redist\vc_redist.x64.exe", 25000);
            Assert.Equal(Path.Combine(home, @"Game\League of Legends.exe"), GameFinder.MainProgram(home, "League of Legends"));
            Put(@"Engine\Binaries\Big.exe", 70000);
            Assert.Equal(Path.Combine(home, @"Engine\Binaries\Big.exe"), GameFinder.MainProgram(home, "Название, которого тут нет"));
            Assert.Equal("", GameFinder.MainProgram(home + "-none", "x"));
        }
        finally { Directory.Delete(home, true); }
    }

    [Fact]
    public async Task A_banner_and_a_logo_become_covers_and_a_cover_stays_as_it_is()
    {
        Assert.Null(await CoverArt.UprightAsync([1, 2, 3]));
        var cover = Png(200, 280, _ => (200, 60, 40, 255));
        Assert.Same(cover, await CoverArt.UprightAsync(cover));
        foreach (var other in new[] { Png(460, 215, x => ((byte)(x / 2), 90, 160, 255)), Png(300, 300, _ => (30, 160, 90, 255)), Png(256, 256, x => (240, 200, 40, (byte)(x is > 60 and < 190 ? 255 : 0))) })
        {
            var made = await CoverArt.UprightAsync(other);
            var b = CoverArt.Decode(made!, 0)!;
            Assert.Equal((540, 745), (b.PixelWidth, b.PixelHeight));
            var px = new byte[4];
            new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect(270, 740, 1, 1), px, 4, 0);
            Assert.True(px[0] + px[1] + px[2] > 12, "the ground has a colour, down to the edge");
        }

        static byte[] Png(int w, int h, Func<int, (byte R, byte G, byte B, byte A)> at)
        {
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { var (r, g, b, a) = at(i % w); px[i * 4] = b; px[i * 4 + 1] = g; px[i * 4 + 2] = r; px[i * 4 + 3] = a; }
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4)) } };
            using var s = new MemoryStream();
            png.Save(s);
            return s.ToArray();
        }
    }
}
