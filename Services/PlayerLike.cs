using System.Diagnostics;
using System.Runtime.InteropServices;
using Accessibility;

namespace DynamicIsland.Services;

/// <summary>
/// Own: a player's "like" button in a window of another program, found as a screen reader finds it: Windows' accessibility gives a
/// window's buttons, their names and whether they are pressed. Beside the button only the title of its song is read, to know whose
/// button it is; nothing is kept.
///
/// Two things it must never do. Press a list's button for the player's: the lists have buttons of the same name, one for each song;
/// the player's is known by three signs (<see cref="Signs"/>). And take back a like given long ago: a window that isn't on the screen
/// (folded away, in the tray, wholly covered) doesn't tell of what changes in its page, the button still says what it said of the
/// song before. So its word is taken only if the song that plays stands beside it; otherwise the window is shown for a moment before
/// the button is pressed.
/// </summary>
public sealed class PlayerLike
{
    /// <summary>What became of it: no window of the player to look in, a window without such a button (another tab, a page not ready), a button whose word is of another song, or the button's state.</summary>
    public enum Answer { NoWindow, NoButton, Unsure, Off, On }

    private static readonly string[] Names = ["Нравится", "Like"];
    private const int Page = 0x0F, PushButton = 0x2B, CheckButton = 0x2C, Pressed = 0x8, Checked = 0x10, Unavailable = 0x1, Invisible = 0x8000, Offscreen = 0x10000;   // as Windows' accessibility numbers them
    private const uint Client = 0xFFFFFFFC;
    private const int Player = 5;   // the least buttons a player's bar has: back, pause, on, "like" and its opposite
    private const string Firefox = "MozillaWindowClass";

    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IAccessible? found);
    [DllImport("oleacc.dll")] private static extern int AccessibleChildren(IAccessible of, int from, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] children, out int got);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);

    private readonly Lock _one = new();   // one look at a time

    // the button found last: asked again without looking through the page, as long as it answers
    private IAccessible? _button;
    private IntPtr _of;
    private string? _for;        // the song it was found for (null: its window wasn't on the screen then)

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
            if (now is Answer.On or Answer.Off) return Press(windows, song, b!, now, want, stop);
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
                    return StateOf(b) is var state and (Answer.On or Answer.Off) ? Press(windows, song, b, state, want, stop) : Answer.NoButton;
                }
            }
            return now;
        }
    }

    private Answer Press(IReadOnlyList<IntPtr> windows, string song, IAccessible b, Answer now, Answer want, CancellationToken stop, bool again = false)
    {
        if (now == want) return want;
        var says = StateOf(b);
        try { b.accDoDefaultAction(0); }
        catch (Exception e) when (Gone(e))
        {
            Forget();
            // not pressed: the page has put another button in its place meanwhile. That one, once
            if (!again && Pick(windows, song, stop) is { } other && StateOf(other) is var state and (Answer.On or Answer.Off)) return Press(windows, song, other, state, want, stop, again: true);
            Log.Write("player like: it didn't take the press: " + e.Message);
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
        if (OnScreen(_of)) _pressed.Clear();   // it speaks for itself again
        else if (!Round(b, song).Song) return Answer.Unsure;
        else if (_pressed.TryGetValue(song, out var p) && p.Says == says) return p.Is;
        return says;
    }

    // ---------------------------------------------------------------- its window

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

    // ---------------------------------------------------------------- finding it

    /// <summary>What another program's part answers when it is no more, or can't say: any of these, as Windows turns its answers into errors here.</summary>
    private static bool Gone(Exception e) => e is COMException or InvalidCastException or NotImplementedException or ArgumentException or UnauthorizedAccessException or NullReferenceException;

    private void Forget()
    {
        Free(_button);
        (_button, _of, _for) = (null, IntPtr.Zero, null);
    }

    private IAccessible? Pick(IReadOnlyList<IntPtr> windows, string song, CancellationToken stop)
    {
        if (_button != null && windows.Contains(_of) && IsLike(_button, NameOf(_button)))
        {
            if (_for == song || !OnScreen(_of)) return _button;
            if (Round(_button, song).Song) { _for = song; return _button; }
        }
        Forget();
        var clock = Stopwatch.StartNew();
        // Firefox makes its tree of a page after the first question, bit by bit: seconds go by
        int enough = windows.Any(w => Native.ClassName(w) == Firefox) ? 12000 : 3500;
        for (bool woken = false; ; woken = true)
        {
            foreach (var w in windows)
            {
                if (stop.IsCancellationRequested) return null;
                if (SearchIn(w, song, clock.ElapsedMilliseconds < enough / 2 ? 3 : 2, stop)) return _button;
                if (!woken && Native.ClassName(w) != Firefox) Wake(w);
            }
            if (windows.Count == 0 || clock.ElapsedMilliseconds > enough || stop.WaitHandle.WaitOne(350)) return null;
        }
    }

    /// <summary>
    /// The player's button has three signs: this song's title beside it, as many buttons round it as a player has, its place at the
    /// bottom of the window. With all three it is taken at once. With two only when the page has had time to come whole (the page may
    /// call the song by another name, its window may be narrow, the player may fill all of it). With one, as the rows of a list have
    /// it, never.
    /// </summary>
    private static int Signs(IAccessible button, string song, Native.RECT window)
    {
        if (!InSight(button) || TopOf(button) is var top && (top < window.Top || top >= window.Bottom)) return 0;
        var (has, player) = Round(button, song);
        return (has ? 1 : 0) + (player ? 1 : 0) + (top >= window.Bottom - Math.Max(150, (window.Bottom - window.Top) / 5) ? 1 : 0);
    }

    /// <summary>From the end of the page back: a player's bar comes last in it.</summary>
    private bool SearchIn(IntPtr window, string song, int enough, CancellationToken stop)
    {
        if (Root(window) is not { } root || !Native.GetWindowRect(window, out var r)) return false;
        bool seen = OnScreen(window);
        IAccessible? best = null;
        int signs = 0, parts = 0, asked = 0;
        var clock = Stopwatch.StartNew();
        var todo = new Stack<(IAccessible Part, int Depth)>([(root, 0)]);
        while (todo.Count > 0 && signs < 3 && !stop.IsCancellationRequested && clock.ElapsedMilliseconds < 4000 && ++parts < 12000)
        {
            var (part, depth) = todo.Pop();
            bool like = IsLike(part, NameOf(part));
            if (!like && depth <= 70) foreach (var child in Children(part)) todo.Push((child, depth + 1));   // the last is taken first
            // in a window put away nothing has a place, or a new word: the last one of the page, looked at again once it is shown
            int its = !like ? 0 : !seen ? 3 : asked++ < 40 ? Signs(part, song, r) : 0;
            if (its > signs) { Free(best); (best, signs) = (part, its); }
            else Free(part);
        }
        foreach (var (left, _) in todo) Free(left);
        if (signs < enough) { Free(best); return false; }
        (_button, _of, _for) = (best, window, seen ? song : null);
        return true;
    }

    /// <summary>
    /// What stands round the button, in the largest part of the page that has no other button like it: is it the song's title, and are
    /// there as many buttons as a player has (a list's row has two or three)?
    /// </summary>
    private static (bool Song, bool Player) Round(IAccessible button, string song)
    {
        const int most = 160;   // a player's bar has some dozens of parts; more than this is the page round it
        var want = Plain(song);
        bool Is(string? name) => name is { Length: > 0 } && want.Length > 0 && Plain(name) is var text
            && (text == want || text.Length > 3 && want.StartsWith(text, StringComparison.Ordinal) || want.Length > 3 && text.StartsWith(want, StringComparison.Ordinal));
        bool has = false, player = false;
        var at = button;
        for (int level = 0; level < 6 && !(has && player); level++)
        {
            var round = ParentOf(at);
            if (!ReferenceEquals(at, button)) Free(at);
            at = round;
            if (at == null || RoleOf(at) == Page) break;
            int parts = 0, likes = 0, buttons = 0;
            bool here = false;
            foreach (var part in Under(at, most))
            {
                parts++;
                var name = NameOf(part);
                here = here || Is(name);
                if (IsLike(part, name) && ++likes > 1) break;
                if (buttons < Player && RoleOf(part) is PushButton or CheckButton) buttons++;
            }
            if (likes > 1 || parts >= most) break;
            (has, player) = (here, buttons >= Player);
        }
        if (!ReferenceEquals(at, button)) Free(at);
        return (has, player);
    }

    private static string Plain(string s) => string.Join(' ', s.ToLowerInvariant().Replace('ё', 'е').Split([' ', '\u00A0', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries));

    // ---------------------------------------------------------------- a part of a page

    private static bool IsLike(IAccessible part, string? name)
    {
        if (name == null || Array.IndexOf(Names, name) < 0) return false;
        try { return RoleOf(part) is PushButton or CheckButton && part.get_accState(0) is int state && (state & Unavailable) == 0; }
        catch (Exception e) when (Gone(e)) { return false; }
    }

    private static bool InSight(IAccessible part)
    {
        try { return part.get_accState(0) is int state && (state & (Offscreen | Invisible)) == 0; }
        catch (Exception e) when (Gone(e)) { return false; }
    }

    private Answer StateOf(IAccessible b)
    {
        try { return b.get_accState(0) is int s && (s & (Pressed | Checked)) != 0 ? Answer.On : Answer.Off; }
        catch (Exception e) when (Gone(e)) { Forget(); return Answer.NoButton; }
    }

    private static int RoleOf(IAccessible a)
    {
        try { return a.get_accRole(0) as int? ?? 0; }
        catch (Exception e) when (Gone(e)) { return 0; }
    }

    private static IAccessible? ParentOf(IAccessible a)
    {
        try { return a.accParent as IAccessible; }
        catch (Exception e) when (Gone(e)) { return null; }
    }

    private static string? NameOf(IAccessible a)
    {
        try { return a.get_accName(0)?.Trim(); }
        catch (Exception e) when (Gone(e)) { return null; }
    }

    private static int TopOf(IAccessible part)
    {
        try { part.accLocation(out _, out int top, out _, out _, 0); return top; }
        catch (Exception e) when (Gone(e)) { return int.MinValue; }
    }

    private static IAccessible? Root(IntPtr window)
    {
        var page = FindWindowEx(window, IntPtr.Zero, "Chrome_RenderWidgetHostHWND", null);
        var iid = typeof(IAccessible).GUID;
        return AccessibleObjectFromWindow(page != IntPtr.Zero ? page : window, Client, ref iid, out var root) == 0 ? root : null;
    }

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
        foreach (var part in Root(window) is { } root ? Under(root, 12000) : []) if (NameOf(part) == name) { part.accDoDefaultAction(0); return true; }
        return false;
    }

    /// <summary>Tests: all of a window's tree in a few words: how many parts of which role, and its pages.</summary>
    internal static void Census(IntPtr window, Action<string> say)
    {
        var roles = new Dictionary<int, int>();
        foreach (var part in Root(window) is { } root ? Under(root, 12000) : [])
        {
            int role = RoleOf(part), n = 0;
            try { n = part.accChildCount; } catch (Exception e) when (Gone(e)) { }
            roles[role] = roles.GetValueOrDefault(role) + 1;
            if (role == Page) say($"a page \"{NameOf(part)}\" with {n} parts");
        }
        say("roles: " + string.Join(", ", roles.OrderByDescending(x => x.Value).Select(x => $"{x.Key}×{x.Value}")));
    }
#endif
}
