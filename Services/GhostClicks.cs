using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// Hears the mouse while it is over a see-through island, to catch the click that opens it (<see cref="OpeningClick"/>).
/// The clicks go to the window underneath, so the island itself is never told of them. Windows' mouse hook is in place
/// only while the cursor is over the island, on a thread of its own: the mouse never waits for the island's drawing.
/// Nothing is kept or written down.
/// </summary>
public sealed class GhostClicks : IDisposable
{
    private sealed record Zone(int Left, int Top, int Right, int Bottom)
    {
        public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
    }

    private const int WH_MOUSE_LL = 14;
    private const uint WM_QUIT = 0x12, WM_TIMER = 0x113, WM_SYNC = 0x8000, WM_BACK = 0x8001;
    private const uint Move = 0x1, RightDown = 0x8, RightUp = 0x10, Absolute = 0x8000, VirtualDesk = 0x4000;
    /// <summary>Marks a click given back by us: the hook lets it pass.</summary>
    private static readonly IntPtr Magic = new(0x41544C47);

    [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr window, UIntPtr id, uint ms, IntPtr proc);
    [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr window, UIntPtr id);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    private readonly OpeningClick _click;
    private readonly Action _open;
    private readonly ManualResetEventSlim _ready = new();
    private readonly Native.HookProc _proc;   // kept here: Windows calls it
    private volatile Zone? _zone;
    private uint _thread;

    // the hook's thread only
    private IntPtr _hook;
    private UIntPtr _timer;
    private bool _failed;
    private readonly Queue<OpeningClick.Answer> _back = [];

    /// <param name="open">Called on the hook's thread: pass it on, do nothing long there.</param>
    public GhostClicks(OpeningClick.Kind kind, Action open)
    {
        Kind = kind;
        _open = open;
        int own = System.Windows.Forms.SystemInformation.DoubleClickTime;
        // a double click waits for nothing, so Windows' own time holds; a held right click must not feel stuck
        _click = new OpeningClick(kind, kind == OpeningClick.Kind.RightDouble ? Math.Clamp(own, 200, 350) : own);
        _proc = OnMouse;
        new Thread(Run) { IsBackground = true, Name = "see-through clicks" }.Start();
        _ready.Wait(2000);
    }

    public OpeningClick.Kind Kind { get; }

    /// <summary>Where the island is, in screen pixels, while the cursor is over it; null when it isn't.</summary>
    public void Over((int Left, int Top, int Right, int Bottom)? zone)
    {
        bool was = _zone != null;
        _zone = zone is { } z ? new Zone(z.Left, z.Top, z.Right, z.Bottom) : null;
        if (was != (_zone != null)) Post(WM_SYNC);
    }

    public void Dispose() => Post(WM_QUIT);

    private void Post(uint message) { if (_thread != 0) Native.PostThreadMessage(_thread, message, IntPtr.Zero, IntPtr.Zero); }

    private void Run()
    {
        _thread = Native.GetCurrentThreadId();
        _ready.Set();
        while (Native.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            switch (msg.message)
            {
                case WM_SYNC: Sync(); break;
                case WM_BACK: while (_back.TryDequeue(out var held)) GiveBack(held); break;
                case WM_TIMER: Answer(_click.Late(Environment.TickCount64 + 5)); break;   // (a timer may come a little early)
                default: Native.DispatchMessage(ref msg); break;
            }
        }
        StopTimer();
        if (_hook != IntPtr.Zero) Native.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    /// <summary>The hook goes on as the cursor arrives and off as it leaves (not before a button it took is let go).</summary>
    private void Sync()
    {
        bool want = _zone != null || _click.Busy;
        if (want == (_hook != IntPtr.Zero)) return;
        if (want)
        {
            _hook = Native.SetWindowsHookEx(WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero && !_failed) { _failed = true; Log.Write("see-through clicks: no mouse hook (" + Marshal.GetLastWin32Error() + ")"); }
        }
        else
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            OpeningClick.Event? e = (int)wParam switch
            {
                0x200 => _click.Waiting ? OpeningClick.Event.Move : null,
                0x201 => OpeningClick.Event.LeftDown, 0x202 => OpeningClick.Event.LeftUp,
                0x204 => OpeningClick.Event.RightDown, 0x205 => OpeningClick.Event.RightUp,
                _ => null,
            };
            // MSLLHOOKSTRUCT: the point, mouseData, flags, time, dwExtraInfo (at 24 on x64)
            if (e is { } what && Marshal.ReadIntPtr(lParam, 24) != Magic)
            {
                // the hook's own point is in the monitor's pixels; the zone is in the app's, as GetCursorPos here
                Native.GetCursorPos(out var at);
                int x = Marshal.ReadInt32(lParam), y = Marshal.ReadInt32(lParam, 4);
                if (Answer(_click.On(what, x, y, Environment.TickCount64, _zone?.Contains(at.X, at.Y) == true))) return 1;
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    /// <summary>Does what the click asks for; true: the event stops here.</summary>
    private bool Answer(OpeningClick.Answer a)
    {
        if (a.Back != OpeningClick.Replay.None)
        {
            // not from inside the hook: Windows would call it again before it has answered
            _back.Enqueue(a);
            Post(WM_BACK);
        }
        if (a.Open) _open();
        if (_click.Waiting) { if (_timer == UIntPtr.Zero) _timer = SetTimer(IntPtr.Zero, UIntPtr.Zero, (uint)_click.WaitMs, IntPtr.Zero); }
        else StopTimer();
        if (!_click.Busy && _zone == null) Post(WM_SYNC);
        return a.Take;
    }

    private void StopTimer()
    {
        if (_timer == UIntPtr.Zero) return;
        KillTimer(IntPtr.Zero, _timer);
        _timer = UIntPtr.Zero;
    }

    /// <summary>The right click held back, played again where it was made; the cursor stays where it is now.</summary>
    private static void GiveBack(OpeningClick.Answer held)
    {
        var dpi = SetThreadDpiAwarenessContext(-4);   // the monitors' own pixels, as the hook gave the point
        Native.GetCursorPos(out var now);
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = Math.Max(1, GetSystemMetrics(78)), height = Math.Max(1, GetSystemMetrics(79));
        Native.INPUT Send(uint flags, int dx = 0, int dy = 0) => new() { type = 0, u = new Native.INPUTUNION { mi = new Native.MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags, dwExtraInfo = Magic } } };
        Native.INPUT To(int x, int y) => Send(Move | Absolute | VirtualDesk, (int)Math.Ceiling((x - left) * 65536.0 / width), (int)Math.Ceiling((y - top) * 65536.0 / height));
        // the cursor is where it was, give or take a hand's tremble: it is left alone
        bool here = Math.Abs(now.X - held.X) <= 6 && Math.Abs(now.Y - held.Y) <= 6;
        var inputs = new List<Native.INPUT>();
        if (!here) inputs.Add(To(held.X, held.Y));
        inputs.Add(Send(RightDown));
        if (held.Back == OpeningClick.Replay.Click) inputs.Add(Send(RightUp));
        if (!here) inputs.Add(To(now.X, now.Y));
        Native.SendInput((uint)inputs.Count, [.. inputs], Marshal.SizeOf<Native.INPUT>());
        if (dpi != IntPtr.Zero) SetThreadDpiAwarenessContext(dpi);
    }
}
