using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the open catalogues of manga and what they are asked: Shikimori and MangaLib (Russian names), MangaDex, AniList and MangaBaka
/// to find a title; MangaDex, MangaUpdates, MangaLib and the page the reader reads on for the newest chapter, all of them each time;
/// Shikimori and AniList for a reader's own public list. No key and no account anywhere. Nothing here runs by itself: each request is
/// the answer to something the reader did (or to the check once a day, if it was switched on). One that doesn't answer is named, the
/// others are used.
/// </summary>
public sealed class MangaSources : IDisposable
{
    public const string UserAgent = "AtollOwn/2.5 (personal desktop app)";
    private static readonly string[] Shikimori = ["https://shikimori.io", "https://shikimori.one"];
    /// <summary>MangaLib and its sister for books, RanobeLib: what their own pages ask (there is no paper on it, so it may change), and its other address.</summary>
    private static readonly string[] Lib = ["https://api.cdnlibs.org", "https://api.mangalib.me"];

    /// <summary>Who is asked for titles, and who for new chapters (and the reader's own page), by the names they are shown under.</summary>
    public static readonly string[] ForTitles = ["Shikimori", "MangaDex", "AniList", "MangaBaka", "MangaLib"], ForChapters = ["MangaDex", "MangaUpdates", "MangaLib"];

    private readonly HttpClient _http;
    private readonly bool _paced;

