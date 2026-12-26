using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>
/// Own: pictures that belong to something the user has written (a screenshot at a to-do): files of their own in
/// %APPDATA%\DynamicIsland\pictures, known by their names. A picture nobody speaks of any more goes after a day.
/// </summary>
public static class PictureStore
{
    /// <summary>What a picture may be given as.</summary>
    public static readonly string[] Kinds = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff"];
    private const long MostBytes = 60L << 20;

    internal static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland", "pictures");

    private static readonly ConcurrentDictionary<string, BitmapSource> Small = new();

    public static string PathOf(string name) => Path.Combine(Folder, Path.GetFileName(name));
    public static bool Has(string name) => name.Length > 0 && File.Exists(PathOf(name));

    /// <summary>A picture is kept: as it is on the screen, in the smaller of the two ways (letters stay sharp in png, a photo is far smaller as jpeg).</summary>
    public static string Add(BitmapSource picture)
    {
        byte[] As(BitmapEncoder e) { e.Frames.Add(BitmapFrame.Create(picture)); using var m = new MemoryStream(); e.Save(m); return m.ToArray(); }
        var bytes = As(new PngBitmapEncoder());
        var kind = ".png";
        if (bytes.Length > 3 << 20 && As(new JpegBitmapEncoder { QualityLevel = 92 }) is var less && less.Length * 2 < bytes.Length) (bytes, kind) = (less, ".jpg");
        return Write(bytes, kind);
    }

    /// <summary>A picture from a file: a copy of it. Null: it is none.</summary>
    public static string? AddFile(string path)
    {
        try
        {
            var kind = Path.GetExtension(path).ToLowerInvariant();
            if (!Kinds.Contains(kind) || new FileInfo(path) is not { Exists: true, Length: > 0 and < MostBytes }) return null;
            var bytes = File.ReadAllBytes(path);
            using (var m = new MemoryStream(bytes)) if (BitmapDecoder.Create(m, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames.Count == 0) return null;   // called a picture, but is none
            return Write(bytes, kind);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException or OverflowException)
        {
            Log.Write("pictures: " + ex.GetType().Name + ": " + ex.Message);
            return null;
        }
    }

    private static string Write(byte[] bytes, string kind)
    {
        Directory.CreateDirectory(Folder);
        var name = DateTime.Now.ToString("yyyyMMdd-HHmmss-") + Guid.NewGuid().ToString("N")[..8] + kind;
        File.WriteAllBytes(PathOf(name), bytes);
        return name;
    }

    /// <summary>The picture, read so that its file is free again; <paramref name="width"/>: no wider than this. Null: it is gone.</summary>
    public static BitmapSource? Read(string name, int width = 0)
    {
        var key = name + "|" + width;
        if (width > 0 && Small.TryGetValue(key, out var known)) return known;
        try
        {
            using var file = new MemoryStream(File.ReadAllBytes(PathOf(name)));   // (given the file itself, Windows' decoder holds on to it for a while)
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (width > 0) b.DecodePixelWidth = width;
            b.StreamSource = file;
            b.EndInit();
            b.Freeze();
            if (width > 0) { if (Small.Count > 300) Small.Clear(); Small[key] = b; }
            return b;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>Those nobody speaks of go, unless they are of the last day (something may still be had back). Returns how many.</summary>
    public static int Tidy(IEnumerable<string> spokenOf, DateTime now)
    {
        if (!Directory.Exists(Folder)) return 0;
        var keep = spokenOf.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int gone = 0;
        foreach (var file in Directory.GetFiles(Folder))
        {
            if (keep.Contains(Path.GetFileName(file)) || now - File.GetLastWriteTime(file) < TimeSpan.FromDays(1)) continue;
            try { File.Delete(file); gone++; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* next time */ }
        }
        return gone;
    }
}
