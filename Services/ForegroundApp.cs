using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// The program the user is in right now, for "the day in numbers". Not a program: the desktop, the taskbar, Start,
/// search, the lock screen and the island itself. Only the program's name and file are read, never a window's title.
/// </summary>
public static class ForegroundApp
{
    /// <param name="Key">The exe name without ".exe", lower case: what the time is booked under.</param>
    public sealed record App(string Key, string Name, string Path);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);

    private static readonly string[] ShellWindows =
        ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
         "XamlExplorerHostIslandWindow", "ForegroundStaging", "MultitaskingViewFrame", "TaskSwitcherWnd"];

    private static readonly string[] ShellPrograms =
        ["lockapp", "logonui", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "searchapp", "searchui", "textinputhost",
         "screenclippinghost", "shellhost", "consent", "dwm", "idle"];

    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);
    private static IntPtr _lastWindow;
    private static uint _lastPid;
    private static App? _last;

    public static App? Current()
    {
        var window = Native.GetForegroundWindow();
        if (window == IntPtr.Zero) return null;
        Native.GetWindowThreadProcessId(window, out uint pid);
        // the same window of the same program: nothing to ask Windows again (a Store app's frame is asked each time,
        // its content comes a moment later)
        if (window == _lastWindow && pid == _lastPid) return _last;

        var app = Read(window, pid, out bool settled);
        (_lastWindow, _lastPid, _last) = settled ? (window, pid, app) : (IntPtr.Zero, 0u, null);
        return app;
    }

    private static App? Read(IntPtr window, uint pid, out bool settled)
    {
        settled = true;
        if (pid == 0 || pid == (uint)Environment.ProcessId) return null;
        if (ShellWindows.Contains(Native.ClassName(window))) return null;

        var path = Native.ProcessPath(pid);
        if (KeyOf(path) == "applicationframehost")
        {
            // a Store app lives in a frame of another program: the app is the owner of the window inside
            var inside = FindWindowEx(window, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
            if (inside == IntPtr.Zero) { settled = false; return null; }
            Native.GetWindowThreadProcessId(inside, out pid);
            path = Native.ProcessPath(pid);
        }
        var key = KeyOf(path);
        if (key.Length == 0 || ShellPrograms.Contains(key)) return null;
        return new App(key, NameOf(path), path);
    }

    /// <summary>"C:\…\chrome.exe" → "chrome".</summary>
    public static string KeyOf(string path)
    {
        int slash = path.LastIndexOfAny(['\\', '/']);
        var file = path[(slash + 1)..];
        return (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file).ToLowerInvariant();
    }

    /// <summary>What the program calls itself ("Google Chrome"), or its file name when it says nothing sensible.</summary>
    private static string NameOf(string path)
    {
        if (Names.TryGetValue(path, out var known)) return known;
        string name = "";
        try { name = FileVersionInfo.GetVersionInfo(path).FileDescription ?? ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { /* a protected or missing file: its name will do */ }
        return Names[path] = Tidy(name, path);
    }

    internal static string Tidy(string description, string path)
    {
        var name = description.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (name.Length is 0 or > 40)
        {
            int slash = path.LastIndexOfAny(['\\', '/']);
            name = path[(slash + 1)..];
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        }
        return name.Length > 0 ? char.ToUpper(name[0]) + name[1..] : name;
    }
}
