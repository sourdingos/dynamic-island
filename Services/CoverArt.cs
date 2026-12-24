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

    /// <summary>
    /// The picture comes into this place when it is read; what stands under it is seen till then, and if there is none. Where it is
    /// there in another size already (a tile is being made larger), that one stands in, and this one is read only once the size stays.
    /// </summary>
    public static void Show(Image place, string file, double width)
    {
        if (file.Length == 0) return;
        double k = VisualTreeHelper.GetDpi(place).DpiScaleX;
        int px = (int)Math.Ceiling(width * Math.Max(1, k));
        var key = file + "|" + px;
        place.Tag = key;
        if (Cache.TryGetValue(key, out var had)) { Cache[key] = (had.Picture, Environment.TickCount64); place.Source = had.Picture; return; }
        var other = OfAnotherSize(file, px);
        place.Source = other;
        _ = ReadFor(place, file, px, key, other);
    }

    private static async Task ReadFor(Image place, string file, int px, string key, BitmapSource? stoodIn)
    {
        if (stoodIn != null && stoodIn.PixelWidth * 2 >= px)
        {
            await Task.Delay(150);
            if (place.Tag as string != key) return;
            if (!place.IsLoaded) { place.Source = null; return; }   // the next size has taken its place; should it come back, it asks again
        }
        var read = await Task.Run(() => Read(file, px));
        Cache[key] = (read, Environment.TickCount64);
        if (Cache.Count > Kept) foreach (var old in Cache.OrderBy(c => c.Value.Used).Take(Kept / 4).Select(c => c.Key).ToList()) Cache.Remove(old);
        if (place.Tag as string != key || read == null) return;
        place.Source = read;
        if (stoodIn == null && !Motion.Reduced) place.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
    }

    /// <summary>The same picture as it was read for another place: the smallest of those large enough, else the largest.</summary>
    internal static BitmapSource? OfAnotherSize(string file, int px)
    {
        BitmapSource? best = null;
        foreach (var (key, (picture, _)) in Cache)
        {
            if (picture == null || !key.StartsWith(file, StringComparison.Ordinal) || key.Length <= file.Length || key[file.Length] != '|') continue;
            int wide = picture.PixelWidth;
            if (best == null || (best.PixelWidth < px ? wide > best.PixelWidth : wide >= px && wide < best.PixelWidth)) best = picture;
        }
        return best;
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

    /// <summary>A picture from the internet; null: no answer, or no picture.</summary>
    /// <param name="silent">called when nobody has answered at all</param>
    public static async Task<byte[]?> FetchAsync(System.Net.Http.HttpClient http, string url, CancellationToken stop, Action? silent = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var at) || at.Scheme is not ("https" or "http")) return null;
        try
        {
            using var a = await http.GetAsync(at, stop);
            if (!a.IsSuccessStatusCode || a.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true) return null;
            return await a.Content.ReadAsByteArrayAsync(stop);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or TaskCanceledException && !stop.IsCancellationRequested) { silent?.Invoke(); return null; }
    }

    /// <summary>
    /// A picture that is no upright cover (a banner, a square, a logo on nothing) is made into one: it stands across the middle with its
    /// own colours, out of focus, above and below; a logo on a ground that suits it. A cover comes back as it was; null: not a picture.
    /// </summary>
    public static Task<byte[]?> UprightAsync(byte[] bytes) => OnItsOwnThread(() => Upright(bytes));

    internal static byte[]? Upright(byte[] bytes)
    {
        if (Decode(bytes, 0) is not { } art) return null;
        double wide = art.PixelWidth / (double)Math.Max(1, art.PixelHeight);
        var points = new FormatConvertedBitmap(art, PixelFormats.Bgra32, null, 0);
        // is there nothing behind it? (looked at in a small copy)
        var small = new TransformedBitmap(points, new ScaleTransform(48.0 / art.PixelWidth, 48.0 / art.PixelHeight));
        int sw = small.PixelWidth, sh = small.PixelHeight;
        var px = new byte[sw * sh * 4];
        small.CopyPixels(px, sw * 4, 0);
        int clear = 0; double light = 0, weight = 0;
        for (int i = 0; i < px.Length; i += 4) { if (px[i + 3] < 200) clear++; double a = px[i + 3] / 255.0; weight += a; light += a * (0.2126 * px[i + 2] + 0.7152 * px[i + 1] + 0.0722 * px[i]) / 255; }
        bool logo = clear > sw * sh * 0.06;
        if (!logo && wide <= 0.86) return bytes;
        const double w = 540, h = 745;
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var dc = v.RenderOpen())
        {
            var all = new Rect(0, 0, w, h);
            if (logo)
            {
                var (hue, sat, _) = ColorTools.ToHsv(IconArt.Of(art).Main);
                bool dark = weight > 0 && light / weight < 0.22;   // a dark sign would be lost on a dark ground
                dc.DrawRectangle(dark ? new LinearGradientBrush(ColorTools.FromHsv(hue, sat * 0.12, 0.96), ColorTools.FromHsv(hue, sat * 0.25, 0.78), 90) : new LinearGradientBrush(ColorTools.FromHsv(hue, Math.Min(0.75, sat), 0.42), ColorTools.FromHsv(hue, Math.Min(0.8, sat), 0.13), 90), null, all);
                double k = Math.Min(w * (wide > 1.4 ? 0.84 : 0.62) / art.PixelWidth, h * 0.6 / art.PixelHeight);
                dc.DrawImage(art, new Rect((w - art.PixelWidth * k) / 2, (h - art.PixelHeight * k) * 0.47, art.PixelWidth * k, art.PixelHeight * k));
            }
            else
            {
                // out of focus: a copy of a few points, stretched over all of it
                var tiny = new TransformedBitmap(points, new ScaleTransform(12.0 / art.PixelWidth, 12.0 / art.PixelHeight));
                dc.DrawImage(tiny, new Rect(-w * 0.15, -h * 0.05, w * 1.3, h * 1.1));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x58, 0, 0, 0)), null, all);
                double high = w / wide, top = (h - high) * 0.44;
                var edge = new LinearGradientBrush([new(Colors.Transparent, 0), new(Colors.Black, Math.Min(0.1, 26 / high)), new(Colors.Black, 1 - Math.Min(0.1, 26 / high)), new(Colors.Transparent, 1)], 90);
                dc.PushOpacityMask(edge);
                dc.DrawImage(art, new Rect(0, top, w, high));
                dc.Pop();
            }
        }
        var made = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
        made.Render(v);
        var file = new JpegBitmapEncoder { QualityLevel = 92, Frames = { BitmapFrame.Create(new FormatConvertedBitmap(made, PixelFormats.Bgr32, null, 0)) } };
        using var s = new MemoryStream();
        file.Save(s);
        return s.ToArray();
    }

    /// <summary>WPF can draw off the island's thread, on one of its own: made when it is first wanted, and kept (it sleeps between the pictures).</summary>
    internal static async Task<T> OnItsOwnThread<T>(Func<T> work) => await (await Drawer.Value).InvokeAsync(work, System.Windows.Threading.DispatcherPriority.Background);

    private static readonly Lazy<Task<System.Windows.Threading.Dispatcher>> Drawer = new(() =>
    {
        var there = new TaskCompletionSource<System.Windows.Threading.Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() => { there.SetResult(System.Windows.Threading.Dispatcher.CurrentDispatcher); System.Windows.Threading.Dispatcher.Run(); }) { IsBackground = true, Name = "Atoll drawing" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return there.Task;
    });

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
