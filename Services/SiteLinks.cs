using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>
/// Sites pinned beside the programs on Home. Nothing is fetched for them: a site is shown by the first letter of its name
/// on a colour of its own, always the same one.
/// </summary>
public static partial class SiteLinks
{
    [GeneratedRegex(@"^(https?://)?[\w-]+(\.[\w-]+)+(:\d+)?([/?#]\S*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    // "notes.txt" typed into the search is a file someone looks for, not a site
    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
        { "exe", "lnk", "msi", "bat", "cmd", "txt", "doc", "docx", "xls", "xlsx", "pdf", "png", "jpg", "jpeg", "zip", "rar", "7z", "mp3", "mp4", "dll" };

    public static bool IsSite(string path) => SafeShell.IsWebUrl(path);

    /// <summary>"ya.ru", "https://mail.google.com/mail" → the address to open; null: not an address.</summary>
    public static string? AddressFrom(string? typed)
    {
        var q = typed?.Trim() ?? "";
        if (!Address().IsMatch(q)) return null;
        var url = q.Contains("://") ? q : "https://" + q;
        if (!SafeShell.IsWebUrl(url, out var u)) return null;
        var last = u!.Host[(u.Host.LastIndexOf('.') + 1)..];
        if (last.Length < 2 || !last.Any(char.IsLetter) || (!q.Contains("://") && u.AbsolutePath == "/" && Files.Contains(last))) return null;
        return u.OriginalString;
    }

    /// <summary>"https://www.youtube.com/feed" → "youtube.com".</summary>
    public static string NameOf(string url)
    {
        if (!SafeShell.IsWebUrl(url, out var u)) return url;
        return u!.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;
    }

    private static readonly (string Top, string Bottom)[] Colors =
    [
        ("#3A9BFF", "#0A6CE0"), ("#FF6B61", "#E0352B"), ("#4AE06F", "#22B348"), ("#FFB340", "#F08A00"),
        ("#8E8CF8", "#5E5CE6"), ("#FF5C7F", "#E0264F"), ("#40C8E0", "#1E9AB0"), ("#B98CFF", "#8A4FE0"),
    ];

    /// <summary>What stands for a site: its letter and its colours.</summary>
    public static (string Letter, string Top, string Bottom) Badge(string url)
    {
        var name = NameOf(url);
        int hash = 0;
        foreach (char c in name.ToLowerInvariant()) hash = unchecked(hash * 31 + c);
        var (top, bottom) = Colors[(int)((uint)hash % Colors.Length)];
        return (name.Length == 0 ? "?" : name[..1].ToUpperInvariant(), top, bottom);
    }
}
