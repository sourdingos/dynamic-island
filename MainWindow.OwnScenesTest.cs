#if DEBUG   // a look at the moving backgrounds: not in the release build
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; scenes": every moving background, open and folded, on a dark and a light island, and what a picture of it costs.
/// "decors": every decoration of the folded pill, floating and docked, in a few moments of its way. "looks": both galleries in the
/// settings, what a choice there does, and how it looks on the island itself.
/// </summary>
public partial class MainWindow
{
    private async Task OwnLooksAsync(string folder, Action<string, bool> check)
    {
        _settings.NewYearMode = "off"; _settings.Decor = ""; _settings.Backdrop = ""; ApplyNewYear(); ApplyScene();
        _pinnedOpen = true; TabSettings.IsChecked = true; Expand();
        ShowSettingsPageOf(DecorHost);
        await Task.Delay(900);
        var clock = Stopwatch.StartNew();
        async Task Pictured_()
        {
            for (int i = 0; i < 100 && FindAll<Image>(DecorHost).Any(p => p.Source == null); i++) await Task.Delay(50);
        }
        await Pictured_();
        check($"every card has its picture ({FindAll<Image>(DecorHost).Count()} of {DecorChoices.Length + BackdropChoices.Length}, {clock.ElapsedMilliseconds} ms after the page is there)", FindAll<Image>(DecorHost).Count(p => p.Source != null) == DecorChoices.Length + BackdropChoices.Length);
        void Choose(int tile, string id)
        {
            var name = (tile == 0 ? BackdropChoices : DecorChoices).First(c => c.Id == id).Name;
            var card = FindAll<Border>(DecorHost.Children[tile]).First(b => b.ToolTip as string == name);
            card.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        }
        async Task At(int tile, string picture)
        {
            await Task.Delay(300);
            SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + ((FrameworkElement)DecorHost.Children[tile]).TranslatePoint(new Point(), SettingsScroll).Y - 4);
            await Task.Delay(700);
            Snap(folder, picture);
        }

