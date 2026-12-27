#if DEBUG   // a look at the looks in the mood of games: not in the release build
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; gamescenes": the five backgrounds, open and folded, in two moments each, and what a picture of them costs. "gamelooks": the tile of looks in the settings, each of them on the island, and the way back.</summary>
public partial class MainWindow
{
    /// <summary>Waits for the pictures of the cards in there, as the page stands or scrolled past all of it: how many there are.</summary>
    private async Task<int> PicturedAsync(FrameworkElement host, bool scroll)
    {
        int Now() => FindAll<System.Windows.Controls.Image>(host).Count(p => p.Source != null);
        double top = SettingsScroll.VerticalOffset + host.TranslatePoint(new Point(), SettingsScroll).Y, page = Math.Max(100, SettingsScroll.ViewportHeight * 0.8);
        for (double y = 0; y <= (scroll ? host.ActualHeight + page : 0); y += page)
        {
            if (scroll) SettingsScroll.ScrollToVerticalOffset(top + y);
            for (int was = -1, still = 0; still < 5; was = Now()) { await Task.Delay(100); still = Now() == was ? still + 1 : 0; }
        }
        return Now();
    }

    /// <summary>"lookmoves": what is seen on the screen as the island with a look opens, goes to another page and folds, a picture every few hundredths of a second.</summary>
    private async Task OwnLookMovesAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        ApplyGlass();
        _pinnedOpen = false; SetMode(Mode.Compact);
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        var wall = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Left = s.Left / Dpi, Top = s.Top / Dpi, Width = s.Width / Dpi, Height = s.Height / Dpi, Background = new SolidColorBrush(Color.FromRgb(0x8C, 0x9A, 0xAE)) };
        wall.Show();
        Native.KeepTopmost(new System.Windows.Interop.WindowInteropHelper(wall).Handle);
        Native.KeepTopmost(_hwnd);
        foreach (var id in new[] { "dungeon", "wood" })
        {
            PutOnLook(GameLooks.First(l => l.Id == id));
            await Task.Delay(4500);
            async Task Strip(string name, Action act)
            {
                var all = new List<System.Drawing.Bitmap>();
                var clock = Stopwatch.StartNew();
                act();
                foreach (int at in new[] { 30, 90, 150, 220, 300, 400, 550, 900 })
                {
                    await Task.Delay(Math.Max(1, at - (int)clock.ElapsedMilliseconds));
                    all.Add(Middle(900, 470));
                }
                Sheet(all, 4, 1).Save(Path.Combine(folder, $"moves-{id}-{name}.png"));
                foreach (var b in all) b.Dispose();
                await Task.Delay(600);
            }
            _pinnedOpen = true;
            TabHome.IsChecked = true;
            await Strip("1opens", Expand);
            await Strip("2tab", () => TabCalendar.IsChecked = true);
            await Strip("3tab", () => TabTimer.IsChecked = true);
            _pinnedOpen = false;
            await Strip("4folds", () => SetMode(Mode.Compact));
        }
        wall.Close();
        TakeLookOff();
        check("seen", true);
    }

    private async Task OwnGameScenesAsync(string folder, Action<string, bool> check)
    {
        foreach (var kind in SeasonView.GameScenes)
        {
            var sheet = new StackPanel();
            foreach (var (w, h, at) in new[] { (620.0, 380.0, 6.0), (620.0, 380.0, 19.0), (250.0, 36.0, 6.0), (250.0, 36.0, 9.0) })
            {
                var v = new SeasonView { Kind = kind, Folded = h < 60, Width = w, Height = h };
                v.Measure(new Size(w, h)); v.Arrange(new Rect(0, 0, w, h));
                for (double t = 0; t < at; t += 0.1) v.Step(0.1);
                var clock = Stopwatch.StartNew();
                var isle = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(h < 60 ? 18 : 30), Background = Brushes.Black, Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Left, Child = v };
                v.Clip = new RectangleGeometry(new Rect(0, 0, w, h), h < 60 ? 18 : 30, h < 60 ? 18 : 30);
                sheet.Children.Add(isle);
            }
            ShowOnSheet(sheet, new SolidColorBrush(Color.FromRgb(0x46, 0x5A, 0x78)), Path.Combine(folder, $"game-{kind}.png"));
        }
        // another page is another size: what stands still must stay where it was (from the middle of the upper or of the lower edge)
        foreach (var kind in SeasonView.GameScenes)
        {
            BitmapSource At(double w, double h, bool folded)
            {
                var v = new SeasonView { Kind = kind, Folded = folded, Width = w, Height = h };
                v.Measure(new Size(w, h)); v.Arrange(new Rect(0, 0, w, h));
                for (double t = 0; t < 6; t += 0.1) v.Step(0.1);
                v.InvalidateVisual(); v.UpdateLayout();
                var b = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
                b.Render(v);
                return b;
            }
            // how much 300 points of the middle differ, hung from above and from below
            double Differs(BitmapSource a, BitmapSource b, int high, bool below)
            {
                byte[] Middle(BitmapSource s)
                {
                    var px = new byte[300 * high * 4];
                    s.CopyPixels(new Int32Rect(s.PixelWidth / 2 - 150, below ? s.PixelHeight - high - 2 : 2, 300, high), px, 300 * 4, 0);
                    return px;
                }
                var (p, q) = (Middle(a), Middle(b));
                long sum = 0;
                for (int i = 0; i < p.Length; i++) sum += Math.Abs(p[i] - q[i]);
                return sum / (double)p.Length;
            }
            var (small, large) = (At(640, 300, false), At(860, 560, false));
            double above = Differs(small, large, 120, false), beneath = Differs(small, large, 120, true);
            check($"{kind}: on a larger page the background stays where it was (differs by {above:0.0} from above, {beneath:0.0} from below)", Math.Min(above, beneath) < 3.2);
            var (narrow, wide) = (At(200, 36, true), At(330, 36, true));
            check($"{kind}: folded and longer, it stays too ({Differs2(narrow, wide):0.0})", Differs2(narrow, wide) < 9);
            double Differs2(BitmapSource a, BitmapSource b)
            {
                byte[] Middle(BitmapSource s) { var px = new byte[80 * 30 * 4]; s.CopyPixels(new Int32Rect(s.PixelWidth / 2 - 40, 3, 80, 30), px, 80 * 4, 0); return px; }
                var (p, q) = (Middle(a), Middle(b));
                return p.Zip(q, (x, y) => Math.Abs(x - y)).Average();
            }
        }
        // what a picture of each costs once it stands
        foreach (var kind in SeasonView.GameScenes)
            foreach (var (w, h) in new[] { (620.0, 380.0), (250.0, 36.0) })
            {
                var v = new SeasonView { Kind = kind, Folded = h < 60, Width = w, Height = h };
                var host = new Border { Child = v };
                void Draw() { v.Step(0.05); host.Measure(new Size(w, h)); host.Arrange(new Rect(0, 0, w, h)); host.UpdateLayout(); }
                Draw(); await Task.Delay(180); Draw();
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < 60; i++) Draw();
                double ms = clock.Elapsed.TotalMilliseconds / 60;
                check($"{kind} {(h < 60 ? "folded" : "open")}: {ms:0.00} ms a picture on the island's thread", ms < 6);
            }
        // ---- what hangs round the pill to go with them
        FrameworkElement Hung(string kind, bool docked, double at, bool noRoom = false)
        {
            var view = new GarlandView { Margin = new Thickness(-30, -14, -30, -72), Kind = kind, Docked = docked, Corner = docked ? 15 : 18, NoStrands = noRoom, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            view.Round(new Size(240, 36));
            view.Step(at);
            return new Grid
            {
                Width = 240, Height = 36, Margin = new Thickness(36, docked ? 0 : 20, 36, noRoom ? 20 : 70),
                Children = { new Border { Background = Brushes.Black, CornerRadius = docked ? new CornerRadius(0, 0, 15, 15) : new CornerRadius(18) }, view },
            };
        }
        var hung = new WrapPanel { Width = 960 };
        foreach (var kind in GarlandView.GameDecors)
        {
            hung.Children.Add(Hung(kind, false, 2.2)); hung.Children.Add(Hung(kind, false, 7.4)); hung.Children.Add(Hung(kind, true, 3.3));
        }
        foreach (var kind in GarlandView.GameDecors) hung.Children.Add(Hung(kind, false, 2.2, noRoom: true));
        ShowOnSheet(hung, new LinearGradientBrush(Color.FromRgb(0x39, 0x4A, 0x6B), Color.FromRgb(0x55, 0x3F, 0x66), 30), Path.Combine(folder, "game-decors.png"));
        await Task.CompletedTask;
    }

    private async Task OwnGameLooksAsync(string folder, Action<string, bool> check)
    {
        bool? lite = _settings.LiteGraphics;
        _settings.LiteGraphics = false;
        _settings.NewYearMode = "off"; _settings.Decor = "hearts"; _settings.Backdrop = "waves"; _settings.LookBefore = null; _settings.Character = "fox"; Character.Kind = "fox";
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "ocean"));
        SetLook("tiles.tone", ""); SetLook("tiles.tint", "");
        ApplyNewYear(); ApplyScene(); ApplyGarland();
        string Now() => string.Join("|", _settings.ThemeId, _settings.IslandColor, _settings.AccentColor, _settings.Aura, _settings.Scene, _settings.DarkTheme, _settings.Decor, _settings.Backdrop, _settings.Character, Look("tiles.tone"), Look("tiles.tint"));
        string first = Now();
        _pinnedOpen = true; TabSettings.IsChecked = true; Expand();
        ShowSettingsPageOf(GameLooksHost);
        await Task.Delay(900);
        int cards = await PicturedAsync(GameLooksHost, scroll: true);
        check($"each look has its picture ({cards} of {GameLooks.Length})", cards == GameLooks.Length);
        var back = FindAll<Button>(GameLooksHost).Single();
        check("before any of them there is nothing to take back", !back.IsVisible);
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + GameLooksHost.TranslatePoint(new Point(), SettingsScroll).Y - 4);
        await Task.Delay(500);
        Snap(folder, "gamelooks-tile");
        void Choose(string name) => FindAll<Border>(GameLooksHost).First(b => b.ToolTip as string == name)
            .RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        foreach (var look in GameLooks)
        {
            TabSettings.IsChecked = true;
            await Task.Delay(300);
            Choose(look.Name);
            check($"{look.Id}: its colour, its background, its decoration, its character, all at once", _settings.IslandColor == look.Island && _settings.AccentColor == look.Accent && Season.Kind == look.Scene && Garland.Kind == look.Decor
                && (look.Character.Length == 0 || Character.Kind == look.Character) && GameLookOn?.Id == look.Id && back.IsVisible);
            TabHome.IsChecked = true;
            await Task.Delay(1300);
            Snap(folder, $"gamelook-{look.Id}-home");
            _pinnedOpen = false; SetMode(Mode.Compact);
            await Task.Delay(1100);
            Snap(folder, $"gamelook-{look.Id}-pill");
            _pinnedOpen = true; Expand();
            await Task.Delay(500);
        }
        TabSettings.IsChecked = true;
        await Task.Delay(400);
        SetIslandColor("#334455");
        check("its colour changed by hand: it is still the look that is on", GameLookOn?.Id == "wood");
        back.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        check($"all of it taken back after five looks, one after another ({Now()})", Now() == first && _settings.LookBefore == null && !back.IsVisible && Garland.Kind == "hearts" && Season.Kind == "waves" && Character.Kind == "fox");
        _settings.LiteGraphics = lite;
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "midnight"));
        _settings.Decor = _settings.Backdrop = ""; _settings.Character = "eyes"; Character.Kind = "eyes";
        ApplyScene(); ApplyGarland(); AtelierRefresh(all: true);
    }
}
#endif