    public MangaSources(HttpMessageHandler? handler = null)
    {
        _paced = handler == null;
        _http = new HttpClient(handler ?? new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 8 << 20 };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/html;q=0.8, */*;q=0.5");
    }

    public void Dispose() => _http.Dispose();

    // ================================================================ asking

    /// <summary>The least time between two requests to one site: what each allows, and a little more.</summary>
    private static int Gap(string host) => host switch
    {
        "api.mangadex.org" => 260, "graphql.anilist.co" => 2100, "api.mangabaka.org" => 600, "api.mangaupdates.com" => 700, "api.cdnlibs.org" or "api.mangalib.me" => 1100, _ => host.StartsWith("shikimori", StringComparison.Ordinal) ? 700 : 400,
    };

    private readonly Dictionary<string, (SemaphoreSlim Gate, DateTime Free)> _hosts = [];
    /// <summary>Those that said "too many requests": left alone till then.</summary>
    private readonly Dictionary<string, DateTime> _tired = [];

    private async Task<string> Ask(string url, string? body, CancellationToken stop, (string Name, string Value)? header = null)
    {
        var host = new Uri(url).Host;
        SemaphoreSlim gate;
        lock (_hosts)
        {
            if (_tired.TryGetValue(host, out var till) && till > DateTime.UtcNow) throw new HttpRequestException("asked too often", null, HttpStatusCode.TooManyRequests);
            if (!_hosts.TryGetValue(host, out var h)) _hosts[host] = h = (new SemaphoreSlim(1), DateTime.MinValue);
            gate = h.Gate;
        }
        await gate.WaitAsync(stop);
        try
        {
            TimeSpan wait;
            lock (_hosts) wait = _hosts[host].Free - DateTime.UtcNow;
            if (_paced && wait > TimeSpan.Zero) await Task.Delay(wait, stop);
            using var ask = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, url);
            if (body != null) ask.Content = new StringContent(body, Encoding.UTF8, "application/json");
            if (header is { } h) ask.Headers.TryAddWithoutValidation(h.Name, h.Value);
            using var answer = await _http.SendAsync(ask, stop);
            lock (_hosts)
            {
                _hosts[host] = (gate, DateTime.UtcNow.AddMilliseconds(Gap(host)));
                if (answer.StatusCode == HttpStatusCode.TooManyRequests) _tired[host] = DateTime.UtcNow + (answer.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60));
            }
            answer.EnsureSuccessStatusCode();
            return await answer.Content.ReadAsStringAsync(stop);
        }
        finally { gate.Release(); }
    }

    private async Task<JsonElement> Json(string url, string? body, CancellationToken stop, (string Name, string Value)? header = null)
    {
        using var doc = JsonDocument.Parse(await Ask(url, body, stop, header));
        return doc.RootElement.Clone();
    }

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static string Quoted(string s) => JsonSerializer.Serialize(s, Readable);
    private static string Query(string graphQl) => JsonSerializer.Serialize(new { query = graphQl }, Readable);

    // what is asked for may not be there: "" and 0 then, never a crash over somebody's new field
    private static JsonElement At(JsonElement e, params string[] path)
    {
        foreach (var p in path) if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return default;
        return e;
    }

    private static string S(JsonElement e, params string[] path) => At(e, path) switch
    {
        { ValueKind: JsonValueKind.String } v => v.GetString() ?? "",
        { ValueKind: JsonValueKind.Number } v => v.GetRawText(),
        _ => "",
    };

    private static int I(JsonElement e, params string[] path) => (int)Math.Clamp(D(e, path), 0, 1_000_000);

    private static double D(JsonElement e, params string[] path) =>
        double.TryParse(S(e, path), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : 0;

    private static IEnumerable<JsonElement> Each(JsonElement e, params string[] path) => At(e, path) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().ToList() : [];

    private static DateTime? Day(string s) => DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var d) && d.Year is > 1990 and < 2100 ? d.LocalDateTime : null;

    private static List<string> One(string url) => url.Length > 0 ? [url] : [];

    private static Dictionary<string, string> Ids(params (string Site, string Id)[] ids) => ids.Where(i => i.Id is { Length: > 0 } and not "0").ToDictionary(i => i.Site, i => i.Id);

    // ================================================================ finding a title

    public sealed record Answer(List<MangaFound> Found, List<string> Silent);

    /// <summary>All the catalogues at once. A few seconds at the most: who is late is left out.</summary>
    public async Task<Answer> SearchAsync(string words, CancellationToken asked)
    {
        var silent = new List<string>();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(asked);
        limit.CancelAfter(TimeSpan.FromSeconds(9));
        var stop = limit.Token;
        async Task<List<MangaFound>> Try(string name, Func<Task<List<MangaFound>>> ask)
        {
            try { return await ask(); }
            catch (Exception ex) when (ex is not OperationCanceledException || !asked.IsCancellationRequested)
            {
                Log.Write($"manga: search: {name}: {ex.GetType().Name}: {ex.Message}");
                lock (silent) silent.Add(name);
                return [];
            }
        }
        var lists = await Task.WhenAll(
            Try("Shikimori", () => ShikimoriSearch(words, stop)), Try("MangaDex", () => DexSearch(words, 16, stop)),
            Try("AniList", () => AniListSearch(words, stop)), Try("MangaBaka", () => BakaSearch(words, stop)), Try("MangaLib", () => LibSearch(words, novel: false, stop)));
        return new(MangaMatch.Together(lists, words), silent);
    }

    // ---------------------------------------------------------------- Shikimori

    private const string ShikiFields = "id malId name russian english synonyms kind status chapters airedOn { year } poster { mainUrl }";

    private async Task<JsonElement> Shiki(string path, string? body, CancellationToken stop)
    {
        for (int i = 0; ; i++)
            try { return await Json(Shikimori[i] + path, body, stop); }
            catch (HttpRequestException ex) when (i + 1 < Shikimori.Length && ex.StatusCode is null or HttpStatusCode.NotFound) { /* it has moved before: its other address */ }
    }

    /// <summary>Titles by its newer way of asking, all of what we want in one answer; if that fails, by the older one.</summary>
    private async Task<IEnumerable<JsonElement>> ShikiMangas(string which, string older, CancellationToken stop)
    {
        try
        {
            var a = await Shiki("/api/graphql", Query($"{{ mangas({which}) {{ {ShikiFields} }} }}"), stop);
            if (At(a, "data", "mangas").ValueKind == JsonValueKind.Array) return Each(a, "data", "mangas");
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException { StatusCode: not HttpStatusCode.TooManyRequests }) { /* the older way, then */ }
        return Each(await Shiki("/api/mangas?" + older, null, stop));
    }

    private async Task<List<MangaFound>> ShikimoriSearch(string words, CancellationToken stop) =>
        [.. (await ShikiMangas($"search: {Quoted(words)}, limit: 16", "limit=16&search=" + Uri.EscapeDataString(words), stop)).Select(FromShiki)];

    /// <summary>By its newer way of asking (names in camelCase) and by the older one.</summary>
    internal static MangaFound FromShiki(JsonElement e)
    {
        string id = S(e, "id"), kind = S(e, "kind"), cover = S(e, "poster", "mainUrl"), old = S(e, "image", "original");
        if (old.StartsWith('/')) old = Shikimori[0] + old;
        // the new ones are .webp, which not every Windows reads; most titles have an older picture too
        if (old.Length == 0 && id.Length > 0) old = $"{Shikimori[0]}/system/mangas/original/{id}.jpg";
        if (old.Contains("missing_")) old = "";
        var year = S(e, "aired_on");
        return new MangaFound
        {
            Name = S(e, "name"), Russian = S(e, "russian"),
            Names = [.. Each(e, "synonyms").Select(s => S(s)).Prepend(S(e, "english")).Where(n => n.Length > 0)],
            Kind = kind is "light_novel" or "novel" ? "novel" : kind is "manhwa" or "manhua" ? kind : kind.Length > 0 ? "manga" : "",
            Stage = S(e, "status") switch { "ongoing" => "ongoing", "released" => "finished", "paused" => "paused", "discontinued" => "cancelled", "anons" => "announced", _ => "" },
            Year = year.Length >= 4 && int.TryParse(year[..4], out int y) ? y : I(e, "airedOn", "year"),
            Chapters = I(e, "chapters"), Covers = [.. One(cover), .. One(old)],
            Ids = Ids(("shiki", id), ("mal", S(e, "malId"))),
        };
    }

    // ---------------------------------------------------------------- MangaDex

    private const string DexRatings = "&contentRating[]=safe&contentRating[]=suggestive&contentRating[]=erotica";

    private async Task<List<MangaFound>> DexSearch(string words, int limit, CancellationToken stop) =>
        [.. Each(await Json($"https://api.mangadex.org/manga?title={Uri.EscapeDataString(words)}&limit={limit}&includes[]=cover_art&order[relevance]=desc{DexRatings}", null, stop), "data").Select(FromDex)];

    internal static MangaFound FromDex(JsonElement e)
    {
        var a = At(e, "attributes");
        string id = S(e, "id"), language = S(a, "originalLanguage");
        IEnumerable<(string Language, string Name)> Titles(JsonElement o) => o.ValueKind == JsonValueKind.Object ? o.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).Select(p => (p.Name, p.Value.GetString()!)) : [];
        var main = Titles(At(a, "title")).ToList();
        var others = Each(a, "altTitles").SelectMany(Titles).ToList();
        var name = main.FirstOrDefault(t => t.Language == "en").Name ?? main.FirstOrDefault().Name ?? others.FirstOrDefault().Name ?? "";
        var file = S(Each(e, "relationships").FirstOrDefault(r => S(r, "type") == "cover_art"), "attributes", "fileName");
        return new MangaFound
        {
            Name = name, Russian = others.FirstOrDefault(t => t.Language == "ru").Name ?? main.FirstOrDefault(t => t.Language == "ru").Name ?? "",
            // of all the languages those a reader here may type, and how it sounds in its own
            Names = [.. main.Concat(others).Where(t => t.Language is "en" or "ru" or "ja" or "ko" or "zh" || t.Language.EndsWith("-ro", StringComparison.Ordinal)).Select(t => t.Name).Where(n => n != name).Distinct().Take(12)],
            Kind = language switch { "ja" => "manga", "ko" => "manhwa", "zh" or "zh-hk" => "manhua", _ => "" },
            Stage = S(a, "status") switch { "ongoing" => "ongoing", "completed" => "finished", "hiatus" => "paused", "cancelled" => "cancelled", _ => "" },
            Year = I(a, "year"), Chapters = S(a, "status") == "completed" ? I(a, "lastChapter") : 0,
            Covers = One(file.Length > 0 ? $"https://uploads.mangadex.org/covers/{id}/{file}.256.jpg" : ""),
            Ids = Ids(("dex", id), ("al", S(a, "links", "al")), ("mal", S(a, "links", "mal")), ("mu", MuNumber(S(a, "links", "mu")))),
        };
    }

    /// <summary>
    /// MangaUpdates writes a title's number two ways: as it is, and in letters in the addresses of its pages ("njeqwry" is 51239621230).
    /// The short numbers are from the site before 2022 and mean nothing now.
    /// </summary>
    internal static string MuNumber(string id)
    {
        id = id.Trim().ToLowerInvariant();
        if (id.Length is 0 or > 12 || !id.All(char.IsAsciiLetterOrDigit)) return "";
        if (id.All(char.IsAsciiDigit)) return id.Length >= 9 ? id : "";
        long n = 0;
        foreach (char c in id) n = n * 36 + (char.IsAsciiDigit(c) ? c - '0' : c - 'a' + 10);
        return n.ToString();
    }

    // ---------------------------------------------------------------- AniList

    private const string AniFields = "id idMal title { romaji english native } synonyms format countryOfOrigin status chapters startDate { year } coverImage { large }";

    private async Task<List<MangaFound>> AniListSearch(string words, CancellationToken stop) =>
        [.. Each(await Json("https://graphql.anilist.co", Query($"{{ Page(perPage: 12) {{ media(search: {Quoted(words)}, type: MANGA, isAdult: false) {{ {AniFields} }} }} }}"), stop), "data", "Page", "media").Select(FromAniList)];

    internal static MangaFound FromAniList(JsonElement e)
    {
        string romaji = S(e, "title", "romaji"), english = S(e, "title", "english");
        return new MangaFound
        {
            Name = english.Length > 0 ? english : romaji, Names = [.. Each(e, "synonyms").Select(s => S(s)).Prepend(S(e, "title", "native")).Prepend(romaji).Where(n => n.Length > 0).Distinct()],
            Kind = S(e, "format") == "NOVEL" ? "novel" : S(e, "countryOfOrigin") switch { "JP" => "manga", "KR" => "manhwa", "CN" or "TW" => "manhua", _ => "" },
            Stage = S(e, "status") switch { "RELEASING" => "ongoing", "FINISHED" => "finished", "HIATUS" => "paused", "CANCELLED" => "cancelled", "NOT_YET_RELEASED" => "announced", _ => "" },
            Year = I(e, "startDate", "year"), Chapters = I(e, "chapters"), Covers = One(S(e, "coverImage", "large")),
            Ids = Ids(("al", S(e, "id")), ("mal", S(e, "idMal"))),
        };
    }

    // ---------------------------------------------------------------- MangaBaka

    private async Task<List<MangaFound>> BakaSearch(string words, CancellationToken stop) =>
        [.. Each(await Json("https://api.mangabaka.org/v1/series/search?limit=12&q=" + Uri.EscapeDataString(words), null, stop), "data").Where(e => S(e, "state") is "" or "active" && S(e, "content_rating") is not ("erotica" or "pornographic")).Select(FromBaka)];

    internal static MangaFound FromBaka(JsonElement e)
    {
        var listed = Each(e, "titles").Select(t => (Language: S(t, "language"), Name: S(t, "title"))).Where(t => t.Name.Length > 0).ToList();
        string Site(string name) => S(e, "source", name, "id");
        var kind = S(e, "type");
        return new MangaFound
        {
            Name = S(e, "title"), Russian = listed.FirstOrDefault(t => t.Language == "ru").Name ?? "",
            Names = [.. listed.Where(t => t.Language is "en" or "ru" or "ja" or "ko" or "zh" || t.Language.Contains("Latn", StringComparison.OrdinalIgnoreCase)).Select(t => t.Name).Prepend(S(e, "native_title")).Prepend(S(e, "romanized_title")).Where(n => n.Length > 0).Distinct().Take(12)],
            Kind = kind is "manga" or "manhwa" or "manhua" or "novel" ? kind : "",
            Stage = S(e, "status") switch { "releasing" => "ongoing", "completed" => "finished", "hiatus" => "paused", "cancelled" => "cancelled", "upcoming" => "announced", _ => "" },
            Year = I(e, "year"), Chapters = S(e, "status") == "completed" ? I(e, "total_chapters") : 0, Covers = One(Picture(At(e, "cover"))),
            Ids = Ids(("baka", S(e, "id")), ("al", Site("anilist")), ("mal", Site("my_anime_list")), ("mu", MuNumber(Site("manga_updates"))), ("shiki", Site("shikimori"))),
        };
    }

    /// <summary>The middle one of its sizes, however it is written there.</summary>
    private static string Picture(JsonElement cover)
    {
        foreach (var size in new[] { "x350", "x250", "x150", "raw", "default" })
        {
            var at = At(cover, size);
            if (S(at) is { Length: > 0 } plain) return plain;
            foreach (var k in new[] { "x1", "x2", "url" }) if (S(at, k) is { Length: > 0 } inner) return inner;
        }
        return "";
    }

    // ---------------------------------------------------------------- MangaLib, RanobeLib

    private async Task<JsonElement> LibAsk(string path, bool novel, CancellationToken stop)
    {
        for (int i = 0; ; i++)
            try { return await Json(Lib[i] + path, null, stop, ("Site-Id", novel ? "3" : "1")); }
            catch (HttpRequestException ex) when (i + 1 < Lib.Length && ex.StatusCode is null or >= HttpStatusCode.InternalServerError) { /* its other address */ }
    }

    private async Task<List<MangaFound>> LibSearch(string words, bool novel, CancellationToken stop) =>
        [.. Each(await LibAsk($"/api/manga?site_id[]={(novel ? 3 : 1)}&q={Uri.EscapeDataString(words)}", novel, stop), "data").Where(e => S(e, "slug_url").Length > 0).Take(16).Select(e => FromLib(e, novel))];

    internal static MangaFound FromLib(JsonElement e, bool novel)
    {
        string name = S(e, "name"), english = S(e, "eng_name");
        return new MangaFound
        {
            Name = english.Length > 0 ? english : name, Russian = S(e, "rus_name"), Names = [.. new[] { name }.Where(n => n.Length > 0 && n != english)],
            Kind = novel ? "novel" : S(e, "type", "label").ToLowerInvariant() switch { "манга" => "manga", "манхва" => "manhwa", "маньхуа" => "manhua", _ => "" },
            Stage = S(e, "status", "label").ToLowerInvariant().Replace('ё', 'е') switch { "онгоинг" => "ongoing", "завершен" => "finished", "приостановлен" => "paused", "выпуск прекращен" => "cancelled", "анонс" => "announced", _ => "" },
            Year = int.TryParse(new string([.. S(e, "releaseDate").Where(char.IsAsciiDigit).Take(4)]), out int y) && y is > 1900 and < 2100 ? y : 0,
            Covers = One(S(e, "cover", "default")), Ids = Ids((novel ? "rlib" : "lib", S(e, "slug_url"))),
        };
    }

    /// <summary>Its chapters are all named; the newest is the one with the largest number.</summary>
    private async Task<MangaNews?> LibNewest(string slug, bool novel, CancellationToken stop)
    {
        JsonElement said;
        try { said = await LibAsk($"/api/manga/{Uri.EscapeDataString(slug)}/chapters", novel, stop); }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or (HttpStatusCode)419) { return null; }   // taken down, or for those who have signed in: it has answered all the same
        var all = Each(said, "data").ToList();
        // (a notice of the translators' is sometimes put there as "chapter 999")
        if (PageChapters.Top(all.Select(c => D(c, "number"))) is not { } n) return null;
        var best = all.Find(c => D(c, "number") == n);
        var by = Each(best, "branches").OrderBy(b => S(b, "created_at"), StringComparer.Ordinal).FirstOrDefault();   // who was the first with it
        string volume = S(best, "volume"), site = novel ? "https://ranobelib.me" : "https://mangalib.me";
        return new MangaNews
        {
            Source = "MangaLib", Chapter = n, Language = "ru", At = Day(S(by, "created_at")), By = string.Join(", ", Each(by, "teams").Select(t => S(t, "name")).Where(t => t.Length > 0)),
            Link = volume.Length > 0 ? $"{site}/ru/{slug}/read/v{volume}/c{S(best, "number")}" : $"{site}/ru/{(novel ? "book" : "manga")}/{slug}",
        };
    }

    // ================================================================ is there a new chapter

    /// <param name="More">What was learnt of the title on the way (its numbers in the catalogues, whether it is over).</param>
    /// <param name="Silent">Who did not answer.</param>
    /// <param name="Asked">Who was asked and answered, with something or with nothing.</param>
    public sealed record Checked(List<MangaNews> News, MangaFound? More, List<string> Silent, List<string> Asked);

    /// <summary>Asks MangaDex (in each of these languages), MangaUpdates, MangaLib and the reader's own page, all of them: none has everything. <paramref name="lookAgain"/>: look for it also where it wasn't found the last time.</summary>
    /// <param name="off">those of <see cref="ForChapters"/> the reader has switched off</param>
    public async Task<Checked> CheckAsync(Manga m, IReadOnlyList<string> languages, bool lookAgain, CancellationToken stop, IReadOnlyCollection<string>? off = null)
    {
        bool On(string name) => off?.Contains(name) != true && !m.Doubted.Contains(name);
        var news = new List<MangaNews>();
        List<string> silent = [], asked = [];
        var more = new MangaFound { Ids = [] };
        async Task Try(string name, Func<Task> ask)
        {
            try { await ask(); lock (asked) asked.Add(name); }
            catch (Exception ex) when (ex is not OperationCanceledException || !stop.IsCancellationRequested)
            {
                Log.Write($"manga: check: {name}: {ex.GetType().Name}: {ex.Message}");
                lock (silent) silent.Add(name);
            }
        }
        string Known(string site) => m.Ids.GetValueOrDefault(site, "") is var id && id == "-" && lookAgain ? "" : id;
        var fromLink = IdsOf(m.Link);

        string dex = fromLink.GetValueOrDefault("dex", Known("dex")), mu = fromLink.GetValueOrDefault("mu", Known("mu"));
        if (On("MangaDex")) await Try("MangaDex", async () =>
        {
            if (dex.Length == 0)
            {
                var found = await FindOnDex(m, stop);
                if (found != null) { more = found; if (mu.Length == 0) mu = found.Ids.GetValueOrDefault("mu", ""); }
                dex = found?.Ids["dex"] ?? "-";
                more.Ids["dex"] = dex;
            }
            if (dex == "-") return;
            foreach (var language in languages) if (await DexNewest(dex, language, stop) is { } n) news.Add(n);
        });
        await Task.WhenAll(
            !On("MangaUpdates") ? Task.CompletedTask : Try("MangaUpdates", async () =>
            {
                if (mu.Length == 0) lock (news) more.Ids["mu"] = "-";
                if (mu.Length == 0 && await FindOnMu(m, m.Year > 0 ? m.Year : more.Year, stop) is { } it) lock (news) more.Ids["mu"] = mu = it;
                if (mu is "-" or "") return;
                var (n, over, original) = await MuNewest(mu, stop);
                lock (news)
                {
                    if (n != null) news.Add(n);
                    if (over && n != null) more = more with { Stage = "finished", Chapters = (int)n.Chapter };
                    if (original > 0) more = more with { Original = original };
                }
            }),
            !On("MangaLib") || !languages.Contains("ru") ? Task.CompletedTask : Try("MangaLib", async () =>
            {
                bool novel = m.Kind == "novel" || fromLink.ContainsKey("rlib");
                var key = novel ? "rlib" : "lib";
                var slug = fromLink.GetValueOrDefault(key, Known(key));
                if (slug.Length == 0)
                {
                    slug = (await FindOnLib(m, m.Year > 0 ? m.Year : more.Year, novel, stop))?.Ids[key] ?? "-";
                    lock (news) more.Ids[key] = slug;
                }
                if (slug != "-" && await LibNewest(slug, novel, stop) is { } n) lock (news) news.Add(n);
            }),
            m.Link.Length == 0 || fromLink.Count > 0 ? Task.CompletedTask : Try(HostOf(m.Link), async () =>
            {
                if (PageChapters.Newest(await Ask(m.Link, null, stop), m.Link) is { } n) lock (news) news.Add(new MangaNews { Source = HostOf(m.Link), Chapter = n, Link = m.Link });
            }));
        return new(news, more.Ids.Count > 0 || more.Stage.Length > 0 || more.Original > 0 ? more : null, silent, asked);
    }

    /// <summary>What the catalogues say now of titles put on the shelf long ago (is it over, how many chapters in all, a cover): by their numbers, fifty in a request. A title's <see cref="Manga.Id"/> → that.</summary>
    public async Task<Dictionary<string, MangaFound>> AnewAsync(IReadOnlyList<Manga> titles, CancellationToken stop)
    {
        var all = new Dictionary<string, MangaFound>();
        async Task From(string site, Func<string, Task<IEnumerable<MangaFound>>> ask)
        {
            var there = titles.Where(m => !all.ContainsKey(m.Id) && m.Ids.GetValueOrDefault(site, "") is { Length: > 0 } id && id.All(char.IsAsciiDigit)).ToLookup(m => m.Ids[site]);
            foreach (var some in there.Select(g => g.Key).Chunk(50))
                try { foreach (var f in await ask(string.Join(',', some))) foreach (var m in there[f.Ids.GetValueOrDefault(site, "")]) all[m.Id] = f; }
                catch (Exception ex) when (ex is not OperationCanceledException || !stop.IsCancellationRequested) { Log.Write($"manga: anew: {site}: {ex.GetType().Name}: {ex.Message}"); return; }
        }
        await From("shiki", async ids => (await ShikiMangas($"ids: \"{ids}\", limit: 50", $"limit=50&ids={ids}", stop)).Select(FromShiki));
        await From("al", async ids => Each(await Json("https://graphql.anilist.co", Query($"{{ Page(perPage: 50) {{ media(id_in: [{ids}], type: MANGA) {{ {AniFields} }} }} }}"), stop), "data", "Page", "media").Select(FromAniList));
        return all;
    }

    /// <summary>Which of these is the title: one with a number they share, else by its name and kind; of namesakes the nearest in its year, and one that is years away is another title.</summary>
    private static MangaFound? Pick(Manga m, int year, List<MangaFound> found) =>
        found.Find(f => MangaMatch.SameIds(m.Ids, f.Ids) == true) ?? found.Where(f => Is(m, f) && MangaMatch.Years(year, f.Year) <= 4).MinBy(f => MangaMatch.Years(year, f.Year));

    private static bool Is(Manga m, MangaFound f) => MangaMatch.SameIds(m.Ids, f.Ids) is var same && (same == true || same == null && MangaMatch.OneKind(m.Kind, f.Kind) && m.Names.Prepend(m.Name).Any(n => MangaMatch.HasName(f, n)));

    /// <summary>Its names a foreign catalogue may know: in Latin letters first, no more than two.</summary>
    private static List<string> ToAsk(Manga m)
    {
        var all = m.Names.Prepend(m.Name).Where(n => n.Length > 1).ToList();
        return [.. all.Where(n => n.All(c => c < 0x250 || char.IsPunctuation(c))).Take(2).Concat(all.Take(1)).Distinct().Take(2)];
    }

    private async Task<MangaFound?> FindOnDex(Manga m, CancellationToken stop)
    {
        foreach (var name in ToAsk(m)) if (Pick(m, m.Year, await DexSearch(name, 8, stop)) is { } found) return found;
        return null;
    }

    /// <summary>It knows Russian names too: the name on the shelf is asked for first.</summary>
    private async Task<MangaFound?> FindOnLib(Manga m, int year, bool novel, CancellationToken stop)
    {
        foreach (var name in ToAsk(m).Prepend(m.Name).Distinct().Take(2)) if (Pick(m, year, await LibSearch(name, novel, stop)) is { } found) return found;
        return null;
    }

    private async Task<string?> FindOnMu(Manga m, int year, CancellationToken stop)
    {
        foreach (var name in ToAsk(m))
        {
            var a = await Json("https://api.mangaupdates.com/v1/series/search", JsonSerializer.Serialize(new { search = name, perpage = 8 }, Readable), stop);
            var found = Each(a, "results").Where(r => S(r, "record", "series_id").Length > 0).Select(r => new MangaFound
            {
                Name = S(r, "record", "title"), Names = [S(r, "hit_title")], Kind = S(r, "record", "type").Contains("novel", StringComparison.OrdinalIgnoreCase) ? "novel" : "",
                Year = int.TryParse(S(r, "record", "year"), out int y) ? y : 0, Ids = Ids(("mu", S(r, "record", "series_id"))),
            }).ToList();
            if (Pick(m, year, found) is { } it) return it.Ids["mu"];
        }
        return null;
    }

    private async Task<MangaNews?> DexNewest(string id, string language, CancellationToken stop)
    {
        var a = await Json($"https://api.mangadex.org/manga/{id}/feed?limit=5&translatedLanguage[]={language}&order[chapter]=desc&includes[]=scanlation_group{DexRatings}&contentRating[]=pornographic", null, stop);
        var c = Each(a, "data").MaxBy(x => D(x, "attributes", "chapter"));   // (those without a number may stand first)
        double n = D(c, "attributes", "chapter");
        if (n <= 0) return null;
        return new MangaNews
        {
            Source = "MangaDex", Chapter = n, Language = language, At = Day(S(c, "attributes", "readableAt")) ?? Day(S(c, "attributes", "publishAt")),
            By = string.Join(", ", Each(c, "relationships").Where(r => S(r, "type") == "scanlation_group").Select(r => S(r, "attributes", "name")).Where(g => g.Length > 0)), Link = "https://mangadex.org/chapter/" + S(c, "id"),
        };
    }

    /// <summary>"200 Chapters (Ongoing)" among what is written there of the original by hand.</summary>
    private static readonly Regex MuOriginal = new(@"^\W*(\d{1,4})\+?\s+(?:chapters?|chs?\.?|episodes?)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private async Task<(MangaNews?, bool Over, int Original)> MuNewest(string id, CancellationToken stop)
    {
        var a = await Json("https://api.mangaupdates.com/v1/series/" + id, null, stop);
        double n = D(a, "latest_chapter");
        return (n <= 0 ? null : new MangaNews { Source = "MangaUpdates", Chapter = n, Link = S(a, "url") }, At(a, "completed").ValueKind == JsonValueKind.True,
            MuOriginal.Matches(S(a, "status")).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max());
    }

    // ================================================================ a reader's own list

    public sealed record Listed(MangaFound Title, string State, double Read, int Score);

    /// <summary>The public list of this reader. Null: there is nobody of that name (or the list is closed).</summary>
    public async Task<List<Listed>?> ListAsync(string site, string nick, CancellationToken stop)
    {
        nick = nick.Trim().TrimStart('@');
        if (nick.Contains('/')) nick = Uri.UnescapeDataString(nick.TrimEnd('/').Split('/').Last(p => p.Length > 0 && p is not ("list" or "manga" or "mangalist")));   // the address of the page will do
        if (nick.Length == 0) return null;
        try { return site == "anilist" ? await AniListOf(nick, stop) : await ShikimoriOf(nick, stop); }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) { return null; }
    }

    private async Task<List<Listed>?> ShikimoriOf(string nick, CancellationToken stop)
    {
        var user = S(await Shiki($"/api/users/{Uri.EscapeDataString(nick)}?is_nickname=1", null, stop), "id");
        if (user.Length == 0) return null;
        var rates = await Shiki($"/api/v2/user_rates?user_id={user}&target_type=Manga", null, stop);
        if (rates.ValueKind != JsonValueKind.Array) return null;
        var mine = rates.EnumerateArray().Where(r => S(r, "target_id").Length > 0).GroupBy(r => S(r, "target_id")).ToDictionary(g => g.Key, g => g.First());
        var all = new List<Listed>();
        foreach (var some in mine.Keys.Chunk(50))
        {
            var ids = string.Join(',', some);
            foreach (var t in await ShikiMangas($"ids: \"{ids}\", limit: 50", $"limit=50&ids={ids}", stop))
                if (mine.TryGetValue(S(t, "id"), out var r))
                    all.Add(new Listed(FromShiki(t), S(r, "status") switch { "watching" or "rewatching" => "reading", "completed" => "finished", "dropped" => "dropped", _ => "planned" }, D(r, "chapters"), Math.Min(10, I(r, "score"))));
        }
        return all;
    }

    private async Task<List<Listed>?> AniListOf(string name, CancellationToken stop)
    {
        var a = await Json("https://graphql.anilist.co", Query($"{{ MediaListCollection(userName: {Quoted(name)}, type: MANGA) {{ lists {{ entries {{ status progress score(format: POINT_10) media {{ {AniFields} }} }} }} }} }}"), stop);
        if (At(a, "data", "MediaListCollection").ValueKind != JsonValueKind.Object) return null;
        return [.. Each(a, "data", "MediaListCollection", "lists").SelectMany(l => Each(l, "entries")).DistinctBy(e => S(e, "media", "id")).Select(e => new Listed(FromAniList(At(e, "media")),
            S(e, "status") switch { "CURRENT" or "REPEATING" => "reading", "COMPLETED" => "finished", "DROPPED" => "dropped", _ => "planned" }, D(e, "progress"), Math.Min(10, I(e, "score"))))];
    }

    // ================================================================ covers and addresses

    /// <summary>A picture's bytes, or null (none there, or not a picture).</summary>
    public Task<byte[]?> PictureAsync(string url, CancellationToken stop) => CoverArt.FetchAsync(_http, url, stop);

    public static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.StartsWith("www.", StringComparison.Ordinal) ? u.Host[4..] : u.Host : "";

    private static readonly Regex DexLink = new(@"^https?://(?:www\.)?mangadex\.org/title/([0-9a-f-]{36})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MuLink = new(@"^https?://(?:www\.)?mangaupdates\.com/series/([0-9a-z]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex LibLink = new(@"^https?://(?:www\.)?(mangalib|ranobelib)\.\w+/(?:[a-z]{2}/)?(?:(?:manga|book)/)?(\d+--[^/?#]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>A page of a catalogue that can be asked properly is not read as a page.</summary>
    internal static Dictionary<string, string> IdsOf(string link) =>
        DexLink.Match(link) is { Success: true } d ? new() { ["dex"] = d.Groups[1].Value.ToLowerInvariant() }
        : LibLink.Match(link) is { Success: true } l ? new() { [l.Groups[1].Value.StartsWith('r') ? "rlib" : "lib"] = Uri.UnescapeDataString(l.Groups[2].Value) }
        : MuLink.Match(link) is { Success: true } u && MuNumber(u.Groups[1].Value) is { Length: > 0 } mu ? new() { ["mu"] = mu } : [];
}

