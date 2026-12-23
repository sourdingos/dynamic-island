using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the "Нравится" button of Yandex Music's player. In the island's own player the page is asked for it (two short
/// scripts, <see cref="Look"/> and <see cref="Press"/>). In the service's program and in a browser it is found as a screen
/// reader finds it (<see cref="PlayerLike"/>), in the windows listed here. Nothing goes anywhere, and no account or key of the
/// service is needed.
/// </summary>
public static class YandexLike
{
    // ---------------------------------------------------------------- the island's own player: the page itself

    // the player's bar at the bottom of the page; the names are the site's own marks for its tests, the label is what a screen
    // reader says. Without the marks: the last such button with a player's buttons round it, never one of a list's row
    private const string Find = """
        const names = ['Нравится', 'Like'];
        const likes = part => [...part.querySelectorAll('button')].filter(b => b.dataset.testId === 'LIKE_BUTTON' || b.hasAttribute('aria-pressed') && names.includes((b.getAttribute('aria-label') || '').trim()));
        const player = b => { for (let p = b.parentElement; p && likes(p).length === 1; p = p.parentElement) if (p.querySelectorAll('button').length >= 5) return true; return false; };
        const like = [...document.querySelectorAll('[data-test-id^="PLAYERBAR"]')].flatMap(likes).pop() || likes(document).filter(player).pop();
        const on = b => (b.getAttribute('aria-pressed') ?? b.getAttribute('aria-checked')) === 'true';
        """;

    public const string Look = "(() => { " + Find + " return !like ? 'none' : on(like) ? 'on' : 'off'; })()";
    public const string Press = "(() => { " + Find + " if (!like) return 'none'; like.click(); return 'pressed'; })()";

    /// <summary>What a script answered (JSON, as WebView2 gives it).</summary>
    public static PlayerLike.Answer Read(string? json) => json?.Trim('"') switch { "on" => PlayerLike.Answer.On, "off" => PlayerLike.Answer.Off, _ => PlayerLike.Answer.NoButton };

    // ---------------------------------------------------------------- which windows

    private static readonly string[] Browsers = ["chrome", "msedge", "browser", "firefox", "opera", "brave", "vivaldi"];

    /// <summary>Yandex Music's own program: its windows, also the ones it has put away into the tray.</summary>
    public static List<IntPtr> ProgramWindows() => WindowsOf(p => p.Contains("яндекс музыка", StringComparison.OrdinalIgnoreCase) || p.Contains("yandexmusic", StringComparison.OrdinalIgnoreCase) || p.Contains("yandex music", StringComparison.OrdinalIgnoreCase), hiddenToo: true);

    /// <summary>Browsers whose tab in front is this song or the service (a tab at the back can't be reached: the browser doesn't show it to anyone).</summary>
    public static List<IntPtr> BrowserWindows(string song) => WindowsOf(p => Browsers.Contains(p.ToLowerInvariant()), hiddenToo: false)
        .Where(h => Native.WindowText(h) is var t && (song.Length > 0 && t.Contains(song, StringComparison.OrdinalIgnoreCase) || MusicSources.Find("", t)?.Name == Service)).ToList();

    public const string Service = "Яндекс Музыка";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);

    private static List<IntPtr> WindowsOf(Func<string, bool> program, bool hiddenToo)
    {
        var names = new Dictionary<uint, bool>();
        var found = new List<IntPtr>();
        for (var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, null, null))
        {
            if (!hiddenToo && !Native.IsWindowVisible(h)) continue;
            if (Native.ClassName(h) is not ("Chrome_WidgetWin_1" or "Chrome_WidgetWin_0" or "MozillaWindowClass")) continue;
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (!names.TryGetValue(pid, out bool ours))
            {
                try { using var p = Process.GetProcessById((int)pid); ours = program(p.ProcessName); }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException) { ours = false; }   // gone meanwhile
                names[pid] = ours;
            }
            if (ours && Native.WindowText(h).Length > 0) found.Add(h);
        }
        return found;
    }
}
