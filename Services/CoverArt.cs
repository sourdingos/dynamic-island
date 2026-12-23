using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the covers of «Развлечения»: pictures read from their files off the island's thread and only as large as they are shown,
/// the latest ones kept; those taken from the internet and those the user chose lie in %LOCALAPPDATA%\DynamicIsland\covers.
/// </summary>
public static class CoverArt
{
    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicIsland", "covers");

    private const int Kept = 120;
    private static readonly Dictionary<string, (BitmapSource? Picture, long Used)> Cache = [];

    /// <summary>The picture comes into this place when it is read; what stands under it is seen till then, and if there is none.</summary>
    public static void Show(Image place, string file, double width)
    {
        if (file.Length == 0) return;
        double k = VisualTreeHelper.GetDpi(place).DpiScaleX;
        int px = (int)Math.Ceiling(width * Math.Max(1, k));
        var key = file + "|" + px;
        place.Tag = key;
        if (Cache.TryGetValue(key, out var had)) { Cache[key] = (had.Picture, Environment.TickCount64); place.Source = had.Picture; return; }
        _ = Task.Run(() => Read(file, px)).ContinueWith(t => place.Dispatcher.BeginInvoke(() =>
        {
            Cache[key] = (t.Result, Environment.TickCount64);
            if (Cache.Count > Kept) foreach (var old in Cache.OrderBy(c => c.Value.Used).Take(Kept / 4).Select(c => c.Key).ToList()) Cache.Remove(old);
            if (place.Tag as string != key || t.Result == null) return;
            place.Source = t.Result;
            if (!Motion.Reduced) place.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        }));
    }

    private static BitmapSource? Read(string file, int width)
    {
        try { return File.Exists(file) ? Decode(File.ReadAllBytes(file), width) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Null: not a picture, or one of a kind this Windows can't read.</summary>
    public static BitmapSource? Decode(byte[] bytes, int width)
    {
        try
        {
            using var s = new MemoryStream(bytes);
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (width > 0) b.DecodePixelWidth = width;
            b.StreamSource = s;
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException or FileFormatException) { return null; }
    }

    /// <summary>These bytes become the cover of this one, if they are a picture. Its file, or "".</summary>
    public static string Keep(string id, byte[] bytes)
    {
        if (Decode(bytes, 32) == null) return "";
        try
        {
            Directory.CreateDirectory(Folder);
            // another name each time: the old picture may still be shown
            Forget(id);
            var file = Path.Combine(Folder, $"{id}-{DateTime.Now:HHmmssfff}.img");
            File.WriteAllBytes(file, bytes);
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("cover: " + ex.GetType().Name + ": " + ex.Message); return ""; }
    }

    /// <summary>Its pictures of ours go (a file of the user's own or of Steam's is never touched).</summary>
    public static void Forget(string id)
    {
        try { if (id.Length > 8 && Directory.Exists(Folder)) foreach (var f in Directory.EnumerateFiles(Folder, id + "-*.img")) File.Delete(f); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* shown right now: it stays till the next time */ }
    }
}
