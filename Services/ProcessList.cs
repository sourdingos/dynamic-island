using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DynamicIsland.Services;

/// <summary>
/// Own: every process of this Windows session, in one question to Windows and without opening any of them; the windows that have a
/// button on the taskbar; and what is asked of one process alone: its file, whether it may be ended, the words it was started with.
/// </summary>
public static class ProcessList
{
    /// <param name="Bytes">Memory that is its alone: what comes free as it ends.</param>
    /// <param name="Asked">The memory it has asked for, wherever Windows keeps it now: how large it really is.</param>
    /// <param name="Written">Bytes it has written since it started: into files, to other programs.</param>
    public readonly record struct Proc(int Id, int Parent, string Name, long Bytes, long Asked, long Written, TimeSpan Cpu, DateTime Started);

    /// <summary>A window with a button on the taskbar, on any virtual desktop. <paramref name="Folder"/>: the Explorer's window of a folder.</summary>
    public readonly record struct Win(IntPtr Handle, int Process, string Title, bool Folder);

    // ---------------------------------------------------------------- all of them

    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int what, IntPtr buffer, int size, out int needed);
    [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(uint process, out uint session);

    private const int ProcessInformation = 5, TooSmall = unchecked((int)0xC0000004);

    /// <summary>The processes of the session this program runs in (none: Windows didn't answer).</summary>
    public static List<Proc> Read()
    {
        var all = new List<Proc>(200);
        if (!ProcessIdToSessionId((uint)Environment.ProcessId, out uint session)) return all;
        int size = 1 << 20;
        var buffer = IntPtr.Zero;
        try
        {
            for (int tries = 0; ; tries++)
            {
                buffer = Marshal.AllocHGlobal(size);
                int answer = NtQuerySystemInformation(ProcessInformation, buffer, size, out int needed);
                if (answer == 0) break;
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                if (answer != TooSmall || tries > 5) return all;
                size = Math.Max(needed + (64 << 10), size * 2);   // some more may start meanwhile
            }
            // SYSTEM_PROCESS_INFORMATION as it is in a 64-bit program
            for (int at = 0; ;)
            {
                int next = Marshal.ReadInt32(buffer, at), id = (int)Marshal.ReadInt64(buffer, at + 80);
                if (id != 0 && (uint)Marshal.ReadInt32(buffer, at + 100) == session)
                {
                    int letters = (ushort)Marshal.ReadInt16(buffer, at + 56) / 2;
                    var words = Marshal.ReadIntPtr(buffer, at + 64);
                    long own = Marshal.ReadInt64(buffer, at + 8);
                    all.Add(new Proc(id, (int)Marshal.ReadInt64(buffer, at + 88), letters > 0 && words != IntPtr.Zero ? Marshal.PtrToStringUni(words, letters) : "",
                        own > 0 ? own : Marshal.ReadInt64(buffer, at + 144), Marshal.ReadInt64(buffer, at + 200), Marshal.ReadInt64(buffer, at + 240),
                        TimeSpan.FromTicks(Marshal.ReadInt64(buffer, at + 40) + Marshal.ReadInt64(buffer, at + 48)), Time(Marshal.ReadInt64(buffer, at + 32))));
                }
                if (next == 0) break;
                at += next;
            }
        }
        catch (Exception ex) { Log.Error("processes", ex); }
        finally { if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer); }
        return all;
    }

    private static DateTime Time(long filetime) => filetime > 0 ? DateTime.FromFileTimeUtc(filetime) : DateTime.MinValue;

    // ---------------------------------------------------------------- the windows on the taskbar

    private delegate bool EnumProc(IntPtr hwnd, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc each, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);

    private static readonly HashSet<string> NoWindows =
        ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "TopLevelWindowForOverflowXamlIsland", "ForegroundStaging", "MultitaskingViewFrame"];

    public static List<Win> OnTaskbar()
    {
        var found = new List<Win>();
        EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            bool asked = (ex & 0x40000) != 0;   // WS_EX_APPWINDOW: a button whatever else it is
            if (!asked && ((ex & (0x80 | 0x08000000)) != 0 || GetWindow(h, 4) != IntPtr.Zero)) return true;   // a tool's window, one never made active, one that belongs to another
            var title = Native.WindowText(h);
            if (title.Length == 0) return true;
            var cls = Native.ClassName(h);
            if (NoWindows.Contains(cls)) return true;
            DwmGetWindowAttribute(h, 14, out int cloaked, 4);
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (cls == "ApplicationFrameWindow")
            {
                // a Store app lives in another program's frame: the window inside is its own; a frame that is put away has no app that is open
                var inside = FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (cloaked != 0 || inside == IntPtr.Zero) return true;
                Native.GetWindowThreadProcessId(inside, out pid);
            }
            else if (cloaked is 1 or 4) return true;   // hidden by its own program; 2: on another virtual desktop, open all the same
            found.Add(new Win(h, (int)pid, title, cls is "CabinetWClass" or "ExploreWClass"));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>The processes with a window of their own that is seen and has a title: what Windows calls the main window of a program.</summary>
    public static HashSet<int> WithWindow()
    {
        var found = new HashSet<int>();
        EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || Native.WindowText(h).Trim().Length == 0) return true;
            Native.GetWindowThreadProcessId(h, out uint pid);
            found.Add((int)pid);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Every top-level window of these processes, seen or not.</summary>
    public static List<IntPtr> WindowsOf(IReadOnlySet<int> processes)
    {
        var found = new List<IntPtr>();
        EnumWindows((h, _) =>
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (processes.Contains((int)pid)) found.Add(h);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    // ---------------------------------------------------------------- one of them

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool IsProcessCritical(IntPtr process, out bool critical);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int what, IntPtr buffer, int size, out int needed);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(IntPtr process, ref uint length, StringBuilder? id);

    private const uint Terminate = 0x1, Limited = 0x1000, Synchronize = 0x100000;

    /// <param name="MayEnd">This program is allowed to end it.</param>
    /// <param name="Critical">Windows stops without it.</param>
    /// <param name="Console">Made for a console: what a terminal or an editor starts, not a program by itself.</param>
    public sealed record Facts(string Path, bool MayEnd, bool Critical, bool Console);

    private static readonly ConcurrentDictionary<(int, DateTime), Facts> Known = [];
    private static readonly ConcurrentDictionary<string, bool> Consoles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Asked once for each process: none of it changes while it lives.</summary>
    public static Facts FactsOf(in Proc p) => Known.GetOrAdd((p.Id, p.Started), static k =>
    {
        var path = Native.ProcessPath((uint)k.Item1);
        bool may = false, critical = false;
        bool? console = null;
        var h = OpenProcess(Terminate | Synchronize | Limited, false, k.Item1);
        if (h != IntPtr.Zero)
        {
            may = true;
            try { if (!IsProcessCritical(h, out critical)) critical = false; } catch (EntryPointNotFoundException) { /* before Windows 8.1 */ }
        }
        else h = OpenProcess(Limited, false, k.Item1);
        if (h != IntPtr.Zero)
        {
            console = MadeForConsole(h);
            Native.CloseHandle(h);
        }
        return new Facts(path, may, critical, console ?? (path.Length > 0 && Consoles.GetOrAdd(path, IsConsole)));
    });

    /// <summary>The same as <see cref="IsConsole"/>, as Windows has it of a program that runs: no file is read for it. Null: it doesn't tell.</summary>
    internal static bool? MadeForConsole(IntPtr process)
    {
        var image = Marshal.AllocHGlobal(64);   // SECTION_IMAGE_INFORMATION
        try { return NtQueryInformationProcess(process, 37, image, 64, out _) == 0 && Marshal.ReadInt32(image, 32) is > 0 and var made ? made == 3 : null; }
        finally { Marshal.FreeHGlobal(image); }
    }

    /// <summary>For tests: the same of one process, and how many files had to be read after all.</summary>
    internal static bool? MadeForConsole(int pid)
    {
        var h = OpenProcess(Limited, false, pid);
        if (h == IntPtr.Zero) return null;
        try { return MadeForConsole(h); } finally { Native.CloseHandle(h); }
    }
    internal static int FilesRead => Consoles.Count;

    /// <summary>What is known of those that are gone is forgotten.</summary>
    public static void Forget(IReadOnlyCollection<Proc> alive)
    {
        if (Known.Count < alive.Count * 2 + 50) return;
        var here = alive.Select(p => (p.Id, p.Started)).ToHashSet();
        foreach (var k in Known.Keys) if (!here.Contains(k)) Known.TryRemove(k, out _);
    }

    /// <summary>Is this file a program for the console? (Written in its header.)</summary>
    internal static bool IsConsole(string path)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> b = stackalloc byte[4];
            f.Position = 0x3C;
            f.ReadExactly(b);
            f.Position = BitConverter.ToInt32(b) + 24 + 68;   // the optional header's "subsystem", at the same place in both kinds of it
            f.ReadExactly(b[..2]);
            return BitConverter.ToInt16(b) == 3;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
    }

    /// <summary>The words a process was started with, its own name first; "": not told.</summary>
    public static string CommandLine(int pid)
    {
        var h = OpenProcess(Limited, false, pid);
        if (h == IntPtr.Zero) return "";
        var buffer = IntPtr.Zero;
        try
        {
            NtQueryInformationProcess(h, 60, IntPtr.Zero, 0, out int needed);   // ProcessCommandLineInformation
            if (needed is <= 16 or > 1 << 20) return "";
            buffer = Marshal.AllocHGlobal(needed);
            if (NtQueryInformationProcess(h, 60, buffer, needed, out _) != 0) return "";
            int letters = (ushort)Marshal.ReadInt16(buffer) / 2;
            var words = Marshal.ReadIntPtr(buffer, 8);
            return letters > 0 && words != IntPtr.Zero ? Marshal.PtrToStringUni(words, letters) : "";
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            Native.CloseHandle(h);
        }
    }

    /// <summary>The words after the program's own name.</summary>
    internal static string ArgumentsOf(string line)
    {
        line = line.Trim();
        int end = line.StartsWith('"') ? line.IndexOf('"', 1) + 1 : line.IndexOf(' ');
        return end <= 0 ? "" : line[end..].Trim();
    }

    /// <summary>What a Store app is started by ("" for an ordinary program).</summary>
    public static string AppIdOf(int pid)
    {
        var h = OpenProcess(Limited, false, pid);
        if (h == IntPtr.Zero) return "";
        try
        {
            uint length = 0;
            if (GetApplicationUserModelId(h, ref length, null) != 122 || length == 0) return "";   // ERROR_INSUFFICIENT_BUFFER: it has one
            var id = new StringBuilder((int)length);
            return GetApplicationUserModelId(h, ref length, id) == 0 ? id.ToString() : "";
        }
        catch (EntryPointNotFoundException) { return ""; }
        finally { Native.CloseHandle(h); }
    }
}
