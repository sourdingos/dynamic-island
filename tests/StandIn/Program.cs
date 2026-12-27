using System.Diagnostics;
using System.Runtime.InteropServices;

// "Name.exe <how> <file to write what happens to> [children]"
//   plain    closes its window and goes             asks     on its cross asks a question and stays
//   slow     hides its window, closes it a moment later, needs 2.5 s more     tray     on its cross hides; goes as the session ends
//   hidden   no window to see; goes as the session ends
//   deaf     no window to see, doesn't listen         refuses  no window to see, says no to the session's end
//   none     no window at all
//   works    no window to see; writes some megabytes a second          big      no window to see; holds 90 MB
//   saves    no window to see; as the session ends it writes for 6 s, then goes
internal static class Program
{
    private const int Close = 0x10, Destroy = 0x02, QueryEnd = 0x11, EndSession = 0x16;
    private delegate IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Class { public uint style; public IntPtr proc; public int a, b; public IntPtr instance, icon, cursor, brush; public string? menu; public string name; }
    [StructLayout(LayoutKind.Sequential)] private struct Msg { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassW(ref Class c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, IntPtr owner, IntPtr menu, IntPtr instance, IntPtr p);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern int GetMessageW(out Msg m, IntPtr h, uint a, uint b);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessageW(ref Msg m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(IntPtr h, string text, string title, uint type);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);

    private static string _log = "", _how = "";
    private static Proc? _proc;

    private static void Say(string what)
    {
        for (int i = 0; i < 20; i++)
            try { File.AppendAllText(_log, Path.GetFileNameWithoutExtension(Environment.ProcessPath) + ": " + what + "\n"); return; }
            catch (IOException) { Thread.Sleep(20); }
    }

    private static int Main(string[] args)
    {
        (_how, _log) = args.Length > 1 ? (args[0], args[1]) : ("plain", Path.Combine(AppContext.BaseDirectory, "..", "log.txt"));   // started without its words, it says that too
        for (int i = args.Length > 2 ? int.Parse(args[2]) : 0; i > 0; i--) Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"none \"{_log}\"") { UseShellExecute = false });
        if (_how == "none") { Thread.Sleep(TimeSpan.FromMinutes(5)); return 0; }
        _proc = Window;
        var name = "StandIn" + Environment.ProcessId;
        var c = new Class { proc = Marshal.GetFunctionPointerForDelegate(_proc), instance = GetModuleHandleW(null), name = name, brush = 6 };
        RegisterClassW(ref c);
        bool seen = _how is "plain" or "asks" or "slow" or "tray";
        var h = CreateWindowExW(0, name, Path.GetFileNameWithoutExtension(Environment.ProcessPath)!, 0x00CF0000, 40 + Environment.ProcessId % 300, 300, 360, 160, 0, 0, c.instance, 0);
        if (seen) ShowWindow(h, 4);   // not taking the front
        byte[] held = _how == "big" ? new byte[90 << 20] : [];
        for (int i = 0; i < held.Length; i += 4096) held[i] = 1;   // really taken
        if (_how == "works")
            new Thread(() =>
            {
                using var f = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.DeleteOnClose);
                var piece = new byte[1 << 20];
                for (;; Thread.Sleep(200)) { f.Position = 0; f.Write(piece); f.Flush(); }
            }) { IsBackground = true }.Start();
        Say("ready " + string.Join(' ', args.Skip(3)));
        while (GetMessageW(out var m, 0, 0, 0) > 0) DispatchMessageW(ref m);
        if (_how == "slow") { Thread.Sleep(2500); Say("written"); }
        if (_how == "saves")
        {
            using (var f = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.DeleteOnClose))
                for (int i = 0; i < 60; i++) { f.Position = 0; f.Write(new byte[100 << 10]); f.Flush(); Thread.Sleep(100); }
            Say("written");
        }
        Say("bye");
        GC.KeepAlive(held);
        return 0;
    }

    private static IntPtr Window(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        switch (m)
        {
            case Close when _how == "tray": Say("hides"); ShowWindow(h, 0); return 0;
            case Close when _how == "slow": ShowWindow(h, 0); Thread.Sleep(400); DestroyWindow(h); return 0;
            case Close when _how == "asks": Say("asks"); if (MessageBoxW(h, "Save?", "Not saved", 0x3) == 7) DestroyWindow(h); return 0;
            case Close: DestroyWindow(h); return 0;
            case Destroy: PostQuitMessage(0); return 0;
            case QueryEnd: Say("asked to end"); return _how == "refuses" ? 0 : 1;
            case EndSession:
                Say(w != 0 ? "session ends" : "session goes on");
                if (w != 0 && _how != "deaf") DestroyWindow(h);
                return 0;
        }
        return DefWindowProcW(h, m, w, l);
    }
}
