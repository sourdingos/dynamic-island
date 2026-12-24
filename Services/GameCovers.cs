using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DynamicIsland.Services;

/// <summary>
/// Own: covers for the games of «Развлечения», whatever shop they are from. First what this computer has: what Epic's launcher knows
/// of its games, the Xbox app's pictures in the game's own folder. Then, if the player lets it, the open pages of Steam, GOG and
/// Wikipedia, asked by the game's name alone: no key, no account. Only a game of that very name is taken by itself; what is merely
/// like it is offered to the player.
/// </summary>
public sealed class GameCovers : IDisposable
{
    /// <summary>A picture that may be this game's: whose it is, what the game is called there, addresses or files (the best first).</summary>
    public sealed record Offer(string Source, string Name, List<string> Pictures, bool Same);

    private readonly HttpClient _http;

    public GameCovers(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 12 << 20 };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(MangaSources.UserAgent);
    }

    public void Dispose() => _http.Dispose();

    /// <summary>The sites that gave no answer the last time they were asked.</summary>
    public List<string> Silent { get; } = [];

    // ================================================================ asking

    /// <summary>The first cover that is surely this game's, as a picture; null: none.</summary>
    /// <param name="online">the open pages may be asked by the game's name (a shop's own picture of its own game may always be fetched)</param>
    public async Task<byte[]?> FirstAsync(Game g, bool online, CancellationToken stop)
    {
        foreach (var o in await Task.Run(() => OfTheShop(g), stop))
            if (await Bring(o) is { } own) return own;
        if (!online) return null;
        Silent.Clear();
        foreach (var ask in ByName(g))
            foreach (var o in (await ask(stop)).Where(o => o.Same))
                if (await Bring(o) is { } found) return found;
        return null;

        async Task<byte[]?> Bring(Offer o)
        {
            foreach (var p in o.Pictures) if (await PictureAsync(p, stop) is { Length: > 0 } bytes) return bytes;
            return null;
        }
    }

    /// <summary>All there is by this name, the very same first: for the player to choose from.</summary>
    public async Task<List<Offer>> AllAsync(Game g, string name, CancellationToken stop)
    {
        Silent.Clear();
        var own = await Task.Run(() => OfTheShop(g), stop);
        var asked = await Task.WhenAll(ByName(new Game { Name = name, Shop = g.Shop, ShopId = g.ShopId }).Select(ask => ask(stop)));
        return [.. own.Concat(asked.SelectMany(a => a)).Where(o => o.Pictures.Count > 0).OrderByDescending(o => o.Same).DistinctBy(o => o.Pictures[0]).Take(12)];
    }

    private IEnumerable<Func<CancellationToken, Task<List<Offer>>>> ByName(Game g)
    {
        string name = g.Name;
        if (g.Shop == "steam" && g.ShopId.Length > 0) yield return stop => Try("Steam", stop, async () => (await SteamItems([g.ShopId], stop)).Select(p => new Offer("Steam", name, p.Value, true)));
        if (g.Shop == "gog" && g.ShopId.Length > 0) yield return stop => Try("GOG", stop, async () => FromGogGame(await Ask($"https://api.gog.com/v2/games/{Uri.EscapeDataString(g.ShopId)}?locale=en-US", stop)) is { } box ? [new Offer("GOG", name, [box], true)] : []);
        yield return stop => Try("Steam", stop, async () =>
        {
            bool russian = name.Any(c => c is >= 'а' and <= 'я' or >= 'А' and <= 'Я');
            var found = FromSteamSearch(await Ask($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(name)}&l={(russian ? "russian&cc=RU" : "english&cc=US")}", stop)).OrderByDescending(f => SameGame(f.Name, name)).Take(6).ToList();
            if (found.Count == 0) return [];
            var pictures = await SteamItems(found.Select(f => f.Id), stop);
            return found.Select(f => new Offer("Steam", f.Name, pictures.GetValueOrDefault(f.Id) ?? SteamPictures(f.Id), SameGame(f.Name, name)));
        });
        yield return stop => Try("GOG", stop, async () => FromGogCatalog(await Ask($"https://catalog.gog.com/v1/catalog?limit=6&query=like:{Uri.EscapeDataString(name)}&productType=in:game&countryCode=US&locale=en-US&currencyCode=USD", stop), name));
        foreach (var tongue in name.Any(c => c is >= 'а' and <= 'я' or >= 'А' and <= 'Я') ? new[] { "ru", "en" } : ["en"])
            yield return stop => Try("Wikipedia", stop, async () => FromWikipedia(await Ask($"https://{tongue}.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&generator=search&gsrlimit=6&gsrsearch={Uri.EscapeDataString(name + (tongue == "ru" ? " компьютерная игра" : " video game"))}&prop=pageimages%7Cdescription&piprop=thumbnail&pithumbsize=640&pilicense=any", stop), name));
    }

    private async Task<List<Offer>> Try(string site, CancellationToken stop, Func<Task<IEnumerable<Offer>>> ask)
    {
        try { return [.. await ask()]; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidOperationException or KeyNotFoundException)
        {
            if (stop.IsCancellationRequested) throw;   // nobody waits for it any more
            lock (Silent) if (!Silent.Contains(site)) Silent.Add(site);
            Log.Write($"covers: {site}: {ex.GetType().Name}");
            return [];
        }
    }

    private async Task<string> Ask(string url, CancellationToken stop)
    {
        using var a = await _http.GetAsync(url, stop);
        a.EnsureSuccessStatusCode();
        return await a.Content.ReadAsStringAsync(stop);
    }

    /// <summary>A file's bytes, or a picture from the internet; null: not there, or no picture.</summary>
    public async Task<byte[]?> PictureAsync(string at, CancellationToken stop)
    {
        if (Path.IsPathFullyQualified(at) && !at.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            try { return File.Exists(at) ? await File.ReadAllBytesAsync(at, stop) : null; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
        if (!at.Contains(SteamNetworks[0], StringComparison.Ordinal)) return await CoverArt.FetchAsync(_http, at, stop);
        for (int i = 0; i < SteamNetworks.Length; i++)
        {
            bool answered = true;
            var bytes = await CoverArt.FetchAsync(_http, at.Replace(SteamNetworks[0], SteamNetworks[_network]), stop, () => answered = false);
            if (answered) return bytes;
            _network = (_network + 1) % SteamNetworks.Length;   // the next picture is asked for there at once
        }
        return null;
    }

    // ================================================================ Steam

    /// <summary>Steam keeps the same pictures in several networks, and not each of them is reached from everywhere.</summary>
    private static readonly string[] SteamNetworks = ["shared.fastly.steamstatic.com", "shared.akamai.steamstatic.com", "shared.cloudflare.steamstatic.com"];
    private int _network;

    /// <summary>What the shop's search found: number and name (games only).</summary>
    internal static List<(string Id, string Name)> FromSteamSearch(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        return [.. items.EnumerateArray().Where(i => S(i, "type") is "" or "app" or "game").Select(i => (S(i, "id"), S(i, "name"))).Where(i => i.Item1.Length > 0 && i.Item2.Length > 0)];
    }

    private async Task<Dictionary<string, List<string>>> SteamItems(IEnumerable<string> ids, CancellationToken stop)
    {
        var numbers = ids.Where(i => i.All(char.IsAsciiDigit)).ToList();
        var ask = "{\"ids\":[" + string.Join(",", numbers.Select(i => "{\"appid\":" + i + "}")) + "],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_assets\":true}}";
        Dictionary<string, List<string>> found;
        try { found = FromSteamItems(await Ask("https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(ask), stop)); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException) { found = []; }
        foreach (var i in numbers) if (!found.ContainsKey(i)) found[i] = SteamPictures(i);
        return found;
    }

    /// <summary>Where the pictures of older games lie; those of newer ones have a name of their own, only told by <see cref="FromSteamItems"/>.</summary>
    private static List<string> SteamPictures(string id) =>
        [$"https://{SteamNetworks[0]}/store_item_assets/steam/apps/{id}/library_600x900.jpg", $"https://{SteamNetworks[0]}/store_item_assets/steam/apps/{id}/header.jpg"];

    internal static Dictionary<string, List<string>> FromSteamItems(string json)
    {
        var found = new Dictionary<string, List<string>>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var r) || !r.TryGetProperty("store_items", out var items) || items.ValueKind != JsonValueKind.Array) return found;
        foreach (var i in items.EnumerateArray())
        {
            string id = S(i, "appid") is { Length: > 0 } app ? app : S(i, "id");
            if (id.Length == 0 || !i.TryGetProperty("assets", out var a) || S(a, "asset_url_format") is not { Length: > 0 } way) continue;
            var pictures = new[] { "library_capsule", "library_capsule_2x", "header" }.Select(k => S(a, k)).Where(f => f.Length > 0)
                .Select(f => $"https://{SteamNetworks[0]}/store_item_assets/" + way.Replace("${FILENAME}", f)).ToList();
            if (pictures.Count > 0) found[id] = pictures;
        }
        return found;
    }

    // ================================================================ GOG, Wikipedia

    internal static string? FromGogGame(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("_links", out var l) && l.TryGetProperty("boxArtImage", out var b) && S(b, "href") is { Length: > 8 } href ? href : null;
    }

    internal static List<Offer> FromGogCatalog(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("products", out var all) || all.ValueKind != JsonValueKind.Array) return [];
        return [.. all.EnumerateArray().Select(p => new Offer("GOG", S(p, "title"), [.. new[] { S(p, "coverVertical"), S(p, "coverHorizontal") }.Where(u => u.StartsWith("http", StringComparison.Ordinal))], SameGame(S(p, "title"), name))).Where(o => o.Pictures.Count > 0)];
    }

    private static readonly Regex Aside = new(@"\s*\((\d{4} )?(video game|computer game|game|video game series|игра|компьютерная игра|серия игр)[^)]*\)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Articles about games only: their short description or their title says so.</summary>
    internal static List<Offer> FromWikipedia(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("pages", out var pages) || pages.ValueKind != JsonValueKind.Array) return [];
        var found = new List<(int At, Offer Offer)>();
        foreach (var p in pages.EnumerateArray())
        {
            string title = S(p, "title"), about = S(p, "description").ToLowerInvariant();
            bool game = Aside.IsMatch(title) || about.Contains("game") || about.Contains("игра");
            if (!game || about.Contains("series") || about.Contains("серия") || !p.TryGetProperty("thumbnail", out var t) || S(t, "source") is not { Length: > 0 } picture) continue;
            title = Aside.Replace(title, "");
            found.Add((int.TryParse(S(p, "index"), out int at) ? at : 99, new Offer("Wikipedia", title, [picture], SameGame(title, name))));
        }
        return [.. found.OrderBy(f => f.At).Select(f => f.Offer)];
    }

    // ================================================================ on this computer

    /// <summary>The pictures its own shop has given for this very game.</summary>
    private static List<Offer> OfTheShop(Game g)
    {
        try
        {
            var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (g.Shop == "epic" && Path.Combine(data, "Epic", "EpicGamesLauncher", "Data", "Catalog", "catcache.bin") is var cache && File.Exists(cache) && new FileInfo(cache).Length < 60 << 20)
                return FromEpicCatalog(File.ReadAllText(cache), EpicItem(g.Launch), g.Name) is { Count: > 0 } p ? [new Offer("Epic Games", g.Name, p, true)] : [];
            if (g.Shop == "xbox" && Path.Combine(g.Folder, "Content", "MicrosoftGame.Config") is var config && File.Exists(config))
                return FromXboxConfig(File.ReadAllText(config)).Select(f => Path.Combine(g.Folder, "Content", f)).Where(File.Exists).ToList() is { Count: > 0 } x ? [new Offer("Xbox", g.Name, x, true)] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException or System.Xml.XmlException or ArgumentException) { Log.Write("covers: the shop's: " + ex.GetType().Name); }
        return [];
    }

    /// <summary>The number of the game in Epic's catalogue, out of the link that starts it.</summary>
    internal static string EpicItem(string launch) => launch.Split("%3A") is { Length: 3 } parts ? parts[1] : "";

    /// <summary>What Epic's launcher keeps of its catalogue: a list in JSON, wrapped in base64.</summary>
    internal static List<string> FromEpicCatalog(string text, string item, string name)
    {
        using var doc = JsonDocument.Parse(Convert.FromBase64String(text.Trim()));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return [];
        var all = doc.RootElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).ToList();
        var mine = all.Find(e => item.Length > 0 && S(e, "id") == item);
        if (mine.ValueKind != JsonValueKind.Object) mine = all.Find(e => SameGame(S(e, "title"), name));
        if (mine.ValueKind != JsonValueKind.Object || !mine.TryGetProperty("keyImages", out var pictures) || pictures.ValueKind != JsonValueKind.Array) return [];
        string[] kinds = ["DieselGameBoxTall", "OfferImageTall", "DieselGameBox", "OfferImageWide", "Thumbnail"];
        return [.. pictures.EnumerateArray().Select(p => (Kind: Array.IndexOf(kinds, S(p, "type")), Url: S(p, "url"))).Where(p => p.Kind >= 0 && p.Url.StartsWith("https", StringComparison.Ordinal)).OrderBy(p => p.Kind).Select(p => p.Url)];
    }

    /// <summary>The pictures a game of the Xbox app shows itself by, as files beside its description.</summary>
    internal static List<string> FromXboxConfig(string xml)
    {
        var shell = XDocument.Parse(xml).Descendants().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals");
        if (shell == null) return [];
        return [.. new[] { "Square480x480Logo", "SplashScreenImage", "Square150x150Logo", "StoreLogo" }.Select(k => (string?)shell.Attribute(k) ?? "").Where(f => f.Length > 0 && !f.Contains("..") && !Path.IsPathRooted(f)).Select(f => f.Replace('/', '\\'))];
    }

    private static string S(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : "" : "";

    // ================================================================ is it the same game

    private static readonly HashSet<string> Empty = ["the", "edition", "goty", "definitive", "complete", "deluxe", "ultimate", "standard", "premium", "enhanced", "special", "gold", "издание", "of", "year", "game"];
    private static readonly Dictionary<string, string> Numerals = new() { ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9", ["x"] = "10", ["xi"] = "11", ["xii"] = "12", ["xiii"] = "13", ["xiv"] = "14", ["xv"] = "15", ["xvi"] = "16" };

    /// <summary>"The Witcher® 3: Wild Hunt - Complete Edition" and "Witcher III Wild Hunt" are one game; "Witcher 3" and "Witcher 2" are not.</summary>
    internal static bool SameGame(string a, string b)
    {
        string p = Core(a), q = Core(b);
        return p.Length > 0 && p == q;
        static string Core(string name)
        {
            var words = GameShelf.Plain(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => Numerals.GetValueOrDefault(w, w)).ToList();
            var own = words.Where(w => !Empty.Contains(w)).ToList();
            return string.Concat(own.Count > 0 ? own : words);
        }
    }
}
