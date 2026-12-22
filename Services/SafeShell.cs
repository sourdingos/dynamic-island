using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// Opening links safely. Text from a QR code, a screenshot or a web page is untrusted:
/// handing it straight to the shell could start a program or a custom protocol handler.
/// Only plain web addresses (http / https) are ever opened.
/// </summary>
public static class SafeShell
{
    public static bool IsWebUrl(string? text, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(text) || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u)) return false;
        if (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp) return false;
        uri = u;
        return true;
    }

    public static bool IsWebUrl(string? text) => IsWebUrl(text, out _);

    /// <summary>Open a web page in the default browser. Anything that is not http(s) is ignored.</summary>
    public static bool OpenUrl(string? text)
    {
        if (!IsWebUrl(text, out var uri)) return false;
        try
        {
            Process.Start(new ProcessStartInfo(uri!.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr ILCreateFromPathW(string path);
    [DllImport("shell32.dll")] private static extern void ILFree(IntPtr list);
    [DllImport("shell32.dll")] private static extern int SHOpenFolderAndSelectItems(IntPtr item, uint count, IntPtr children, uint flags);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);

    /// <summary>Tests: what would have been shown (no window opens then).</summary>
    internal static Action<string>? TestShown;

    /// <summary>
    /// The folder of a file opens with the file selected; one open already comes forward instead of another window (as
    /// browsers do it). The file is gone: just its folder. Aside: the Explorer may take a second to answer.
    /// </summary>
    public static void ShowInFolder(string path)
    {
        if (TestShown is { } test) { test(path); return; }
        var t = new Thread(() =>
        {
            try
            {
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    if (Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true })?.Dispose();
                    return;
                }
                AllowSetForegroundWindow(-1);   // any process: the Explorer's window may come to the front
                var item = ILCreateFromPathW(path);
                int hr = -1;
                if (item != IntPtr.Zero) try { hr = SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0); } finally { ILFree(item); }
                if (hr < 0) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();
            }
            catch (Exception e) { Log.Write("show in folder: " + e.GetType().Name + ": " + e.Message); }
        }) { IsBackground = true, Name = "Atoll show in folder" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>True when the address is on one of these sites (or their subdomains) over https.</summary>
    public static bool IsOnHost(string? url, IEnumerable<string> hosts) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        hosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) ||
                       u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
}
