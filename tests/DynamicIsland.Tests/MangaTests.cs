using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Manga: titles from several catalogues put together, the shelf, what is new. The catalogues' answers here are written after their own documentation.</summary>
public class MangaTests
{
    private static MangaShelf Shelf() => new(Path.Combine(Path.GetTempPath(), "manga-" + Guid.NewGuid().ToString("N"), "manga.json"));
    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();

    /// <summary>The internet: who is asked, and what it says to it.</summary>
    private sealed class Net(Func<string, string, (int Code, string Body)> say) : HttpMessageHandler
    {
        public readonly List<string> Asked = [];
        public readonly List<string> Agents = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop)
        {
            var body = ask.Content == null ? "" : await ask.Content.ReadAsStringAsync(stop);
            var url = Uri.UnescapeDataString(ask.RequestUri!.ToString());
            lock (Asked) { Asked.Add(url); Agents.Add(ask.Headers.UserAgent.ToString()); }
            var (code, text) = say(url, body);
            return new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(text) };
        }
    }

    private const string ShikiBerserk = """{ "data": { "mangas": [ { "id": "2", "malId": "2", "name": "Berserk", "russian": "Берсерк", "english": "Berserk", "synonyms": ["Berserk: The Prototype"], "kind": "manga", "status": "ongoing", "chapters": 0, "airedOn": { "year": 1989 }, "poster": { "mainUrl": "https://shikimori.io/p/2.webp" } }, { "id": "77", "malId": "77", "name": "Berserk of Gluttony", "russian": "Берсерк обжорства", "english": null, "synonyms": [], "kind": "light_novel", "status": "released", "chapters": 90, "airedOn": { "year": 2017 }, "poster": null } ] } }""";
    private const string DexBerserk = """
        { "result": "ok", "data": [ { "id": "801513ba-a712-498c-8f57-cae55b38cc92", "type": "manga",
            "attributes": { "title": { "en": "Berserk" }, "altTitles": [ { "ja": "ベルセルク" }, { "ru": "Берсерк" }, { "ar": "بيرسيرك" } ], "originalLanguage": "ja", "status": "ongoing", "year": 1989, "lastChapter": "",
                            "links": { "al": "30002", "mal": "2", "mu": "njeqwry" } },
            "relationships": [ { "id": "x", "type": "author" }, { "id": "y", "type": "cover_art", "attributes": { "fileName": "abc.jpg" } } ] } ] }
        """;
    private const string AniBerserk = """{ "data": { "Page": { "media": [ { "id": 30002, "idMal": 2, "title": { "romaji": "Berserk", "english": "Berserk", "native": "ベルセルク" }, "synonyms": [], "format": "MANGA", "countryOfOrigin": "JP", "status": "RELEASING", "chapters": null, "startDate": { "year": 1989 }, "coverImage": { "large": "https://s4.anilist.co/2.jpg" } } ] } } }""";
    private const string BakaBerserk = """
        { "status": 200, "data": [ { "id": 1692, "state": "active", "title": "Berserk", "native_title": "ベルセルク", "romanized_title": "Berserk", "titles": [ { "language": "ru", "title": "Берсерк" }, { "language": "th", "title": "x" } ],
            "cover": { "raw": { "url": "https://c/raw.jpg" }, "x250": { "x1": "https://c/250.jpg" } }, "status": "releasing", "type": "manga", "content_rating": "suggestive", "total_chapters": null,
            "source": { "anilist": { "id": 30002 }, "my_anime_list": { "id": 2 }, "manga_updates": { "id": "njeqwry" }, "shikimori": { "id": null } } } ] }
        """;

    // ================================================================ finding

    [Fact]
    public async Task Four_catalogues_one_title()
    {
        using var s = new MangaSources(new Net((url, body) => (200,
            url.Contains("shikimori") ? ShikiBerserk : url.Contains("mangadex") ? DexBerserk : url.Contains("anilist") ? AniBerserk : BakaBerserk)));
        var (found, silent) = await s.SearchAsync("берсерк", default);
        Assert.Empty(silent);
        Assert.Equal(2, found.Count);
        var b = found[0];
        Assert.Equal(("Берсерк", "Berserk", "manga", "ongoing", 1989), (b.Shown, b.Name, b.Kind, b.Stage, b.Year));
        Assert.Equal(("2", "2", "30002", "801513ba-a712-498c-8f57-cae55b38cc92", "51239621230", "1692"), (b.Ids["shiki"], b.Ids["mal"], b.Ids["al"], b.Ids["dex"], b.Ids["mu"], b.Ids["baka"]));
        Assert.Contains("ベルセルク", b.Names);
        Assert.Equal(("Берсерк обжорства", "novel", "finished", 90), (found[1].Shown, found[1].Kind, found[1].Stage, found[1].Chapters));
    }

    [Fact]
    public async Task One_that_does_not_answer_is_named_and_the_others_are_used()
    {
        var net = new Net((url, body) => url.Contains("mangadex") ? (503, "") : url.Contains("shikimori") ? (200, "not json at all") : url.Contains("anilist") ? (200, AniBerserk) : (429, ""));
        using var s = new MangaSources(net);
        var (found, silent) = await s.SearchAsync("berserk", default);
        Assert.Equal("Berserk", found.Single().Shown);
        Assert.Equal(["MangaBaka", "MangaDex", "Shikimori"], silent.Order());
        int before = net.Asked.Count(u => u.Contains("mangabaka"));
        await s.SearchAsync("berserk", default);   // "too often": it is left alone for a while
        Assert.Equal(before, net.Asked.Count(u => u.Contains("mangabaka")));
        Assert.All(net.Agents, a => Assert.True(a.StartsWith("AtollOwn"), a));
    }

    [Fact]
    public async Task Shikimori_by_its_older_way_and_its_older_address()
    {
        var net = new Net((url, body) => url.Contains("shikimori.io") ? (404, "") : url.Contains("graphql") && url.Contains("shikimori") ? (200, """{ "errors": [ { "message": "no such field" } ] }""")
            : url.Contains("shikimori.one/api/mangas") ? (200, """[ { "id": 2, "name": "Berserk", "russian": "Берсерк", "image": { "original": "/system/mangas/original/2.jpg?1" }, "kind": "manga", "status": "ongoing", "chapters": 0, "aired_on": "1989-08-25" } ]""") : (500, ""));
        using var s = new MangaSources(net);
        var (found, _) = await s.SearchAsync("берсерк", default);
        Assert.Equal(("Берсерк", 1989, "https://shikimori.io/system/mangas/original/2.jpg?1"), (found.Single().Shown, found[0].Year, found[0].Cover));
        Assert.Contains(net.Asked, u => u.Contains("search=берсерк"));
    }

    [Theory]
    [InlineData("njeqwry", "51239621230")]
    [InlineData("51239621230", "51239621230")]
    [InlineData("88", "")]            // from the site before 2022
    [InlineData("", "")]
    [InlineData("a b", "")]
    public void MangaUpdates_numbers(string id, string number) => Assert.Equal(number, MangaSources.MuNumber(id));

    [Fact]
    public void Namesakes_are_not_one()
    {
        MangaFound F(string name, string kind, string site, string id) => new() { Name = name, Kind = kind, Ids = new() { [site] = id } };
        // one name, different numbers in one catalogue; a book and the manga after it
        Assert.Equal(2, MangaMatch.Together([[F("Orange", "manga", "mal", "1"), F("Orange", "manga", "mal", "2")]], "orange").Count);
        Assert.Equal(2, MangaMatch.Together([[F("Solo Leveling", "manhwa", "al", "1")], [F("Solo Leveling", "novel", "baka", "2")]], "solo").Count);
        Assert.Single(MangaMatch.Together([[F("Solo Leveling", "manhwa", "al", "1")], [F("solo  leveling!", "manhwa", "baka", "2")]], "solo"));
        // the one just as it was typed stands first, wherever it was
        Assert.Equal("Monster", MangaMatch.Together([[F("Monster Musume", "", "al", "1"), F("Monster 8", "", "al", "2"), F("Monster", "", "al", "3")]], "monster")[0].Name);
    }

    // ================================================================ what is new

    private const string Dex = "801513ba-a712-498c-8f57-cae55b38cc92";

    private static (int, string) Newest(string url, string body)
    {
        string Feed(string n, string language) => $$"""{ "result": "ok", "data": [ { "id": "c-{{language}}", "attributes": { "chapter": "{{n}}", "translatedLanguage": "{{language}}", "readableAt": "2026-12-20T10:00:00+00:00" }, "relationships": [ { "type": "scanlation_group", "attributes": { "name": "Group {{language}}" } } ] } ] }""";
        if (url.Contains("/feed")) return url.Contains("translatedLanguage[]=ru") ? (200, Feed("362.5", "ru")) : url.Contains("translatedLanguage[]=en") ? (200, Feed("375", "en")) : (200, """{ "data": [] }""");
        if (url.Contains("api.mangadex.org/manga?")) return (200, DexBerserk);
        if (url.EndsWith("/series/51239621230")) return (200, """{ "series_id": 51239621230, "title": "Berserk", "url": "https://www.mangaupdates.com/series/njeqwry", "latest_chapter": 376, "completed": false }""");
        if (url.EndsWith("/series/search")) return (200, """{ "results": [ { "record": { "series_id": 5, "title": "Berserk Boy", "type": "Manga" }, "hit_title": "Berserk Boy" }, { "record": { "series_id": 51239621230, "title": "Berserk", "type": "Manga" }, "hit_title": "Berserk" } ] }""");
        return (404, "");
    }

    [Fact]
    public async Task New_chapters_from_several_places()
    {
        var net = new Net(Newest);
        using var s = new MangaSources(net);
        var shelf = Shelf();
        var m = shelf.Take(new MangaFound { Name = "Berserk", Russian = "Берсерк", Kind = "manga", Ids = new() { ["mal"] = "2" } }, "reading");
        var c = await s.CheckAsync(m, ["ru", "en"], lookAgain: false, default);
        Assert.Empty(c.Silent);
        Assert.Equal(["MangaDex en 375", "MangaDex ru 362.5", "MangaUpdates  376"], c.News.Select(n => $"{n.Source} {n.Language} {MangaShelf.Number(n.Chapter)}").Order());
        Assert.Equal("Group ru", c.News.First(n => n.Language == "ru").By);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero).LocalDateTime, c.News.First(n => n.Language == "ru").At);
        Assert.Equal((Dex, "51239621230"), (c.More!.Ids["dex"], c.More.Ids["mu"]));
        shelf.Learn(m, c.More);
        m.News = c.News;
        m.Read = 362.5;
        Assert.Equal((376, 14), (m.Newest, m.Fresh));

        // its numbers are known now: nothing is looked for a second time
        net.Asked.Clear();
        await s.CheckAsync(m, ["ru"], false, default);
        Assert.Equal(2, net.Asked.Count);
        Assert.DoesNotContain(net.Asked, u => u.Contains("title="));
    }

    [Fact]
    public async Task Not_there_is_remembered_until_asked_again()
    {
        var net = new Net((url, body) => url.Contains("mangadex") ? (200, """{ "data": [] }""") : (200, """{ "results": [] }"""));
        using var s = new MangaSources(net);
        var m = new Manga { Name = "Своя история", Names = ["My Own Story"], State = "reading" };
        var c = await s.CheckAsync(m, ["ru"], false, default);
        Assert.Equal(("-", "-"), (c.More!.Ids["dex"], c.More.Ids["mu"]));
        Assert.Empty(c.News);
        Shelf().Learn(m, c.More);
        net.Asked.Clear();
        await s.CheckAsync(m, ["ru"], false, default);
        Assert.Empty(net.Asked);
        await s.CheckAsync(m, ["ru"], true, default);
        Assert.NotEmpty(net.Asked);
    }

    [Fact]
    public async Task The_readers_own_page_and_a_page_of_a_catalogue()
    {
        var net = new Net((url, body) => url.StartsWith("https://read.example/") ? (200, "<a href='/title/chapter-101'>Глава 101</a><a>Глава 100</a><a>Глава 99</a> <span>© 2026</span>") : Newest(url, body));
        using var s = new MangaSources(net);
        var m = new Manga { Name = "Berserk", State = "reading", Link = "https://read.example/title", Ids = new() { ["dex"] = "-", ["mu"] = "-" } };
        var c = await s.CheckAsync(m, ["ru"], false, default);
        Assert.Equal(("read.example", 101.0), (c.News.Single().Source, c.News[0].Chapter));
        Assert.Contains("read.example", c.Asked);
        // the title's page on MangaDex itself: it is asked by its number, and not read as a page
        m = new Manga { Name = "Whatever", State = "reading", Link = $"https://mangadex.org/title/{Dex}/berserk", Ids = new() { ["mu"] = "-" } };
        net.Asked.Clear();
        c = await s.CheckAsync(m, ["en"], false, default);
        Assert.Equal(375, c.News.Single().Chapter);
        Assert.All(net.Asked, u => Assert.True(u.StartsWith("https://api.mangadex.org/manga/" + Dex + "/feed"), u));
    }

    [Theory]
    [InlineData("<a>Глава 45</a> <a>Глава 44.5</a>", 45.0)]
    [InlineData("<a>Том 3 Глава <b>120</b></a><a>Глава <span>119</span></a>", 120.0)]
    [InlineData("""<a href="/manga/x/chapter-77/">read</a><a href="/manga/x/chapter-76/">read</a>""", 77.0)]
    [InlineData("""{"title":"x","chapter":"12.5","pages":30},{"chapter":"12"}""", 12.5)]
    [InlineData("Chapter 210, Ch.211 · Chapter 2024 (a typo) · 100% sure", 211.0)]
    [InlineData("Эпизод 7", 7.0)]
    [InlineData("Главный герой 100 раз читал. Архив: 2019, 2020", null)]
    [InlineData("", null)]
    public void The_newest_chapter_of_a_page(string html, double? newest) => Assert.Equal(newest, PageChapters.Newest(html));

    // ================================================================ a reader's list

    [Fact]
    public async Task A_public_list_of_Shikimori()
    {
        var net = new Net((url, body) =>
            url.Contains("/api/users/") ? url.Contains("/users/Чтец?") ? (200, """{ "id": 15, "nickname": "Чтец" }""") : (404, "{}")
            : url.Contains("/api/v2/user_rates") ? (200, """[ { "id": 1, "target_id": 2, "status": "watching", "chapters": 100, "score": 9 }, { "id": 2, "target_id": 77, "status": "completed", "chapters": 90, "score": 0 }, { "id": 3, "target_id": 5, "status": "on_hold", "chapters": 3, "score": 0 } ]""")
            : (200, ShikiBerserk));
        using var s = new MangaSources(net);
        var list = await s.ListAsync("shikimori", " https://shikimori.io/Чтец/list/manga ", default);
        Assert.Equal(["Берсерк reading 100 9", "Берсерк обжорства finished 90 0"], list!.Select(l => $"{l.Title.Shown} {l.State} {l.Read} {l.Score}"));
        Assert.Contains(net.Asked, u => u.Contains("user_id=15&target_type=Manga"));
        Assert.Null(await s.ListAsync("shikimori", "nobody", default));
        Assert.Null(await s.ListAsync("shikimori", "  ", default));
    }

    [Fact]
    public async Task A_public_list_of_AniList()
    {
        using var s = new MangaSources(new Net((url, body) => body.Contains("reader") ? (200, """
            { "data": { "MediaListCollection": { "lists": [ { "entries": [ { "status": "CURRENT", "progress": 12, "score": 8, "media": { "id": 1, "title": { "romaji": "One", "english": null }, "countryOfOrigin": "KR" } } ] },
              { "entries": [ { "status": "CURRENT", "progress": 12, "score": 8, "media": { "id": 1, "title": { "romaji": "One" } } }, { "status": "DROPPED", "progress": 2, "score": 0, "media": { "id": 2, "title": { "romaji": "Two" } } } ] } ] } } }
            """) : (404, """{ "errors": [ { "message": "User not found" } ], "data": null }""")));
        var list = await s.ListAsync("anilist", "@reader", default);
        Assert.Equal(["One reading 12 8 manhwa", "Two dropped 2 0 "], list!.Select(l => $"{l.Title.Shown} {l.State} {l.Read} {l.Score} {l.Title.Kind}"));
        Assert.Null(await s.ListAsync("anilist", "nobody", default));
    }

    // ================================================================ the shelf

    [Fact]
    public void Read_on_and_to_the_end()
    {
        var s = Shelf();
        var m = s.Take(new MangaFound { Name = "Short", Stage = "finished", Chapters = 10 }, "planned");
        var now = new DateTime(2026, 12, 23, 21, 0, 0);
        s.SetRead(m, 1, now);
        Assert.Equal(("reading", now), (m.State, m.Last));
        s.SetRead(m, 0, now.AddDays(1));     // a slip put right is not a chapter read
        Assert.Equal(("reading", now), (m.State, m.Last));
        s.SetRead(m, 10, now);
        Assert.Equal(("finished", now), (m.State, m.Finished));
        s.SetState(m, "reading", now);
        Assert.Null(m.Finished);
        var other = s.Take(new MangaFound { Name = "Other", Stage = "finished", Chapters = 7 }, "reading");
        s.SetState(other, "finished", now);
        Assert.Equal(7, other.Read);
        s.SetRead(other, -5, now);
        Assert.Equal(0, other.Read);
    }

    [Fact]
    public void Added_twice_it_is_one()
    {
        var s = Shelf();
        var m = s.Take(new MangaFound { Name = "Berserk", Russian = "Берсерк", Kind = "manga", Ids = new() { ["shiki"] = "2", ["mal"] = "2" } }, "reading");
        Assert.Same(m, s.Take(new MangaFound { Name = "Berserk", Kind = "manga", Ids = new() { ["mal"] = "2", ["dex"] = Dex } }, "planned"));
        Assert.Same(m, s.Take(new MangaFound { Name = "BERSERK!", Kind = "", Ids = new() { ["baka"] = "1692" } }, "planned"));
        Assert.NotSame(m, s.Take(new MangaFound { Name = "Berserk", Kind = "manga", Ids = new() { ["mal"] = "3" } }, "planned"));
        Assert.Equal(("reading", "Берсерк", Dex, "1692"), (m.State, m.Name, m.Ids["dex"], m.Ids["baka"]));
        Assert.Contains("Berserk", m.Names);
    }

    [Fact]
    public void What_is_shown_and_what_is_asked_about()
    {
        var s = Shelf();
        var day = new DateTime(2026, 12, 1);
        s.Titles.AddRange([
            new Manga { Name = "Читаю", State = "reading", Read = 10, Last = day, News = [new() { Chapter = 10.5 }] },
            new Manga { Name = "Вышла новая", Names = ["Newer"], State = "reading", Read = 10, Last = day.AddDays(-9), News = [new() { Chapter = 12 }, new() { Chapter = 11 }] },
            new Manga { Name = "Кончена", State = "finished", Stage = "finished", Chapters = 5, Read = 5, Starred = true, Added = day.AddDays(-20) },
            new Manga { Name = "Брошена", State = "dropped", Read = 3, News = [new() { Chapter = 90 }], Added = day.AddDays(-30) },
            new Manga { Name = "В планах", State = "planned", News = [new() { Chapter = 50 }], Loved = true, Added = day.AddDays(-10) }]);
        Assert.Equal(["Вышла новая", "Читаю", "В планах", "Кончена", "Брошена"], s.Show("", "").Select(m => m.Name));
        Assert.Equal(["Вышла новая"], s.Show("fresh", "").Select(m => m.Name));
        Assert.Equal(2, s.Titles[1].Fresh);
        Assert.Equal(["Вышла новая"], s.Show("", "NEW").Select(m => m.Name));
        Assert.Equal(["Кончена"], s.Show("starred", "").Select(m => m.Name));
        Assert.Equal(["Читаю", "Вышла новая"], s.ToCheck().Select(m => m.Name));
    }

    [Fact]
    public void The_shelf_is_kept_and_read_back()
    {
        var file = Path.Combine(Path.GetTempPath(), "manga-" + Guid.NewGuid().ToString("N"), "manga.json");
        var s = new MangaShelf(file);
        var m = s.Take(new MangaFound { Name = "Berserk", Russian = "Берсерк", Ids = new() { ["mal"] = "2" } }, "reading");
        s.SetRead(m, 12.5, new DateTime(2026, 12, 1));
        m.News.Add(new MangaNews { Source = "MangaDex", Chapter = 13, Language = "ru" });
        s.Save(wait: true);
        var back = new MangaShelf(file).Titles.Single();
        Assert.Equal(("Берсерк", 12.5, "2", 13.0, 1), (back.Name, back.Read, back.Ids["mal"], back.Newest, back.Fresh));
        Assert.Equal("12.5", MangaShelf.Number(back.Read));
    }
}
