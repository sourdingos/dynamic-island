using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// Own: closes a program the way it can bear it. One with windows is asked to close them, as with their cross, so that it can ask about
/// what isn't saved; a browser is told that the session ends, and keeps its windows and tabs for the next time. One that works out of sight
/// is told the same, and is ended if it doesn't go. Who wants an answer or refuses stays, unless it is to be done by force. Everything here
/// waits: never on the UI thread.
/// </summary>
public static class SweepCloser
{
    public enum End { Closed, Asks, Refuses, Failed }

    private const int WmClose = 0x10, WmQueryEnd = 0x11, WmEnd = 0x16, CloseApp = 1, AbortIfHung = 2;

    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr h, out long made, out long gone, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GetProcessIoCounters(IntPtr h, out Io io);
    [StructLayout(LayoutKind.Sequential)] private struct Io { public ulong Reads, Writes, Others, Read, Written, Other; }
    [DllImport("kernel32.dll", EntryPoint = "K32EmptyWorkingSet")] private static extern bool EmptyWorkingSet(IntPtr h);

    /// <summary>The processes of a program, held: a number given again to another process is not taken for one of them.</summary>
    internal sealed class Held : IDisposable
    {
        private readonly List<(int Id, IntPtr Handle)> _all = [];

        public Held(IEnumerable<Sweep.Proc> procs)
        {
            foreach (var p in procs)
            {
                var h = OpenProcess(0x1 | 0x1000 | 0x100000, false, p.Id);   // terminate, ask about, wait for
                if (h == IntPtr.Zero) continue;
                if (GetProcessTimes(h, out long made, out _, out _, out _) && p.Started != DateTime.MinValue && DateTime.FromFileTimeUtc(made) != p.Started) { Native.CloseHandle(h); continue; }
                _all.Add((p.Id, h));
            }
        }

        public HashSet<int> Alive => [.. _all.Where(p => Native.WaitForSingleObjectEx(p.Handle, 0, false) != 0).Select(p => p.Id)];
        public bool Gone => _all.All(p => Native.WaitForSingleObjectEx(p.Handle, 0, false) == 0);

        /// <summary>Do they write anything to speak of in the next half a second (that is how long it takes to tell), or reckon, if that counts?</summary>
        public bool Work(bool reckoning)
        {
            (long Time, ulong Bytes) Done()
            {
                long time = 0;
                ulong bytes = 0;
                foreach (var (_, h) in _all)
                {
                    if (GetProcessTimes(h, out _, out _, out long kernel, out long user)) time += kernel + user;
                    if (GetProcessIoCounters(h, out var io)) bytes += io.Written;
                }
                return (time, bytes);
            }
            var was = Done();
            Thread.Sleep(500);
            var now = Done();
            return now.Bytes - was.Bytes >= 64 << 10 || reckoning && now.Time - was.Time >= 30 * TimeSpan.TicksPerMillisecond;
        }

        /// <summary>The first of them first: it can't start the others again.</summary>
        public void EndAll()
        {
            foreach (var (_, h) in _all) if (Native.WaitForSingleObjectEx(h, 0, false) != 0) TerminateProcess(h, 1);
        }

        public void Dispose() { foreach (var (_, h) in _all) Native.CloseHandle(h); }
    }

    private static bool Until(Func<bool> done, int ms)
    {
        for (var clock = Stopwatch.StartNew(); !done(); Thread.Sleep(60)) if (clock.ElapsedMilliseconds > ms) return false;
        return true;
    }

    /// <param name="force">What asks or refuses is ended too; what wasn't saved there is lost.</param>
    /// <param name="patience">how long a window may take to close, ms</param>
    public static End Close(Sweep.Program p, bool force = false, int patience = 8000)
    {
        try { return p.Folders ? CloseFolders(p) : CloseProgram(p, force, patience); }
        catch (Exception ex) { Log.Write("sweep: close: " + ex.GetType().Name + ": " + ex.Message); return End.Failed; }
    }

    private static End CloseFolders(Sweep.Program p)
    {
        foreach (var w in p.Windows) Native.PostMessage(w.Handle, WmClose, IntPtr.Zero, IntPtr.Zero);
        return Until(() => p.Windows.All(w => !Native.IsWindowVisible(w.Handle)), 4000) ? End.Closed : End.Failed;
    }

