using System.Diagnostics;
using System.Runtime.InteropServices;
using Accessibility;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the "Нравится" button of Yandex Music's player. In the island's own player the page is asked for it (two short
/// scripts, <see cref="Look"/> and <see cref="Press"/>). In the service's program and in a browser it is found as a screen
/// reader finds it: Windows' accessibility gives a window's buttons, their names and whether they are pressed. Nothing else of
/// the window is read or kept, nothing goes anywhere, and no account or key of the service is needed.
/// </summary>
public sealed class YandexLike
{
    /// <summary>What became of it: no window of the player to look in, a window without such a button (another tab, a page not ready), or the button's state.</summary>
    public enum Answer { NoWindow, NoButton, Off, On }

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
    private const int PushButton = 0x2B, CheckButton = 0x2C, Pressed = 0x8, Checked = 0x10, Unavailable = 0x1;   // as Windows' accessibility numbers them
    private const uint Client = 0xFFFFFFFC;

    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible? found);
    [DllImport("oleacc.dll")] private static extern int AccessibleChildren(IAccessible of, int from, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] children, out int got);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);

    // the button found last: asked again without looking through the page, as long as it answers
    private IAccessible? _button;
    private IntPtr _of;
    private readonly Lock _one = new();   // one look at a time

    /// <summary>Is it pressed now? The windows to look in, the likeliest first. Not on the island's thread: a page has thousands of parts.</summary>
    public Answer Ask(IReadOnlyList<IntPtr> windows, CancellationToken stop)
    {
        lock (_one) return Pick(windows, stop) is { } b ? StateOf(b) : windows.Count == 0 ? Answer.NoWindow : Answer.NoButton;
    }

    /// <summary>Pressed until it is as wanted (once: it is a switch); the state it is in after that.</summary>
    public Answer Set(IReadOnlyList<IntPtr> windows, bool on, CancellationToken stop)
    {
        lock (_one)
        {
            if (Pick(windows, stop) is not { } b) return windows.Count == 0 ? Answer.NoWindow : Answer.NoButton;
            var want = on ? Answer.On : Answer.Off;
            if (StateOf(b) == want) return want;
            try { b.accDoDefaultAction(0); }
            catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException) { Log.Write("yandex like: the button didn't take the press: " + e.Message); Forget(); return Answer.NoButton; }
            // the page answers in its own time, and may put another button in place of this one
            for (int i = 0; i < 20 && !stop.IsCancellationRequested; i++)
            {
                Thread.Sleep(80);
                if (_button == null && Pick(windows, stop) == null) continue;
                if (StateOf(_button!) == want) return want;
            }
            return _button != null ? StateOf(_button) : Answer.NoButton;
        }
    }

    private void Forget()
    {
        if (_button != null) try { Marshal.ReleaseComObject(_button); } catch (ArgumentException) { }
        _button = null;
        _of = IntPtr.Zero;
    }

    private IAccessible? Pick(IReadOnlyList<IntPtr> windows, CancellationToken stop)
    {
        if (_button != null && windows.Contains(_of) && NameOf(_button) is { } still && Names.Contains(still)) return _button;
        Forget();
        var clock = Stopwatch.StartNew();
        for (bool woken = false; ; woken = true)
        {
            foreach (var w in windows)
            {
                if (stop.IsCancellationRequested) return null;
                if (SearchIn(w, stop) is not { } found) { if (!woken) Wake(w); continue; }
                (_button, _of) = (found, w);
                return found;
            }
            if (windows.Count == 0 || clock.ElapsedMilliseconds > 3500 || stop.WaitHandle.WaitOne(350)) return null;
        }
    }

    private Answer StateOf(IAccessible b)
    {
        try { return b.get_accState(0) is int s && (s & (Pressed | Checked)) != 0 ? Answer.On : Answer.Off; }
        catch (Exception e) when (e is COMException or InvalidCastException) { Forget(); return Answer.NoButton; }
    }

    private static string? NameOf(IAccessible a)
    {
        try { return a.get_accName(0)?.Trim(); }
        catch (Exception e) when (e is COMException or InvalidCastException or NotImplementedException) { return null; }
    }

    /// <summary>
    /// From the end of the page back: the player's bar comes last in it, before that are the songs of a list, each with a
    /// button of the same name. The one lowest in the window is the player's.
    /// </summary>
    private static IAccessible? SearchIn(IntPtr window, CancellationToken stop)
    {
        // the page's own surface inside a Chromium window (Yandex Music's program, Chrome, Edge, Yandex Browser…); Firefox: the window itself
        var page = FindWindowEx(window, IntPtr.Zero, "Chrome_RenderWidgetHostHWND", null);
        var iid = typeof(IAccessible).GUID;
        if (AccessibleObjectFromWindow(page != IntPtr.Zero ? page : window, Client, ref iid, out var root) != 0 || root == null) return null;
        Native.GetWindowRect(window, out var r);
        int low = r.Bottom - Math.Max(150, (r.Bottom - r.Top) / 5);

        IAccessible? best = null;
        int bestTop = int.MinValue, seen = 0;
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
                if (role is PushButton or CheckButton && NameOf(part) is { } name && Names.Contains(name) && ((part.get_accState(0) as int? ?? 0) & Unavailable) == 0)
                {
                    int top = 0;
                    try { part.accLocation(out _, out top, out _, out _, 0); } catch (COMException) { /* a window put away has no places */ }
                    if (best == null || top > bestTop) { Free(best); (best, bestTop, keep) = (part, top, true); }
                    if (bestTop >= low) break;
                    continue;
                }
                if (depth > 70 || part.accChildCount is not (> 0 and var n)) continue;
                var children = new object[Math.Min(n, 2000)];
                if (AccessibleChildren(part, 0, children.Length, children, out int got) < 0) continue;
                for (int i = 0; i < got; i++) if (children[i] is IAccessible c) todo.Push((c, depth + 1));   // the last is taken first
            }
            catch (Exception e) when (e is COMException or InvalidCastException or NotImplementedException) { /* this part of the page is gone meanwhile */ }
            finally { if (!keep && !ReferenceEquals(part, best)) Free(part); }
        }
        foreach (var (left, _) in todo) Free(left);
        return best;

        static void Free(IAccessible? a) { if (a != null) try { Marshal.ReleaseComObject(a); } catch (ArgumentException) { } }
    }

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
        var page = FindWindowEx(window, IntPtr.Zero, "Chrome_RenderWidgetHostHWND", null);
        foreach (var part in Parts(page != IntPtr.Zero ? page : window))
            if (NameOf(part) == name) { part.accDoDefaultAction(0); return true; }
        return false;
    }

    /// <summary>Tests: is there a text with exactly these words in the page, as its tree is now?</summary>
    internal static bool TestShows(IntPtr window, string text)
    {
        var page = FindWindowEx(window, IntPtr.Zero, "Chrome_RenderWidgetHostHWND", null);
        return Parts(page != IntPtr.Zero ? page : window).Any(part => NameOf(part) == text);
    }

    private static IEnumerable<IAccessible> Parts(IntPtr of)
    {
        var iid = typeof(IAccessible).GUID;
        if (AccessibleObjectFromWindow(of, Client, ref iid, out var root) != 0 || root == null) yield break;
        var todo = new Stack<IAccessible>([root]);
        for (int seen = 0; todo.Count > 0 && seen < 12000; seen++)
        {
            var part = todo.Pop();
            yield return part;
            object[] kids = [];
            int got = 0;
            try { int n = part.accChildCount; if (n > 0) { kids = new object[Math.Min(n, 2000)]; AccessibleChildren(part, 0, kids.Length, kids, out got); } }
            catch (COMException) { }
            for (int i = 0; i < got; i++) if (kids[i] is IAccessible c) todo.Push(c);
        }
    }

    /// <summary>Tests: all of a window's tree in a few words: how many parts of which role, and its pages.</summary>
    internal static void Census(IntPtr window, Action<string> say)
    {
        var roles = new Dictionary<int, int>();
        foreach (var part in Parts(window))
        {
            int role = 0, n = 0;
            try { role = part.get_accRole(0) as int? ?? 0; n = part.accChildCount; } catch (COMException) { }
            roles[role] = roles.GetValueOrDefault(role) + 1;
            if (role == 15) say($"a page \"{NameOf(part)}\" with {n} parts");
        }
        say("roles: " + string.Join(", ", roles.OrderByDescending(r => r.Value).Select(r => $"{r.Key}×{r.Value}")));
    }

    /// <summary>Tests: what a window tells of itself: its own windows, and the first parts of its tree by both of Windows' ways.</summary>
    internal static void Describe(IntPtr window, Action<string> say)
    {
        int told = 0;
        for (var c = FindWindowEx(window, IntPtr.Zero, null, null); c != IntPtr.Zero; c = FindWindowEx(window, c, null, null)) say($"child {c:X}: {Native.ClassName(c)} \"{Native.WindowText(c)}\" visible {Native.IsWindowVisible(c)}");
        foreach (var of in new[] { FindWindowEx(window, IntPtr.Zero, "Chrome_RenderWidgetHostHWND", null), window })
        {
            var iid = typeof(IAccessible).GUID;
            int hr = AccessibleObjectFromWindow(of, Client, ref iid, out var root);
            say($"IAccessible of {of:X}: 0x{hr:X8} {(root == null ? "none" : "")}");
            if (root != null) Tell(root, 0);
        }
        var clock = Stopwatch.StartNew();
        try
        {
            var top = System.Windows.Automation.AutomationElement.FromHandle(window);
            say($"UIA: {top.Current.ClassName} \"{top.Current.Name}\" {top.Current.FrameworkId}");
            var found = top.FindAll(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.AndCondition(
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button),
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "Нравится")));
            say($"UIA: {found.Count} buttons in {clock.ElapsedMilliseconds} ms");
            if (found.Count > 0)
            {
                var last = found[found.Count - 1];
                say($"UIA: the last at {last.Current.BoundingRectangle}, class \"{last.Current.ClassName}\", patterns {string.Join(", ", last.GetSupportedPatterns().Select(p => p.ProgrammaticName))}");
            }
        }
        catch (Exception e) { say("UIA: " + e.GetType().Name + ": " + e.Message); }

        void Tell(IAccessible a, int depth)
        {
            if (++told > 60 || depth > 14) return;
            try
            {
                int n = a.accChildCount;
                say($"{new string(' ', depth)}role {a.get_accRole(0)} \"{NameOf(a)}\" state {a.get_accState(0)} children {n}");
                if (n <= 0) return;
                var kids = new object[Math.Min(n, 50)];
                int r = AccessibleChildren(a, 0, kids.Length, kids, out int got);
                if (r < 0) { say($"{new string(' ', depth)}  children: 0x{r:X8}"); return; }
                foreach (var k in kids.Take(got).Reverse().Take(4)) if (k is IAccessible c) Tell(c, depth + 1); else say($"{new string(' ', depth)}  a child is {k ?? "null"}");
            }
            catch (Exception e) { say($"{new string(' ', depth)}{e.GetType().Name}: {e.Message}"); }
        }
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
