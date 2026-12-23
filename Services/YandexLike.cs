using System.Diagnostics;
using System.Runtime.InteropServices;
using Accessibility;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the "Нравится" button of Yandex Music's player. In the island's own player the page is asked for it (two short
/// scripts, <see cref="Look"/> and <see cref="Press"/>). In the service's program and in a browser it is found as a screen
/// reader finds it: Windows' accessibility gives a window's buttons, their names and whether they are pressed. Nothing else of
/// the window is kept, nothing goes anywhere, and no account or key of the service is needed.
///
/// A window that isn't on the screen (folded away, in the tray, wholly covered) doesn't tell of what changes in its page: the
/// button still says what it said of the song before. Its word is taken only if the player's bar has the song that plays now;
/// otherwise the window is shown for a moment before the button is pressed, or a like given long ago would be taken back.
/// </summary>
public sealed class YandexLike
{
    /// <summary>What became of it: no window of the player to look in, a window without such a button (another tab, a page not ready), a button whose word is of another song, or the button's state.</summary>
    public enum Answer { NoWindow, NoButton, Unsure, Off, On }

    // ---------------------------------------------------------------- the island's own player: the page itself

    // the player's bar at the bottom of the page; the names are the site's own marks for its tests, the label is what a screen reader says
    private const string Find = """
        const bar = document.querySelector('[data-test-id^="PLAYERBAR"]') || document;
        const names = ['Нравится', 'Like'];
        const like = bar.querySelector('[data-test-id="LIKE_BUTTON"]') || document.querySelector('[data-test-id="LIKE_BUTTON"]')
          || [...document.querySelectorAll('button[aria-pressed]')].filter(b => names.includes((b.getAttribute('aria-label') || '').trim())).pop();
        const on = b => (b.getAttribute('aria-pressed') ?? b.getAttribute('aria-checked')) === 'true';
        """;

    public const string Look = "(() => { " + Find + " return !like ? 'none' : on(like) ? 'on' : 'off'; })()";
    public const string Press = "(() => { " + Find + " if (!like) return 'none'; like.click(); return 'pressed'; })()";

    /// <summary>What a script answered (JSON, as WebView2 gives it).</summary>
    public static Answer Read(string? json) => json?.Trim('"') switch { "on" => Answer.On, "off" => Answer.Off, _ => Answer.NoButton };

    // ---------------------------------------------------------------- a window of another program

    private static readonly string[] Names = ["Нравится", "Like"];
    private const int Page = 0x0F, PushButton = 0x2B, CheckButton = 0x2C, Pressed = 0x8, Checked = 0x10, Unavailable = 0x1, Invisible = 0x8000, Offscreen = 0x10000;   // as Windows' accessibility numbers them
    private const uint Client = 0xFFFFFFFC;

    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible? found);
    [DllImport("oleacc.dll")] private static extern int AccessibleChildren(IAccessible of, int from, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] children, out int got);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);

    // the button found last: asked again without looking through the page, as long as it answers
    private IAccessible? _button;
    private IntPtr _of;
    private readonly Lock _one = new();   // one look at a time
    // pressed while its window wasn't on the screen: what the song's button is since, and what it goes on saying
    private readonly Dictionary<string, (Answer Is, Answer Says)> _pressed = [];

    /// <summary>Is it pressed for this song? The windows to look in, the likeliest first. Not on the island's thread: a page has thousands of parts.</summary>
    public Answer Ask(IReadOnlyList<IntPtr> windows, string song, CancellationToken stop)
    {
        lock (_one) return Pick(windows, song, stop) is { } b ? Read(b, song) : windows.Count == 0 ? Answer.NoWindow : Answer.NoButton;
    }

    /// <summary>Pressed until it is as wanted (once: it is a switch); the state it is in after that.</summary>
    public Answer Set(IReadOnlyList<IntPtr> windows, string song, bool on, CancellationToken stop)
    {
        lock (_one)
        {
            var b = Pick(windows, song, stop);
            var now = b != null ? Read(b, song) : windows.Count == 0 ? Answer.NoWindow : Answer.NoButton;
            var want = on ? Answer.On : Answer.Off;
            if (now is Answer.On or Answer.Off) return Push(windows, song, b!, now, want, stop);
            // not to be believed, or not found at all, and the window isn't on the screen: there it tells the truth
            var h = _of != IntPtr.Zero ? _of : windows.FirstOrDefault(w => !OnScreen(w));
            if (h == IntPtr.Zero || OnScreen(h)) return now;
            using (new Shown(h))
            {
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 3000 && !stop.IsCancellationRequested)
                {
                    Thread.Sleep(40);
                    if ((b = Pick(windows, song, stop)) == null) continue;
                    // it has the song now; or it calls it by another name: then it has had time enough
                    if (!HasSong(b, song) && clock.ElapsedMilliseconds < 900) continue;
                    return StateOf(b) is var state and (Answer.On or Answer.Off) ? Push(windows, song, b, state, want, stop) : Answer.NoButton;
                }
            }
            return now;
        }
    }

    private Answer Push(IReadOnlyList<IntPtr> windows, string song, IAccessible b, Answer now, Answer want, CancellationToken stop, bool again = false)
    {
        if (now == want) return want;
        var says = StateOf(b);
        try { b.accDoDefaultAction(0); }
        catch (Exception e) when (Gone(e))
        {
            Forget();
            // not pressed: the page has put another button in its place meanwhile. That one, once
            if (!again && Pick(windows, song, stop) is { } other && StateOf(other) is var state and (Answer.On or Answer.Off)) return Push(windows, song, other, state, want, stop, again: true);
            Log.Write("yandex like: the button didn't take the press: " + e.Message);
            return Answer.NoButton;
        }
        bool seen = OnScreen(_of);
        // the page answers in its own time, and may put another button in place of this one; off the screen it hardly ever says so
        for (int i = 0; i < (seen ? 20 : 5) && !stop.IsCancellationRequested; i++)
        {
            Thread.Sleep(80);
            if (_button == null && Pick(windows, song, stop) == null) continue;
            if (StateOf(_button!) is var state && state != says && state == want) { _pressed.Remove(song); return want; }
        }
        if (_button == null) return Answer.NoButton;
        if (seen) return StateOf(_button);
        // off the screen it took the press, and won't say so until it is seen
        if (_pressed.Count > 200) _pressed.Clear();
        _pressed[song] = (want, says);
        return want;
    }

    /// <summary>The button's word, if it can be taken for this song.</summary>
    private Answer Read(IAccessible b, string song)
    {
        var says = StateOf(b);
        if (says == Answer.NoButton) return says;
        bool seen = OnScreen(_of);
        if (seen) _pressed.Clear();   // it speaks for itself again
        else if (!HasSong(b, song)) return Answer.Unsure;
        else if (_pressed.TryGetValue(song, out var p) && p.Says == says) return p.Is;
        return says;
    }

    /// <summary>Is any of the window to be seen? One that isn't draws nothing, and tells nothing new.</summary>
    internal static bool OnScreen(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || Native.Cloaked(h) || !Native.GetWindowRect(h, out var r)) return false;
        for (int i = 1; i < 12; i++)
            for (int j = 1; j < 12; j++)
                if (Native.RootWindow(Native.WindowFromPoint(new Native.POINT { X = r.Left + (r.Right - r.Left) * i / 12, Y = r.Top + (r.Bottom - r.Top) * j / 12 })) == h) return true;
        return false;
    }

    /// <summary>A window shown for a moment, over the others and without the keyboard, and put back as it was.</summary>
    private sealed class Shown : IDisposable
    {
        private const uint NoMove = 0x2, NoSize = 0x1, NoActivate = 0x10, NoOwner = 0x200, Keep = NoMove | NoSize | NoActivate | NoOwner;
        private readonly IntPtr _h, _above;
        private readonly bool _hidden, _folded, _onTop;

        public Shown(IntPtr h)
        {
            _h = h;
            (_hidden, _folded, _onTop) = (!Native.IsWindowVisible(h), Native.IsIconic(h), (Native.GetWindowLong(h, -20) & 0x8) != 0);   // GWL_EXSTYLE, WS_EX_TOPMOST
            _above = Native.PreviousWindow(h);
            if (_folded) Native.ShowWindow(h, 4); else if (_hidden) Native.ShowWindow(h, 8);   // SW_SHOWNOACTIVATE, SW_SHOWNA
            Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, Keep);   // HWND_TOPMOST
        }

        public void Dispose()
        {
            if (!_onTop) Native.SetWindowPos(_h, new IntPtr(-2), 0, 0, 0, 0, Keep);   // HWND_NOTOPMOST
            if (_folded) Native.ShowWindow(_h, 7);   // SW_SHOWMINNOACTIVE
            if (_hidden) Native.ShowWindow(_h, 0);
            if (!_folded && !_hidden && _above != IntPtr.Zero) Native.SetWindowPos(_h, _above, 0, 0, 0, 0, Keep);   // under the one that was over it
        }
    }

    /// <summary>Is this song the one in the player's bar, where the button stands?</summary>
    private static bool HasSong(IAccessible button, string song)
    {
        var want = Plain(song);
        if (want.Length == 0) return false;
        bool Is(string? name) => name is { Length: > 0 } && Plain(name) is var text
            && (text == want || text.Length > 3 && want.StartsWith(text, StringComparison.Ordinal) || want.Length > 3 && text.StartsWith(want, StringComparison.Ordinal));
        var at = button;
        for (int level = 0; level < 6; level++)
        {
            IAccessible? bar = null;
            int role = 0;
            try { bar = at.accParent as IAccessible; role = bar?.get_accRole(0) as int? ?? 0; } catch (Exception e) when (Gone(e)) { }
            if (!ReferenceEquals(at, button)) Free(at);
            if (bar == null) return false;
            int parts = 0;
            const int most = 160;   // a player's bar has some dozens; more than this is the page round it
            bool here = role != Page && Under(bar, most).Any(part => ++parts > 0 && Is(NameOf(part)));
            if (here || role == Page || parts >= most) { Free(bar); return here; }
            at = bar;
        }
        Free(at);
        return false;
    }

    private static string Plain(string s) => string.Join(' ', s.ToLowerInvariant().Replace('ё', 'е').Split([' ', '\u00A0', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>This part and those under it, the last first, so many at most. Each is to be used before the next is asked for: it is let go then.</summary>
    private static IEnumerable<IAccessible> Under(IAccessible root, int most)
    {
        var todo = new Stack<IAccessible>([root]);
        try
        {
            for (int seen = 0; todo.Count > 0 && seen < most; seen++)
            {
                var part = todo.Pop();
                yield return part;
                foreach (var child in Children(part)) todo.Push(child);
                if (!ReferenceEquals(part, root)) Free(part);
            }
        }
        finally { foreach (var left in todo) if (!ReferenceEquals(left, root)) Free(left); }
    }

    private static IEnumerable<IAccessible> Children(IAccessible of)
    {
        try
        {
            if (of.accChildCount is not (> 0 and var n)) return [];
            var children = new object[Math.Min(n, 2000)];
            return AccessibleChildren(of, 0, children.Length, children, out int got) < 0 ? [] : children.Take(got).OfType<IAccessible>();
        }
        catch (Exception e) when (Gone(e)) { return []; }   // this part of the page is gone meanwhile
    }

    private static void Free(IAccessible? a) { if (a != null) try { Marshal.ReleaseComObject(a); } catch (ArgumentException) { /* not one of theirs */ } }

    /// <summary>What another program's part answers when it is no more, or can't say: any of these, as Windows turns its answers into errors here.</summary>
    private static bool Gone(Exception e) => e is COMException or InvalidCastException or NotImplementedException or ArgumentException or UnauthorizedAccessException or NullReferenceException;

    private void Forget()
    {
        Free(_button);
        _button = null;
        _of = IntPtr.Zero;
    }

    private IAccessible? Pick(IReadOnlyList<IntPtr> windows, string song, CancellationToken stop)
    {
        if (_button != null && windows.Contains(_of) && NameOf(_button) is { } still && Names.Contains(still) && (!OnScreen(_of) || InBar(_button, _of, song))) return _button;
        Forget();
        var clock = Stopwatch.StartNew();
        for (bool woken = false; ; woken = true)
        {
            foreach (var w in windows)
            {
                if (stop.IsCancellationRequested) return null;
                if (SearchIn(w, song, stop) is not { } found) { if (!woken) Wake(w); continue; }
                (_button, _of) = (found, w);
                return found;
            }
            // (Firefox makes its tree of a page seconds after the first question)
            if (windows.Count == 0 || clock.ElapsedMilliseconds > (windows.Any(w => Native.ClassName(w) == "MozillaWindowClass") ? 6500 : 3500) || stop.WaitHandle.WaitOne(350)) return null;
        }
    }

    private Answer StateOf(IAccessible b)
    {
        try { return b.get_accState(0) is int s && (s & (Pressed | Checked)) != 0 ? Answer.On : Answer.Off; }
        catch (Exception e) when (Gone(e)) { Forget(); return Answer.NoButton; }
    }

    private static string? NameOf(IAccessible a)
    {
        try { return a.get_accName(0)?.Trim(); }
        catch (Exception e) when (Gone(e)) { return null; }
    }

    private static IAccessible? Root(IntPtr window)
    {
        // the page's own surface inside a Chromium window (Yandex Music's program, Chrome, Edge, Yandex Browser…); Firefox: the window itself
        var page = FindWindowEx(window, IntPtr.Zero, "Chrome_RenderWidgetHostHWND", null);
        var iid = typeof(IAccessible).GUID;
        return AccessibleObjectFromWindow(page != IntPtr.Zero ? page : window, Client, ref iid, out var root) == 0 ? root : null;
    }

    /// <summary>
    /// From the end of the page back: the player's bar comes last in it, before that are the songs of a list, each with a
    /// button of the same name, most of them past the window's edge. The one lowest in sight is the player's.
    /// </summary>
    private static IAccessible? SearchIn(IntPtr window, string song, CancellationToken stop)
    {
        if (Root(window) is not { } root) return null;
        Native.GetWindowRect(window, out var r);
        int low = LowerPart(r);
        IAccessible? best = null;
        int bestTop = int.MinValue, seen = 0;   // (one out of sight counts as higher than any in sight)
        var clock = Stopwatch.StartNew();
        var todo = new Stack<(IAccessible Part, int Depth)>();
        todo.Push((root, 0));
        while (todo.Count > 0)
        {
            var (part, depth) = todo.Pop();
            if (stop.IsCancellationRequested || clock.ElapsedMilliseconds > 4000 || ++seen > 12000) break;
            bool keep = false;
            try
            {
                int role = part.get_accRole(0) as int? ?? 0;
                if (role is PushButton or CheckButton && NameOf(part) is { } name && Names.Contains(name) && part.get_accState(0) is int state && (state & Unavailable) == 0)
                {
                    int top = TopOf(part);
                    if ((state & (Offscreen | Invisible)) != 0 || top >= r.Bottom || top < r.Top) top = int.MinValue + 1;
                    if (best == null || top > bestTop) { Free(best); (best, bestTop, keep) = (part, top, true); }
                    if (bestTop >= low) break;
                    continue;
                }
                if (depth <= 70) foreach (var child in Children(part)) todo.Push((child, depth + 1));   // the last is taken first
            }
            catch (Exception e) when (Gone(e)) { /* this part of the page is gone meanwhile */ }
            finally { if (!keep && !ReferenceEquals(part, best)) Free(part); }
        }
        foreach (var (left, _) in todo) Free(left);
        // a page that isn't all there yet may have only the list's buttons: none of them is pressed for the player's
        if (best == null || bestTop >= low || !OnScreen(window) || HasSong(best, song)) return best;
        Free(best);
        return null;
    }

    private static int LowerPart(Native.RECT window) => window.Bottom - Math.Max(150, (window.Bottom - window.Top) / 5);

    private static int TopOf(IAccessible part)
    {
        try { part.accLocation(out _, out int top, out _, out _, 0); return top; }
        catch (Exception e) when (Gone(e)) { return int.MinValue; }   // a window put away has no places
    }

    /// <summary>Is it the player's own button: at the bottom of the window, or beside the song that plays?</summary>
    private static bool InBar(IAccessible button, IntPtr window, string song) =>
        Native.GetWindowRect(window, out var r) && TopOf(button) is var top && top >= LowerPart(r) && top < r.Bottom || HasSong(button, song);

    /// <summary>
    /// A Chromium window tells of its frame at once, of the page in it only after it was asked by Windows' newer way (UI
    /// Automation): one question by it, then the page is there in a moment, for the older and quicker way as well.
    /// </summary>
    private static void Wake(IntPtr window)
    {
        try
        {
            System.Windows.Automation.AutomationElement.FromHandle(window)?.FindFirst(System.Windows.Automation.TreeScope.Descendants,
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, Names[0]));
        }
        catch (Exception e) when (e is COMException or System.Windows.Automation.ElementNotAvailableException or ArgumentException or InvalidOperationException or TimeoutException) { /* gone, or doesn't answer */ }
    }

#if DEBUG
    /// <summary>Tests: a button of the page pressed by its name, as a hand would: is the page's player told of another song?</summary>
    internal static bool TestPress(IntPtr window, string name)
    {
        foreach (var part in Parts(window)) if (NameOf(part) == name) { part.accDoDefaultAction(0); return true; }
        return false;
    }

    private static IEnumerable<IAccessible> Parts(IntPtr window) => Root(window) is { } root ? Under(root, 12000) : [];

    /// <summary>Tests: all of a window's tree in a few words: how many parts of which role, and its pages.</summary>
    internal static void Census(IntPtr window, Action<string> say)
    {
        var roles = new Dictionary<int, int>();
        foreach (var part in Parts(window))
        {
            int role = 0, n = 0;
            try { role = part.get_accRole(0) as int? ?? 0; n = part.accChildCount; } catch (Exception e) when (Gone(e)) { }
            roles[role] = roles.GetValueOrDefault(role) + 1;
            if (role == 15) say($"a page \"{NameOf(part)}\" with {n} parts");
        }
        say("roles: " + string.Join(", ", roles.OrderByDescending(r => r.Value).Select(r => $"{r.Key}×{r.Value}")));
    }
#endif

    // ---------------------------------------------------------------- which windows

    private static readonly string[] Browsers = ["chrome", "msedge", "browser", "firefox", "opera", "brave", "vivaldi"];

    /// <summary>Yandex Music's own program: its windows, also the ones it has put away into the tray.</summary>
    public static List<IntPtr> ProgramWindows() => WindowsOf(p => p.Contains("яндекс музыка", StringComparison.OrdinalIgnoreCase) || p.Contains("yandexmusic", StringComparison.OrdinalIgnoreCase) || p.Contains("yandex music", StringComparison.OrdinalIgnoreCase), hiddenToo: true);

    /// <summary>Browsers whose tab in front is this song or the service (a tab at the back can't be reached: the browser doesn't show it to anyone).</summary>
    public static List<IntPtr> BrowserWindows(string song) => WindowsOf(p => Browsers.Contains(p.ToLowerInvariant()), hiddenToo: false)
        .Where(h => Native.WindowText(h) is var t && (song.Length > 0 && t.Contains(song, StringComparison.OrdinalIgnoreCase) || MusicSources.Find("", t)?.Name == Service)).ToList();

    public const string Service = "Яндекс Музыка";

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
