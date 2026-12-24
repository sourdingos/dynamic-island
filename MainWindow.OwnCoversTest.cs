#if DEBUG   // a look at covers for games without one: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; covers": games of any shop without a cover, an internet of our own that knows some of them: what stands on the shelf then, and the choice of another cover.</summary>
public partial class MainWindow
{
    /// <summary>A banner nobody has drawn, wider than it is high.</summary>
    private static byte[] MadeUpBanner(int n)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(ColorTools.FromHsv(n * 47 % 360, 0.7, 0.9), ColorTools.FromHsv((n * 47 + 80) % 360, 0.8, 0.35), 20), null, new Rect(0, 0, 460, 215));
            for (int i = 0; i < 7; i++) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), null, new Point(40 + i * 62, 60 + i * 17 % 90), 26, 26);
            dc.DrawRectangle(Brushes.White, null, new Rect(120, 96, 220, 26));
        }
        var b = new RenderTargetBitmap(460, 215, 96, 96, PixelFormats.Pbgra32);
        b.Render(v);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(b) } };
        using var s = new MemoryStream();
        png.Save(s);
        return s.ToArray();
    }

    private async Task OwnCoversAsync(string folder, Action<string, bool> check)
    {
        var home = Path.Combine(folder, "covers-data");
        Directory.CreateDirectory(home);
        CoverArt.Folder = Path.Combine(home, "covers");
        _games = new GameShelf(Path.Combine(home, "games.json"));
        string[] names = ["Лунный дозор", "Стальной архипелаг", "Забытый рубеж", "Синий караван", "Тихий сад", "Грозовой город", "Последний рассвет", "Дом у маяка"];
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var (name, i) in names.Select((n, i) => (n, i)))
            _games.Games.Add(new Game { Name = name, Shop = i % 2 == 0 ? "epic" : "", Exe = i >= 5 ? Path.Combine(windows, i == 5 ? "explorer.exe" : i == 6 ? "notepad.exe" : "regedit.exe") : @"C:\demo\" + i + ".exe", Before = 600 - i * 40, Last = DateTime.Now.AddDays(-i) });
        // Steam knows the first (an upright cover) and something only like the third; GOG the second; the encyclopedia the fourth, with a banner
        var net = new MadeUpNet((url, _) =>
        {
            if (url.Contains(".pic")) return url.Contains("banner") ? MadeUpBanner(url[^1]) : MadeUpCover(url[^1]);
            if (url.Contains("storesearch")) return url.Contains("Лунный") ? """{"items":[{"type":"app","name":"Лунный дозор","id":222}]}""" : url.Contains("Забытый") ? """{"items":[{"type":"app","name":"Забытый рубеж: саундтрек","id":333},{"type":"app","name":"Рубеж","id":334}]}""" : """{"items":[]}""";
            if (url.Contains("GetItems")) return 500;
            if (url.Contains("steamstatic")) return url.Contains("library_600x900") ? MadeUpCover(url.Contains("/222/") ? 3 : url.Contains("/333/") ? 4 : 6) : 404;
            if (url.Contains("gog.com")) return url.Contains("Стальной") ? """{"products":[{"id":"2","title":"Стальной архипелаг","productType":"game","coverVertical":"https://images.gog-statics.com/tall.pic1"}]}""" : """{"products":[]}""";
            if (url.Contains("ru.wikipedia")) return url.Contains("Синий") ? """{"query":{"pages":[{"title":"Синий караван (игра)","index":1,"description":"компьютерная игра 2020 года","thumbnail":{"source":"https://upload.wikimedia.org/banner.pic5"}}]}}""" : """{"batchcomplete":true}""";
            return url.Contains("wikipedia") ? 503 : 404;
        });
        _gameCovers = new GameCovers(net);
        _coversDone.Clear();
        _settings.FunPart = "games"; _funView = ""; _settings.TrackGames = true; _settings.GameCoversOnline = true;
        _pinnedOpen = true;
        TabFun.IsChecked = true; Expand();
        OpenFun("games");
        for (int i = 0; i < 160 && (_findingCovers || _coversDone.Count < names.Length); i++) await Task.Delay(50);
        await Task.Delay(900);
        Snap(folder, "covers-shelf");
        Game Of(int i) => Games.Games[i];
        check($"found by its name in Steam, GOG and Wikipedia ({net.Asked.Count} requests)", Of(0).Cover.Length > 0 && Of(1).Cover.Length > 0 && Of(3).Cover.Length > 0);
        check("what is only like it is not taken", Of(2).Cover.Length == 0 && Of(4).Cover.Length == 0);
        var made = Of(3).Cover.Length > 0 ? CoverArt.Decode(File.ReadAllBytes(Of(3).Cover), 0) : null;
        check($"a banner was made into a cover ({made?.PixelWidth}×{made?.PixelHeight})", made is { PixelWidth: 540, PixelHeight: 745 });
        bool icons = ShellIcons.Get(Path.Combine(windows, "notepad.exe"), 256) != null;   // Wine gives none
        check(icons ? $"for the rest there is an icon ({string.Join(", ", Games.Games.Skip(5).Select(g => Path.GetFileName(g.Icon.Length > 0 ? g.Icon : g.Exe)))})" : "icons can't be looked at here", !icons || FindAll<Image>(_shelfHost!).Count(i => i.Source != null) >= 6);
        int asked = net.Asked.Count;
        RenderFun();
        await Task.Delay(500);
        check("nobody is asked twice", net.Asked.Count == asked && Of(2).CoverAsked != null);

        // ---- another cover, by any name
        GoFun(Of(2).Id);
        await Task.Delay(300);
        FindAll<Button>(FunPage).First(b => b.IsVisible && b.Content as string == L.T("Найти обложку")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        List<StackPanel> Offers() => FindAll<StackPanel>(FunPage).Where(p => p.IsVisible && p.Cursor == System.Windows.Input.Cursors.Hand && System.Windows.Automation.AutomationProperties.GetName(p).StartsWith("Steam: ")).ToList();
        for (int i = 0; i < 80 && Offers().Count < 2; i++) await Task.Delay(50);
        await Task.Delay(500);
        Snap(folder, "covers-choice");
        check($"what is like it can be chosen by hand ({Offers().Count})", Offers().Count == 2);
        Offers()[0].RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        await Task.Delay(500);
        check("a click takes it", Of(2).Cover.Length > 0);

        // a tile with it is made larger, step by step: with every size the cover is there from the first moment on, and the last one is sharp
        var stand = new Grid { Width = 200, Height = 260, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        IslandContent.Children.Add(stand);
        Image Put(double wide)
        {
            stand.Children.Clear();
            var thumb = Thumb(Of(0).Cover, new Border { Background = Brushes.Red }, wide, wide * 1.38);
            stand.Children.Add(thumb);
            return thumb.Children.OfType<Image>().Single();
        }
        Put(60);
        await Task.Delay(600);
        var bare = new List<double>();
        Image last = null!;
        for (double wide = 61; wide <= 118; wide += 3)
        {
            last = Put(wide);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            if (last.Source == null || last.HasAnimatedProperties) bare.Add(wide);
            await Task.Delay(12);
        }
        check($"a cover being made larger is never away{(bare.Count > 0 ? ": it was at " + string.Join(", ", bare) : "")}", bare.Count == 0);
        await Task.Delay(700);
        check($"once it stays, it is read for its size ({(last.Source as BitmapSource)?.PixelWidth} for {last.Width:0})", last.Source is BitmapSource sharp && Math.Abs(sharp.PixelWidth - Math.Ceiling(last.Width * Math.Max(1, Dpi))) <= 1);
        IslandContent.Children.Remove(stand);
        GoFun("setup");
        await Task.Delay(500);
        Snap(folder, "covers-setup");
        _settings.GameCoversOnline = false;
        asked = net.Asked.Count;
        AskAllCovers();
        for (int i = 0; i < 80 && _findingCovers; i++) await Task.Delay(50);
        check($"switched off, nobody on the internet is asked ({net.Asked.Count - asked})", net.Asked.Count == asked);

        _settings.GameCoversOnline = true;
        _gameCovers.Dispose(); _gameCovers = null; _coversDone.Clear();
        _games = new GameShelf(Path.Combine(home, "none.json"));
        _funView = ""; TabHome.IsChecked = true;
        await Task.Delay(300);
    }
}
#endif
