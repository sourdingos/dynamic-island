using System.IO;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services;

/// <summary>
/// Watches the Downloads folder for files that browsers are still writing
/// (.crdownload, .part, .download, .partial, .opdownload) and reports speed + finished files.
/// (own) Windows also tells of each file renamed there: a small one is written and named within a second, between two looks.
/// </summary>
public sealed class DownloadWatcher
{
    public sealed record Active(string Name, long Bytes, double BytesPerSecond, int Count);

    private static readonly string[] TempExt = [".crdownload", ".part", ".download", ".partial", ".opdownload", ".tmp"];
    private readonly Dictionary<string, (long Size, DateTime At, double Speed, DateTime Created)> _seen = new();
    private readonly string _folder;

    public DownloadWatcher(string? folder = null) => _folder = folder ?? DownloadsFolder();
    private DateTime _lastActive;

    public Active? Current { get; private set; }

    /// <summary>Full path of a download that just finished.</summary>
    public event Action<string>? Completed;

    private FileSystemWatcher? _names;
    private readonly object _toldLock = new();
    private readonly Dictionary<string, DateTime> _told = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Finished: said once, however it was noticed.</summary>
    private void Tell(string path)
    {
        var now = DateTime.Now;
        lock (_toldLock)
        {
            foreach (var old in _told.Where(t => now - t.Value > TimeSpan.FromSeconds(15)).Select(t => t.Key).ToList()) _told.Remove(old);
            if (!_told.TryAdd(path, now)) return;
        }
        Completed?.Invoke(path);
    }

    private static bool Unfinished(string path) => TempExt.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Where Windows can't tell (a network drive that doesn't answer), the looks once a second are all there is.</summary>
    private void Listen()
    {
        if (_names != null) return;
        try
        {
            _names = new FileSystemWatcher(_folder) { NotifyFilter = NotifyFilters.FileName };
            _names.Renamed += (_, e) =>
            {
                if (e.OldName != null && Unfinished(e.OldName) && e.Name != null && !Unfinished(e.Name) && File.Exists(e.FullPath)) Tell(e.FullPath);
            };
            _names.Error += (_, e) => { Log.Write("downloads: listening stopped: " + e.GetException().Message); _names?.Dispose(); _names = null; };
            _names.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Log.Write("downloads: Windows doesn't tell of " + _folder + ": " + e.Message);
            _names = new FileSystemWatcher();   // not asked again
        }
    }

    public void Poll()
    {
        if (!Directory.Exists(_folder)) return;
        Listen();
        var now = DateTime.Now;
        List<FileInfo> temps;
        try
        {
            temps = new DirectoryInfo(_folder).EnumerateFiles()
                .Where(f => Unfinished(f.Name) && now - f.LastWriteTime < TimeSpan.FromMinutes(2))
                .ToList();
        }
        catch { return; }

        foreach (var f in temps)
        {
            long size = f.Length;
            if (_seen.TryGetValue(f.FullName, out var prev))
            {
                double secs = Math.Max(0.2, (now - prev.At).TotalSeconds);
                double speed = Math.Max(0, (size - prev.Size) / secs);
                _seen[f.FullName] = (size, now, prev.Speed * 0.6 + speed * 0.4, prev.Created);
            }
            else _seen[f.FullName] = (size, now, 0, f.CreationTime);
        }

        // temp files that vanished = finished (or cancelled); one still there but quiet is a paused download: forgotten
        // till it is written again, never "finished"
        var gone = _seen.Keys.Where(k => temps.All(t => t.FullName != k)).ToList();
        foreach (var g in gone)
        {
            var was = _seen[g];
            _seen.Remove(g);
            if (File.Exists(g)) continue;
            var finished = FindFinished(g, was.Created);
            if (finished != null) Tell(finished);
        }

        if (temps.Count > 0)
        {
            _lastActive = now;
            var main = temps.OrderByDescending(t => _seen[t.FullName].Speed).First();
            var s = _seen[main.FullName];
            Current = new Active(Pretty(main.Name), s.Size, s.Speed, temps.Count);
        }
        else if (now - _lastActive > TimeSpan.FromSeconds(2)) Current = null;
    }

    private string? FindFinished(string tempPath, DateTime created)
    {
        try
        {
            // Chrome/Edge: "name.ext.crdownload" -> "name.ext"; Firefox: "name.ext.part"
            var direct = Path.Combine(Path.GetDirectoryName(tempPath)!, Path.GetFileNameWithoutExtension(tempPath));
            if (File.Exists(direct)) return direct;
            // Chrome "Unconfirmed 123.crdownload" gets another name: it is the same file renamed, so it keeps the
            // temp file's time of creation. Any other file just written is not taken for it (it named a stranger)
            return new DirectoryInfo(_folder).EnumerateFiles()
                .Where(f => !Unfinished(f.Name) && Math.Abs((f.CreationTime - created).TotalSeconds) < 1)
                .OrderByDescending(f => f.LastWriteTime)
                .FirstOrDefault()?.FullName;
        }
        catch (Exception e) { Log.Write("downloads: " + e.GetType().Name + ": " + e.Message); return null; }
    }

    private static string Pretty(string tempName)
    {
        var n = Path.GetFileNameWithoutExtension(tempName);
        return n.StartsWith("Unconfirmed", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Неподтвержден", StringComparison.OrdinalIgnoreCase)
            ? L.T("файл") : n;
    }

    public static string FormatBytes(double b) =>
        b >= 1 << 30 ? L.F("{0:0.0} ГБ", b / (1 << 30)) : b >= 1 << 20 ? L.F("{0:0.0} МБ", b / (1 << 20)) : L.F("{0:0} КБ", Math.Max(1, b / 1024));

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    public static string DownloadsFolder()
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0)
            {
                var s = Marshal.PtrToStringUni(p)!;
                Marshal.FreeCoTaskMem(p);
                return s;
            }
        }
        catch { /* the default folder below */ }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
}