/// <summary>Own: the newest chapter a page tells of, whatever site it is: the largest number that stands by the word "chapter". Pure.</summary>
public static class PageChapters
{
    private const string Number = @"(\d{1,4}(?:[.,]\d{1,2})?)(?![\d%])";
    private static readonly Regex[] Ways =
    [
        new($@"(?<!\p{{L}})(?:глав[аыу]|гл\.|chapter|chap\.?|ch\.|эпизод|episode|ep\.|выпуск|часть)\s*[#№:–—-]?\s*{Number}", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new($@"[/_-](?:chapter|glava|ch|episode|ep)[-_/]?(\d{{1,4}})(?=[""'/?#&\s_-])", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new($@"""(?:chapter|chapter_?number|chap_?num|last_?chapter|latest_?chapter)""\s*:\s*""?{Number}""?", RegexOptions.Compiled | RegexOptions.IgnoreCase),
        new(@"/vol\d{1,3}/(\d{1,4})(?=[""'/?#&\s])", RegexOptions.Compiled | RegexOptions.IgnoreCase),   // readmanga and those made like it: /name/vol12/123
    ];

    /// <param name="address">the page's own: links that go on from it to a number ("/manga/name" → "/manga/name/3/45") lead to its chapters</param>
    public static double? Newest(string html, string address = "")
    {
        html = WebUtility.HtmlDecode(Regex.Replace(html, @"<!--.*?-->|</?(?:span|b|strong|i|em)\b[^>]*>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase));
        var all = new SortedSet<double>();
        IEnumerable<Regex> ways = Ways;
        if (Uri.TryCreate(address, UriKind.Absolute, out var at) && at.AbsolutePath.TrimEnd('/') is { Length: > 2 } path)
            ways = ways.Append(new Regex(Regex.Escape(Uri.UnescapeDataString(path)) + @"(?:/v?\d{1,3})?/[a-z-]{0,12}?(\d{1,4}(?:\.\d{1,2})?)(?=[""'/?#&\s])", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2)));
        foreach (var way in ways)
            foreach (Match m in way.Matches(html))
                if (double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0) all.Add(n);
        return Top(all);
    }

    /// <summary>The largest of these, but for a year or somebody else's number: it stands far above the rest, and the chapters of one title stand close together.</summary>
    internal static double? Top(IEnumerable<double> numbers)
    {
        var all = new SortedSet<double>(numbers.Where(n => n > 0));
        while (all.Count > 1)
        {
            double top = all.Max, next = all.Where(n => n < top).Max();
            if (top - next <= Math.Max(20, next * 0.5)) break;
            all.Remove(top);
        }
        return all.Count == 0 ? null : all.Max;
    }
}