    private static End CloseProgram(Sweep.Program p, bool force, int patience)
    {
        using var held = new Held(p.Procs.OrderBy(x => x.Id == p.Root.Id ? 0 : 1));
        if (held.Gone) return End.Closed;
        if (p.Open)
        {
            var windows = p.Windows.Select(w => w.Handle).ToList();
            var popups = windows.ToDictionary(h => h, GetLastActivePopup);
            if (Sweep.IsBrowser(p)) SayEnd(windows);
            else foreach (var h in windows) Native.PostMessage(h, WmClose, IntPtr.Zero, IntPtr.Zero);
            bool Shut() => windows.All(h => !Native.IsWindowVisible(h));
            // a window has come up before one of its own and stays there: a question, there is no need to be patient any longer
            long since = 0;
            bool Asks()
            {
                bool up = popups.Any(w => Native.IsWindowVisible(w.Key) && GetLastActivePopup(w.Key) is var now && now != w.Key && now != w.Value && Native.IsWindowVisible(now));
                since = !up ? 0 : since == 0 ? Environment.TickCount64 : since;
                return up && Environment.TickCount64 - since > 2500;
            }
            Until(() => held.Gone || Shut() || Asks(), patience);
            if (held.Gone) return End.Closed;
            if (!Shut()) return force ? Finish(held) : End.Asks;
            // no window is left of it: it goes by itself, and may have something to write yet. Only hidden, and still there after a while: it has
            // gone to the tray. (Seen once it says nothing: on its way out a window is hidden first, too)
            long tray = Environment.TickCount64 + 700;
            Until(() => held.Gone || Environment.TickCount64 > tray && windows.Any(Native.IsWindow), 10_000);
            if (held.Gone) return End.Closed;
        }
        var alive = held.Alive;
        var there = ProcessList.WindowsOf(alive);
        if (there.Count > 0)
        {
            foreach (var h in there)
                if (SendMessageTimeout(h, WmQueryEnd, IntPtr.Zero, CloseApp, AbortIfHung, 3000, out var agrees) != IntPtr.Zero && agrees == IntPtr.Zero && !force)
                {
                    foreach (var other in there) SendMessageTimeout(other, WmEnd, IntPtr.Zero, CloseApp, AbortIfHung, 500, out _);   // it doesn't end after all
                    return End.Refuses;
                }
            SayEnd(there, asked: true);
            if (Until(() => held.Gone, 4000)) return End.Closed;
        }
        // it doesn't go. While it is at something it may be saving it: it has longer for that than Windows gives it as it shuts down.
        // (Of one that was out of sight only what it writes counts: what just keeps the processor busy there is what one wants to be rid of)
        if (!force) Until(() => held.Gone || !held.Work(reckoning: p.Open), 20_000);
        return Finish(held);
    }

    private static End Finish(Held held)
    {
        held.EndAll();
        return Until(() => held.Gone, 3000) ? End.Closed : End.Failed;
    }

    /// <summary>What Windows says to a program as the session ends, and an installer to one it has to replace.</summary>
    private static void SayEnd(List<IntPtr> windows, bool asked = false)
    {
        if (!asked) foreach (var h in windows) SendMessageTimeout(h, WmQueryEnd, IntPtr.Zero, CloseApp, AbortIfHung, 3000, out _);
        foreach (var h in windows) SendMessageTimeout(h, WmEnd, 1, CloseApp, AbortIfHung, 5000, out _);
    }

    /// <summary>What a program that stayed asks is brought to the front.</summary>
    public static void Show(Sweep.Program p)
    {
        if (p.Windows.Select(w => w.Handle).FirstOrDefault(Native.IsWindowVisible) is var h && h == IntPtr.Zero) return;
        if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
        Native.SetForegroundWindow(GetLastActivePopup(h) is var asks && asks != IntPtr.Zero ? asks : h);
    }

    /// <summary>What stays gives back the memory it doesn't work with now; it takes it again by itself as it needs it.</summary>
    public static void Unload(IEnumerable<int> processes)
    {
        foreach (int id in processes)
        {
            var h = OpenProcess(0x1000 | 0x100, false, id);   // ask about, set quota
            if (h == IntPtr.Zero) continue;
            EmptyWorkingSet(h);
            Native.CloseHandle(h);
        }
    }

    // ================================================================ and back

    /// <summary>What was closed, and how it is started again. Kept in memory alone: the words of a command line are nobody's business.</summary>
    public sealed record Gone(string Key, string Name, string Path, string Arguments, string AppId, bool WasOpen, IReadOnlyList<string> Folders);

    /// <summary>Asked before it is closed.</summary>
    public static Gone Remember(Sweep.Program p)
    {
        if (p.Folders) return new(p.Key, p.Name, "", "", "", true, FoldersOpen());
        // a browser gets its windows back by a word of its own; the page it was once started with needn't come again
        string words = Sweep.IsBrowser(p) ? p.Open && Sweep.KeepsTabs(p) ? "--restore-last-session" : "" : ProcessList.ArgumentsOf(ProcessList.CommandLine(p.Root.Id));
        return new(p.Key, p.Name, p.Path, words, ProcessList.AppIdOf(p.Root.Id), p.Open, []);
    }

    /// <summary>The folders whose windows are open.</summary>
    private static List<string> FoldersOpen()
    {
        var found = new List<string>();
        var t = new Thread(() =>
        {
            try
            {
                if (Type.GetTypeFromProgID("Shell.Application") is not { } type) return;
                dynamic shell = Activator.CreateInstance(type)!;
                foreach (dynamic? w in shell.Windows())
                {
                    if (w == null) continue;
                    object? url = w.LocationURL;
                    if (Uri.TryCreate(url as string, UriKind.Absolute, out var at) && at.IsFile) found.Add(at.LocalPath);
                }
            }
            catch (Exception ex) { Log.Write("sweep: folders: " + ex.GetType().Name + ": " + ex.Message); }
        }) { IsBackground = true, Name = "Atoll folders" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return t.Join(3000) ? found : [];
    }

    public static bool Reopen(Gone g)
    {
        try
        {
            if (g.Key == Sweep.FoldersKey)
            {
                foreach (var f in g.Folders.Where(Directory.Exists)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{f}\"") { UseShellExecute = true })?.Dispose();
                return true;
            }
            var how = g.AppId.Length > 0
                ? new ProcessStartInfo("explorer.exe", $"\"shell:AppsFolder\\{g.AppId}\"") { UseShellExecute = true }
                : new ProcessStartInfo(g.Path, g.Arguments) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(g.Path) ?? "", WindowStyle = g.WasOpen ? ProcessWindowStyle.Normal : ProcessWindowStyle.Minimized };
            Process.Start(how)?.Dispose();
            return true;
        }
        catch (Exception ex) { Log.Write("sweep: back: " + ex.GetType().Name + ": " + ex.Message); return false; }
    }
}