        // ---- what moves inside
        Choose(0, "flow");
        check("a background is chosen: it is on, and its colours, its strength and its speed can be set", _settings.Backdrop == "flow" && Season.Kind == "flow" && Season.IsVisible);
        await At(0, "looks-backdrops");
        _settings.BackdropSeen = 60; _settings.BackdropPace = 200; ApplyScene();
        check($"…{Season.Opacity:0.00} seen, {Season.Pace:0.00} times as fast", Math.Abs(Season.Opacity - 0.6) < 0.01 && Math.Abs(Season.Pace - 2) < 0.01);
        _settings.BackdropSeen = _settings.BackdropPace = 100;
        PlayMade("Кукушка", "Кино", "ru.yandex.desktop.music");
        await Task.Delay(500);
        var cover = _albumColor;
        check($"…in the cover's colours while music plays ({Season.Palette[0]}, the cover is {cover})", cover is { } c && Season.Palette[0] == c);
        PlayMade("", "", ""); await Task.Delay(500);
        check("…in its own after it", Season.Palette.SequenceEqual(SeasonView.OwnPalette));
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "winter"));
        check("a theme with a scene of its own is chosen: that scene, not the background", _settings.Backdrop == "" && Season.Kind == "winter");
        Choose(0, "none");
        check("…and none at all, if so wished", Season.Kind == "" && Season.Visibility == Visibility.Collapsed && _seasonPace == 0);
        Choose(0, "");
        check("…and as the theme has it", Season.Kind == "winter");
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "liquid"));
        Choose(0, "space");
        check("over liquid glass: the glass stays glass, its light over the background", Season.Kind == "space" && Season.Rim && _settings.Glass && _settings.Scene == "liquid");
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "midnight"));
        check("another theme without a scene: the background stays", Season.Kind == "space" && !Season.Rim);

        // ---- what hangs outside
        Choose(1, "neon");
        check("a decoration is chosen: it hangs, no New Year needed", _settings.Decor == "neon" && Garland.Kind == "neon" && !_newYearOn);
        await At(1, "looks-decors");
        _settings.DecorColor = "#FF375F"; ApplyGarland();
        check("…in a colour of one's own", Garland.Tint is [var first, ..] && first == Color.FromRgb(0xFF, 0x37, 0x5F));
        _settings.DecorColor = "";
        _settings.NewYearMode = "on"; ApplyNewYear();
        check("the New Year comes: the own choice stays", Garland.Kind == "neon" && _newYearOn);
        Choose(1, "none");
        check("none: not the New Year's either", Garland.Kind == "" && IslandTopMargin == (SnowOn ? 20 : 8));
        _settings.Garland = "bulbs"; _settings.Decor = ""; ApplyGarland();
        check("the New Year's own again", Garland.Kind == "bulbs");
        _settings.NewYearMode = "off"; _settings.Garland = null; ApplyNewYear();
        Choose(1, "auto");
        string today = DecorDays.For(DateTime.Today);
        check($"by the calendar: {Garland.Kind} today", Garland.Kind == (today == DecorDays.NewYearGarland ? "lights" : today));

        // ---- and on the island
        PlayMade("Кукушка", "Кино", "Spotify.exe");
        _settings.Karaoke = false;
        _settings.Parts.Left = [new MiniPart { Id = "cpu", Look = "ring" }]; _settings.Parts.Right = [new MiniPart { Id = "mic" }, new MiniPart { Id = "clock" }]; BuildMinis();
        _pinnedOpen = false; SetMode(Mode.Compact);
        foreach (var (decor, back) in new[] { ("sakura", "aurora"), ("lanterns", "synth"), ("halloween", "embers"), ("comet", "flow"), ("night", "space"), ("music", "waves") })
        {
            _settings.Decor = decor; _settings.Backdrop = back;
            ApplyGarland(); ApplyScene();
            if (decor == "music") PushSoundBars([.. Enumerable.Range(0, 16).Select(i => 0.9f - i * 0.05f)]);
            await Task.Delay(1500);
            SnapFolded(folder, "looks-" + decor);
            check($"{decor}: it is there, folded", _garlandShown && Garland.Kind == decor && Garland.Builds > 0);
        }
        _pinnedOpen = true; TabHome.IsChecked = true; Expand();
        foreach (var back in new[] { "aurora", "synth", "clouds" })
        {
            _settings.Backdrop = back; ApplyScene();
            await Task.Delay(1500);
            Snap(folder, "looks-open-" + back);
        }
        PlayMade("", "", "");
        _settings.Decor = _settings.Backdrop = ""; _settings.Parts = new MiniParts(); BuildMinis(); ApplyGarland(); ApplyScene();
        _pinnedOpen = false; SetMode(Mode.Compact);
        await Task.Delay(700);
    }

    private async Task OwnDecorsAsync(string folder, Action<string, bool> check)
    {
        FrameworkElement Hung(string kind, bool docked, double at, double width, double corner, bool noRoom = false)
        {
            var view = new GarlandView { Margin = new Thickness(-30, -14, -30, -72), Kind = kind, Docked = docked, Corner = corner, NoStrands = noRoom, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            view.Round(new Size(width, 36));
            view.Sound = Enumerable.Range(0, 16).Select(i => (float)(0.5 + 0.5 * Math.Sin(i * 1.7 + at * 3)) * (1 - i / 30f)).ToArray();
            view.Step(at);
            var pill = new Grid
            {
                Width = width, Height = 36, Margin = new Thickness(38, docked ? 0 : 22, 38, 76), Children =
                {
                    new Border { Background = Brushes.Black, CornerRadius = docked ? new CornerRadius(0, 0, corner, corner) : new CornerRadius(corner) },
                    new TextBlock { Text = kind, Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    view,
                },
            };
            return pill;
        }
        foreach (var (name, docked, corner) in new[] { ("decors", false, 18.0), ("decors-docked", true, 15.0) })
        {
            var sheet = new WrapPanel { Width = 1240 };
            foreach (var kind in GarlandView.Decors)
                foreach (double at in docked ? new[] { 3.3 } : [2.2, 5.1])
                    sheet.Children.Add(Hung(kind, docked, at, docked ? 230 : 230, corner));
            if (docked)
            {
                foreach (var kind in GarlandView.Kinds) sheet.Children.Add(Hung(kind, false, 2, 230, 8));   // squarer corners
                foreach (var kind in new[] { "neon", "sakura", "rain", "flags", "lanterns", "night", "bubbles", "fireflies" }) sheet.Children.Add(Hung(kind, false, 2, 230, 18, noRoom: true));
            }
            ShowOnSheet(sheet, new LinearGradientBrush(Color.FromRgb(0x39, 0x4A, 0x6B), Color.FromRgb(0x55, 0x3F, 0x66), 30), Path.Combine(folder, name + ".png"));
            var bare = FindAll<GarlandView>(sheet).Where(v => v.Kind != "rain" && v.Movers.Count + v.Glows.Count() + v.Bars.Count == 0).Select(v => v.Kind + (v.NoStrands ? " (no room below)" : ""));
            check($"{name}: each has something that shines or moves (all but: {string.Join(", ", bare)})", !bare.Any(k => !k.EndsWith(')')));
        }
        await Task.Delay(50);
    }

    private async Task OwnScenesAsync(string folder, Action<string, bool> check)
    {
        foreach (bool light in new[] { false, true })
        {
            var sheet = new WrapPanel { Width = 1300 };
            foreach (var kind in SeasonView.Scenes.Concat(SeasonView.Seasons))
            {
                SeasonView Of(double w, double h, bool compact)
                {
                    var v = new SeasonView { Kind = kind, Width = w, Height = h, Folded = compact, Light = light, Level = 0.7, Clip = new RectangleGeometry(new Rect(0, 0, w, h), compact ? h / 2 : 26, compact ? h / 2 : 26) };
                    v.Measure(new Size(w, h)); v.Arrange(new Rect(0, 0, w, h));
                    for (int i = 0; i < 260; i++) v.Step(0.04);
                    return v;
                }
                var under = new SolidColorBrush(light ? Color.FromRgb(0xF6, 0xF6, 0xF9) : Colors.Black);
                var ink = light ? Brushes.Black : Brushes.White;
                FrameworkElement Framed(SeasonView v, string words, double size) => new Grid
                {
                    Margin = new Thickness(6), Children =
                    {
                        new Border { Background = under, CornerRadius = new CornerRadius(v.Folded ? v.Height / 2 : 26) }, v,
                        new TextBlock { Text = words, Foreground = ink, FontSize = size, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    },
                };
                sheet.Children.Add(new StackPanel { Children = { Framed(Of(306, 200, false), kind, 15), Framed(Of(220, 36, true), "12:34", 13) } });
            }
            ShowOnSheet(sheet, new SolidColorBrush(Color.FromRgb(0x4A, 0x55, 0x70)), Path.Combine(folder, light ? "scenes-light.png" : "scenes.png"));
        }

        // what one picture costs the island's thread, at the open island's size and at the capsule's
        var slow = new List<string>();
        foreach (var kind in SeasonView.Scenes.Concat(SeasonView.Seasons))
        {
            double[] ms = new double[2];
            for (int c = 0; c < 2; c++)
            {
                var size = c == 0 ? new Size(620, 520) : new Size(220, 36);
                var v = new SeasonView { Kind = kind, Width = size.Width, Height = size.Height, Folded = c == 1 };
                v.Measure(size); v.Arrange(new Rect(size));
                for (int i = 0; i < 40; i++) { v.Step(0.033); v.Arrange(new Rect(size)); }
                var clock = Stopwatch.StartNew();
                for (int i = 0; i < 120; i++) { v.Step(0.033); v.Arrange(new Rect(size)); }
                ms[c] = clock.Elapsed.TotalMilliseconds / 120;
            }
            Log.Write($"own: {kind}: {ms[0]:0.00} ms a picture open, {ms[1]:0.00} folded");
            if (ms[0] > 4 || ms[1] > 1.2) slow.Add(kind);
        }
        check($"no background takes long to draw ({string.Join(", ", slow)})", slow.Count == 0);
        await Task.Delay(50);
    }

    /// <summary>"blurcost": what a living background takes on the open island, with the plates blurred and without; which part of the work is whose.</summary>
    private async Task OwnBlurCostAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        Motion.TestSystemReduced = Motion.TestNoTransparency = false;
        ApplyGlass();
        FillShelves(folder, 14, 12);
        _settings.HomeWidgets.Clear();
        foreach (var (id, shape) in new[] { ("games", "M"), ("manga", "M"), ("todo", "M"), ("calendar", "S") }) _settings.HomeWidgets[id] = shape;
        BuildHome();
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        Expand();
        await Task.Delay(25000);   // the pages made ahead are done by then
        var me = Process.GetCurrentProcess();
        async Task Take(string what)
        {
            await Task.Delay(1500);
            me.Refresh();
            var was = me.TotalProcessorTime; var clock = Stopwatch.StartNew(); long drawn = Season.Pictures;
            await Task.Delay(5000);
            me.Refresh();
            Log.Write($"own: blurcost, {what}: {((me.TotalProcessorTime - was).TotalMilliseconds / clock.Elapsed.TotalMilliseconds * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture)} % of a core, {((Season.Pictures - drawn) / clock.Elapsed.TotalSeconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} pictures of the background a second");
        }
        void Blur(int v) { SetLook("tiles.blur", v.ToString()); AtelierRefresh(all: true); }
        await Take("plain");
        foreach (var scene in new[] { "aurora", "rain" })
        {
            _settings.Backdrop = scene; ApplyScene();
            Blur(0);
            await Take(scene);
            Season.Hollow = true;
            await Take(scene + ", all round it but not itself");
            ExpandedView.Visibility = System.Windows.Visibility.Hidden;
            await Take(scene + ", neither it nor the page");
            Season.Hollow = false;
            await Take(scene + ", without the page");
            ExpandedView.Visibility = System.Windows.Visibility.Visible;
            var cut = Season.Clip;
            Season.Clip = null;
            await Take(scene + ", not cut to the outline");
            Season.Clip = cut;
            var body = IslandContent.Clip;
            IslandContent.Clip = null;
            await Take(scene + ", the page not cut");
            IslandContent.Clip = body;
            Blur(40);
            await Take(scene + ", blurred 40");
            Season.Hollow = true;
            await Take(scene + ", blurred 40, all but itself");
            Season.Hollow = false;
        }
        check("measured", true);
    }

    /// <summary>
    /// "scenery": the island folds and opens again and again on the northern lights and the screen itself is photographed: does the scene go
    /// out for a moment? (With a new small picture for every size it did in 27 of 28 goes, for a tenth of the time.)
    /// </summary>
    private async Task OwnSceneryAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        Motion.TestSystemReduced = Motion.TestNoTransparency = false;
        ApplyGlass();
        (_settings.Reactive, _settings.ShowShadow) = (false, false);
        ApplyLook();
        _settings.HomeWidgets.Clear();
        BuildHome();
        _pinnedOpen = false; SetMode(Mode.Compact);
        var fake = _fakeCursor;
        _fakeCursor = null;
        NoClickOutside = true;
        using var behind = new Behind(SystemParameters.PrimaryScreenWidth, Math.Min(900, SystemParameters.PrimaryScreenHeight - 80));
        Native.SetCursorPos(300, 700);
        _settings.Backdrop = "aurora"; ApplyScene();
        SetLook("tiles.blur", "0"); AtelierRefresh(all: true);
        TabHome.IsChecked = true;
        for (int i = 0; i < 90 && _warmIn > 0; i++) await Task.Delay(1000);
        await Task.Delay(5000);
        var pill = Island.PointToScreen(new Point(Island.ActualWidth / 2, Island.ActualHeight / 2));
        var piece = new System.Drawing.Rectangle((int)pill.X - 380, 0, 760, 640);
        // how much light there is on what the island covers
        double Lit(byte[] px)
        {
            long sum = 0; int n = 0;
            int w = piece.Width / 2;
            var wall = (B: px[px.Length - 3], G: px[px.Length - 2], R: px[px.Length - 1]);
            for (int i = 0; i < px.Length; i += 3)
            {
                if (Math.Abs(px[i] - wall.B) + Math.Abs(px[i + 1] - wall.G) + Math.Abs(px[i + 2] - wall.R) < 24) continue;
                n++;
                int most = Math.Max(px[i + 1], px[i + 2]) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));   // colour: green lights, red lava
                if (most > 10) sum += most;
            }
            return n == 0 ? 0 : (double)sum / n;
        }
        foreach (var scene in new[] { "aurora", "lava" })
            foreach (var level in new[] { "off", "full" })
            {
                _settings.Backdrop = scene; ApplyScene();
                _settings.MotionLevel = level; ApplyMotionLevel();
                int dark = 0, times = 0, all = 0;
                for (int round = 0; round < 6; round++)
                    foreach (bool open in new[] { true, false })
                    {
                        await Task.Delay(700);
                        var (_, photos, stop) = Photograph(piece);
                        _pinnedOpen = open;
                        if (open) Expand(); else SetMode(Mode.Compact);
                        await Task.Delay(1100);
                        await Task.Run(stop);
                        var lit = photos.Select(p => Lit(p.Px)).ToList();
                        all += lit.Count;
                        double Most(int from, int to) { double m = 0; for (int i = Math.Max(0, from); i <= Math.Min(lit.Count - 1, to); i++) m = Math.Max(m, lit[i]); return m; }
                        var gone = Enumerable.Range(1, Math.Max(0, lit.Count - 2)).Where(n => lit[n] < 0.35 * Math.Min(Most(n - 6, n - 1), Most(n + 1, n + 6))).ToList();
                        if (gone.Count > 0) { times++; dark += gone.Count; }
                        Log.Write($"own: scenery, {scene}, {level}, {(open ? "opens" : "folds")}: {string.Join(" ", lit.Select(v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))}{(gone.Count > 0 ? $" | it went out in {string.Join(", ", gone)}" : "")}");
                    }
                check($"{scene}, {level}: the scene never goes out ({times} of 12 times, {dark} pictures of {all})", times == 0);
            }
        // the glass, without motion: another colour behind the island every quarter of a second
        _settings.Backdrop = ""; ApplyScene();
        (_settings.Glass, _settings.GlassTint) = (true, 30);
        _settings.MotionLevel = "off"; ApplyMotionLevel();
        (byte B, byte G, byte R)[] three = [(40, 40, 230), (40, 220, 40), (240, 60, 40)];
        int colour = 0;
        byte[] Backdrop(int w, int h) { var px = new byte[w * h * 4]; for (int i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (three[colour].B, three[colour].G, three[colour].R, 255); return px; }
        _frostTestBackdrop = Backdrop;
        ApplyGlass();
        foreach (bool was in new[] { true, false })
        {
            FrostAsItWas = was;
            string who = was ? "the glass as it was" : "the glass";
            // which of the three each picture shows on the island: 0…2, or - for none of them
            string Row(List<Photo> photos) => string.Concat(photos.Select(p =>
            {
                long[] sum = new long[3]; int n = 0;
                var px = p.Px;
                var wall = (B: px[^3], G: px[^2], R: px[^1]);
                for (int i = 0; i < px.Length; i += 3) if (Math.Abs(px[i] - wall.B) + Math.Abs(px[i + 1] - wall.G) + Math.Abs(px[i + 2] - wall.R) >= 24) { sum[0] += px[i + 2]; sum[1] += px[i + 1]; sum[2] += px[i]; n++; }
                if (n < 200) return "-";
                int most = Array.IndexOf(sum, sum.Max());
                return sum[most] > 1.6 * sum.Where((_, k) => k != most).Max() ? most.ToString() : "-";
            }));
            foreach (bool open in new[] { false, true })
            {
                _pinnedOpen = open;
                if (open) Expand(); else SetMode(Mode.Compact);
                await Task.Delay(1500);
                var (_, photos, stop) = Photograph(piece);
                for (int k = 0; k < 14; k++) { colour = (colour + 1) % 3; GrabFrost(Island.ActualWidth, Island.ActualHeight); await Task.Delay(250); }
                await Task.Run(stop);
                string row = Row(photos);
                // each colour once, one after another: whatever comes between them is a flash
                var runs = System.Text.RegularExpressions.Regex.Matches(row, @"(.)\1*").Select(m => m.Value[0]).ToList();
                int flashes = runs.Zip(runs.Skip(1), (a, b) => a == '-' || b == '-' || (b - a + 3) % 3 != 1).Count(f => f);
                Log.Write($"own: scenery, {who}, {(open ? "open" : "folded")}: {row} | {flashes} flashes in 14 changes");
                if (!was) check($"{who}, {(open ? "open" : "folded")}: what is behind it changes without a flash ({flashes})", flashes == 0);
            }
            int goes = 0, out_ = 0;
            for (int round = 0; round < 8; round++)
            {
                bool open = round % 2 == 1;   // it is open now
                await Task.Delay(700);
                var (_, photos, stop) = Photograph(piece);
                _pinnedOpen = open;
                if (open) Expand(); else SetMode(Mode.Compact);
                await Task.Delay(900);
                await Task.Run(stop);
                string row = Row(photos);
                int gone = row.Count(c => c != row[^1]);
                if (gone > 0) goes++;
                out_ += gone;
                Log.Write($"own: scenery, {who}, {(open ? "opens" : "folds")}: {row}");
            }
            if (!was) check($"{who}: opening and folding what is behind it stays there ({goes} of 8 times without it, {out_} pictures)", goes == 0);
        }
        FrostAsItWas = false;
        _frostTestBackdrop = null;
        _settings.Glass = false; ApplyGlass();
        _fakeCursor = fake;
    }
}
#endif
