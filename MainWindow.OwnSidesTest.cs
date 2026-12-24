#if DEBUG   // a look at the small parts: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; sides": every small part in every look, the circles beside the capsule and the parts in it, what a click and the wheel do, the editor in Settings.</summary>
public partial class MainWindow
{
    private async Task OwnSidesAsync(string folder, Action<string, bool> check)
    {
        static void Press(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        static MiniPart P(string id, string look = "", string color = "") => new() { Id = id, Look = look, Color = color };
        _stats.Sample(); await Task.Delay(300); _stats.Sample();
        _demoMedia = new MediaSnapshot("Ночной город", "Demo Artist", "Yandex", "yandex", DemoArt(), true, TimeSpan.FromSeconds(73), DateTimeOffset.Now, TimeSpan.FromSeconds(214));
        _settings.MusicHeart = "none";
        _settings.Karaoke = false;   // a long line of a song sends the capsule's own parts away
        _settings.DiscordSidePill = _settings.ShowDiscordCall = true;
        UpdateMediaUi();
        SampleNet();
        await RefreshControlsAsync();

        // ---- every part in every look
        var sheet = new StackPanel { Width = 900 };
        int bad = 0, made = 0;
        foreach (var group in MiniKinds.GroupBy(k => k.Group))
        {
            sheet.Children.Add(new TextBlock { Text = group.Key, Foreground = Brushes.White, FontSize = 14, Margin = new Thickness(8, 10, 0, 4) });
            var row = new WrapPanel();
            foreach (var k in group)
                foreach (var look in k.AllLooks)
                    foreach (var alone in new[] { true, false })
                    {
                        if (MakeMini(P(k.Id, look), alone ? 32 : InsideSize, alone) is not { } m) { bad++; continue; }
                        made++;
                        if (look == "graph") for (int i = 0; i < 24; i++) m.View.Show(new MiniView.Face(m.View.Shown.Glyph, "42%", Level: 0.4 + 0.3 * Math.Sin(i / 3.0)));
                        m.View.Margin = new Thickness(5, 4, 5, 4);
                        row.Children.Add(m.View);
                    }
            sheet.Children.Add(row);
        }
        ShowOnSheet(sheet, new SolidColorBrush(Color.FromRgb(0x3A, 0x46, 0x66)), Path.Combine(folder, "sides-all.png"));
        check($"{MiniKinds.Count} kinds, {made} looks, all of them made", bad == 0 && made > 100 && MiniKinds.Select(k => k.Id).Distinct().Count() == MiniKinds.Count);

        // ---- on the capsule and beside it
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(1200);
        double before = Island.ActualWidth;
        _settings.Parts = new MiniParts
        {
            Left = [P("record"), P("region"), P("mic")],
            InLeft = [P("cpu", "num")],
            InRight = [P("ram", "value")],
            Right = [P("volume"), P("date"), P("tab:TabNotes"), P("timer"), P(OpenPart + "https://ya.ru")],
        };
        BuildMinis();
        await Task.Delay(1500);
        SnapFolded(folder, "sides-folded");
        List<Mini> Mine() => _sideMinis.Where(m => m != _heart).ToList();   // the heart that comes by itself is another matter
        var seen = Mine().Select(m => m.View).ToList();
        Rect At(FrameworkElement e) => e.TransformToAncestor(Root).TransformBounds(new Rect(e.RenderSize));
        var isl = At(Island);
        check($"three circles to the left, five to the right, none over the capsule ({Of(isl)}; {string.Join(", ", seen.Select(v => $"{At(v).X:0}"))})",
            _sidesShown && seen.Count == 8 && seen.All(v => v.Opacity > 0.99 && (SidesPanel.GetLeft(v) ? At(v).Right <= isl.Left - 6 : At(v).Left >= isl.Right + 6)) && Sides.LeftOut == 0
            && seen.Take(3).Select(v => At(v).X).SequenceEqual(seen.Take(3).Select(v => At(v).X).Order()) && seen.All(v => Math.Abs(At(v).Y + At(v).Height / 2 - isl.Y - isl.Height / 2) < 1.5));
        check($"the capsule made room for the two inside ({before:0} -> {Island.ActualWidth:0}), they are in it",
            Island.ActualWidth > before && _pillMinis.Count == 2 && _pillMinis.All(m => m.View.IsVisible && isl.Contains(At(m.View))));
        bool Catches(FrameworkElement e) { var r = At(e); return CatchesClicks(Root.PointToScreen(new Point(r.X + r.Width / 2, r.Y + r.Height / 2))); }
        Island.IsHitTestVisible = true;
        check("a circle takes the click, the gap between two lets it through", seen.All(Catches)
            && !CatchesClicks(Root.PointToScreen(new Point(At(seen[4]).Right + SidesPanel.Between / 2, isl.Y + 3))));
        Island.IsHitTestVisible = false;

        // the clicks and the wheel
        bool wasDnd = FocusMode.IsOn;
        _settings.Parts.Left[0] = P("dnd"); BuildMinis(); await Task.Delay(900);
        var dnd = Mine()[0];
        dnd.View.Press!(); await Task.Delay(500);
        check($"a click switches \"do not disturb\" on, and the circle lights up", FocusMode.IsOn && dnd.View.Shown.On);
        dnd.View.Press!(); await Task.Delay(500);
        check($"…and off again", !FocusMode.IsOn && !dnd.View.Shown.On && !wasDnd);
        var timer = _sideMinis.First(m => m.Kind.Id == "timer");
        timer.View.Wheel!(1); timer.View.Wheel!(1);
        check($"the wheel over the timer: {_settings.PartTimer} minutes", _settings.PartTimer == 7 && timer.View.Shown.Text == "7:00");
        timer.View.Press!(); await Task.Delay(700);
        check($"a click starts it ({_timer.Display}), the circle follows it", _timer.Running && timer.View.Shown.Text is "07:00" or "06:59" && _timer.Duration == TimeSpan.FromMinutes(7));
        timer.View.Press!(); await Task.Delay(300);
        check("another one pauses it", !_timer.Running && _timer.Active);
        _timer.Reset(); _settings.PartTimer = 5;
        await Task.Delay(600);
        var notes = _sideMinis.First(m => m.Kind.Id == "tab:TabNotes");
        notes.View.Press!(); await Task.Delay(1200);
        check($"the notes' circle opens the island on the notes ({_mode}); the circles are away", _mode == Mode.Expanded && TabNotes.IsChecked == true && !_sidesShown && Sides.Visibility == Visibility.Hidden);
        _pinnedOpen = false; SetMode(Mode.Compact);
        // as it folds they come only when it is there
        bool early = false;
        for (int i = 0; i < 80; i++) { early |= _sidesShown && Island.ActualWidth > TargetSize(Mode.Compact).Width + 30; await Task.Delay(12); }
        await Task.Delay(500);
        check("folded: they come back, not before the capsule is there", _sidesShown && !early);

        // a notice: the capsule gets wider, they step aside; a call: the last ones give way
        ShowToast("\uE73E", "Скачано", "довольно длинное имя файла.zip", ms: 1600);
        await Task.Delay(1100);
        SnapFolded(folder, "sides-notice");
        isl = At(Island);
        check($"a notice ({_mode}, {isl.Width:0} wide): they stand beside it", _mode == Mode.Toast && _sidesShown && _sideMinis.All(m => m.View.RenderSize.Width == 0 || !At(m.View).IntersectsWith(isl)));
        await Task.Delay(1600);
        _discordInCall = _demoDiscord = _liveDemo = true; _callSince = DateTime.Now.AddMinutes(-4);
        await Task.Delay(1500);
        SnapFolded(folder, "sides-call");
        var call = _callPill != null && _callShown ? At(_callPill) : Rect.Empty;
        check($"a Discord call stands past them ({Of(call)}, {Sides.LeftOut} gave way)", !call.IsEmpty && call.Right <= Root.ActualWidth && _sideMinis.All(m => Clear(m.View, call)));
        bool Clear(FrameworkElement v, Rect r) => v.RenderSize.Width == 0 || At(v).Right > Root.ActualWidth || !At(v).IntersectsWith(r) || System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(v).Width == 0;
        _discordInCall = _demoDiscord = _liveDemo = false;
        await Task.Delay(1200);

        // moved, given another look, removed
        var first = _settings.Parts.Left[^1];
        MoveMini(first, 1);
        check($"moved right from the last circle on the left: into the capsule ({string.Join(" ", _settings.Parts.InLeft.Select(p => p.Id))})", _settings.Parts.InLeft[0] == first && _settings.Parts.Left.Count == 2);
        for (int i = 0; i < 12; i++) MoveMini(first, 1);
        check($"…and on to the right end ({string.Join(" ", _settings.Parts.Right.Select(p => p.Id))})", _settings.Parts.InRight.Contains(first) || _settings.Parts.Right[^1] == first);
        RemoveMini(first);
        check("removed", !_settings.Parts.All.Contains(first));
        var menu = new ContextMenu();
        FillMiniMenu(menu, _settings.Parts.Right[0], _sideMinis.First(m => m.Part == _settings.Parts.Right[0]).Kind, "ring");
        var items = menu.Items.OfType<MenuItem>().Select(i => i.Header as string).ToList();
        check($"its menu: {string.Join(" | ", items)}", items.Contains(L.T("Вид")) && items.Contains(L.T("Убрать")) && items.Contains(L.T("Правее")));

        // an outfit keeps them
        var outfit = OutfitNow("work");
        _settings.Parts = new MiniParts(); BuildMinis();
        check("none chosen: nothing beside the capsule", Mine().Count == 0 && !_sidesShown);
        Wear(outfit);
        check($"an outfit brings them back ({Mine().Count} + {_pillMinis.Count})", Mine().Count == 7 && _pillMinis.Count == 2);

        // the other islands: light, glass
        foreach (var theme in new[] { "sand", "liquid", "ocean" })
        {
            ApplyThemePreset(BuiltInThemes.First(t => t.Id == theme));
            await Task.Delay(900);
            SnapFolded(folder, "sides-" + theme);
        }
        ApplyThemePreset(BuiltInThemes.First(t => t.Id == "midnight"));

        // on a side of the screen: the capsule's own parts one under another, in their narrow looks; no circles
        var (edge, at) = (_settings.Attach, _settings.AttachAt);
        _settings.Attach = "left"; _settings.AttachAt = [40, 400]; ApplyDock(animate: false); ClampPosition();
        await Task.Delay(1500);
        var column = _pillMinis.Select(m => m.View).ToList();
        check($"on the left side: {string.Join(", ", column.Select(v => $"{v.Look} {At(v).Width:0}x{At(v).Height:0}"))}, no circles", Vertical && !_sidesShown && column.Count == 2 && column.All(v => v.Look is "num" or "icon" or "ring" && v.IsVisible && At(Island).Contains(At(v))) && At(column[1]).Top > At(column[0]).Bottom);
        using (var column1 = new System.Drawing.Bitmap(200, 700))
        {
            using (var g = System.Drawing.Graphics.FromImage(column1)) g.CopyFromScreen(0, 40, 0, 0, column1.Size);
            column1.Save(Path.Combine(folder, "sides-column.png"));
        }
        (_settings.Attach, _settings.AttachAt) = (edge, at); ApplyDock(animate: false); ClampPosition();
        await Task.Delay(1500);
        check($"back at the top: the circles too ({Mine().Count}), the looks as chosen", !Vertical && _sidesShown && _pillMinis[1].View.Look == "value");

        // ---- the editor
        OpenMiniEditor();
        await Task.Delay(1500);
        check("the editor is in Settings, the capsule as it stands with four pluses", _miniEditor is { IsVisible: true } && FindAll<Button>(_miniEditor).Count(b => b.Uid.StartsWith("plus:")) == 4);
        Snap(folder, "sides-editor");
        _settings.Parts = new MiniParts(); BuildMinis(); RenderMiniEditor();
        Button Of4(string uid) => FindAll<Button>(_miniEditor!).First(b => b.Uid == uid);
        await Task.Delay(300);
        Press(Of4("plus:right")); await Task.Delay(400);
        foreach (var g in MiniGroups)
        {
            _miniGroup = g; RenderMiniEditor(); await Task.Delay(350);
            if (g == MiniValues || g == MiniOwn) Snap(folder, "sides-editor-" + Array.IndexOf(MiniGroups, g));
        }
        _miniGroup = MiniValues; RenderMiniEditor(); await Task.Delay(200);
        Press(Of4("mini:cpu")); await Task.Delay(500);
        check("a part pressed in the list stands right of the capsule, its looks are open", _settings.Parts.Right is [{ Id: "cpu" }] && _miniChosen == _settings.Parts.Right[0] && FindAll<RadioButton>(_miniEditor!).Any(r => (string?)r.Tag == "graph"));
        FindAll<RadioButton>(_miniEditor!).First(r => (string?)r.Tag == "graph").IsChecked = true; await Task.Delay(500);
        Snap(folder, "sides-editor-chosen");
        check("another look for it", _settings.Parts.Right[0].Look == "graph" && Mine()[0].View.Look == "graph");
        for (int i = 0; i < 6; i++) { _miniChosen = null; _miniPlace = "right"; AddMini(P("mic")); }
        check($"no more than five on a side ({_settings.Parts.Right.Count}), its plus is gone", _settings.Parts.Right.Count == 5);
        _settings.Parts = new MiniParts(); _miniChosen = null; _miniPlace = ""; BuildMinis(); RenderMiniEditor();
        _demoMedia = null; UpdateMediaUi();
        _pinnedOpen = true;
    }

    /// <summary>The folded island with what is beside it, over a piece of a made-up desktop, three times as large.</summary>
    private void SnapFolded(string folder, string name)
    {
        double k = 2.5;
        var part = new Rect(0, 0, Root.ActualWidth, 110);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(k, k));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x5B, 0x7D, 0xC0), Color.FromRgb(0xC0, 0x7A, 0xB0), 15), null, part);
            dc.DrawRectangle(new VisualBrush(Root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = part, Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, part);
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap((int)(part.Width * k), (int)(part.Height * k), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        SavePicture(bmp, Path.Combine(folder, name + ".png"));
    }

    /// <summary>Programs' icons in circles: as big as the circle whatever their shape, on colours of the circles' own.</summary>
    private async Task OwnCirclesAsync(string folder, Action<string, bool> check)
    {
        static BitmapSource Icon(Action<DrawingContext> draw)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) draw(dc);
            var b = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            b.Freeze();
            return b;
        }
        static Brush B(string hex) => new SolidColorBrush(Theme.Parse(hex)!.Value);
        void Letter(DrawingContext dc, string s, double size, Brush b, Point mid) { var t = new FormattedText(s, Loc.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, 1); dc.DrawText(t, new Point(mid.X - t.Width / 2, mid.Y - t.Height / 2)); }
        (string Name, BitmapSource Picture, bool Solid)[] icons =
        [
            ("square", Icon(dc => { dc.DrawRoundedRectangle(B("#5865F2"), null, new Rect(0, 0, 64, 64), 14, 14); Letter(dc, "D", 40, Brushes.White, new(32, 32)); }), true),
            ("square with an empty margin", Icon(dc => { dc.DrawRoundedRectangle(B("#1DB954"), null, new Rect(9, 9, 46, 46), 8, 8); Letter(dc, "S", 32, Brushes.White, new(32, 32)); }), true),
            ("disc", Icon(dc => { dc.DrawEllipse(B("#2AABEE"), null, new Point(32, 32), 31, 31); Letter(dc, "T", 36, Brushes.White, new(32, 32)); }), true),
            ("a letter", Icon(dc => Letter(dc, "Б", 52, B("#FF9F0A"), new(32, 32))), false),
            ("a ribbon", Icon(dc => dc.DrawGeometry(B("#0A84FF"), null, Geometry.Parse("M 6,20 L 20,8 L 58,32 L 20,56 L 6,44 L 24,32 Z"))), false),
        ];
        foreach (var (name, picture, solid) in icons) check($"{name}: {IconArt.Of(picture)}", IconArt.Of(picture).Solid == solid);
        var rows = new StackPanel { Width = 520 };
        foreach (var (look, back) in new[] { ("icon", ""), ("fill", ""), ("fill", "icon"), ("fill", "#FFFFFF"), ("icon", "#BF5AF2") })
            foreach (double size in new[] { 32.0, 36.0 })
            {
                var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                foreach (var (_, picture, _) in icons)
                {
                    var v = new MiniView(look, size, true, Colors.White) { Back = back, Margin = new Thickness(6, 0, 6, 0) };
                    v.Show(new MiniView.Face("\uE7AC", "Program", Picture: picture));
                    row.Children.Add(v);
                }
                foreach (var part in new[] { "cpu", "mic", "date", "timer" })
                {
                    if (MakeMini(new MiniPart { Id = part, Back = back == "icon" ? "#30D158" : back }, size, alone: true) is not { } m) continue;
                    m.View.Margin = new Thickness(6, 0, 6, 0);
                    row.Children.Add(m.View);
                }
                rows.Children.Add(row);
            }
        ShowOnSheet(rows, new LinearGradientBrush(Color.FromRgb(0x3C, 0x55, 0x8E), Color.FromRgb(0x8A, 0x5A, 0x92), 20), Path.Combine(folder, "circles.png"));

        // how full the circle is: the share of its own pixels that are the icon's
        double Full(BitmapSource picture, string look)
        {
            var v = new MiniView(look, 36, true, Colors.White);
            v.Resources["SidePlate"] = Brushes.Black; v.Resources["GlassRim"] = Brushes.Black;
            v.Show(new MiniView.Face("", "", Picture: picture));
            v.Measure(new Size(36, 36)); v.Arrange(new Rect(0, 0, 36, 36)); v.UpdateLayout();
            var b = new RenderTargetBitmap(72, 72, 192, 192, PixelFormats.Pbgra32);
            b.Render(v);
            var px = new byte[72 * 72 * 4];
            b.CopyPixels(px, 72 * 4, 0);
            int all = 0, own = 0;
            for (int y = 0; y < 72; y++)
                for (int x = 0; x < 72; x++)
                    if ((x - 35.5) * (x - 35.5) + (y - 35.5) * (y - 35.5) < 34 * 34) { all++; int i = (y * 72 + x) * 4; if (px[i] + px[i + 1] + px[i + 2] > 60) own++; }
            return own / (double)all;
        }
        foreach (var (name, picture, solid) in icons)
            if (solid) check($"{name}: its icon covers {Full(picture, "fill") * 100:0} % of the circle (before {Full(picture, "icon") * 100:0} %)", Full(picture, "fill") > 0.98);

        // the colour chosen for an icon is the icon's, also of one with a colour of its own; and on a circle of its own colour an icon can still be seen
        Color[] IconColours(string id, string color, string back)
        {
            var v = MakeMini(new MiniPart { Id = id, Look = "icon", Color = color, Back = back }, 36, alone: true)!.View;
            v.Resources["SidePlate"] = Brushes.Black; v.Resources["GlassRim"] = Brushes.Black;
            v.Measure(new Size(36, 36)); v.Arrange(new Rect(0, 0, 36, 36)); v.UpdateLayout();
            var b = new RenderTargetBitmap(144, 144, 384, 384, PixelFormats.Pbgra32);
            b.Render(v);
            var px = new byte[144 * 144 * 4];
            b.CopyPixels(px, 144 * 4, 0);
            var found = new Dictionary<Color, int>();
            for (int y = 40; y < 104; y++)
                for (int x = 40; x < 104; x++) { int i = (y * 144 + x) * 4; var c = Color.FromRgb(px[i + 2], px[i + 1], px[i]); found[c] = found.GetValueOrDefault(c) + 1; }
            return [.. found.Where(f => f.Value > 25).OrderByDescending(f => f.Value).Select(f => f.Key)];
        }
        Color red = Theme.Parse("#FF453A")!.Value, sky = Theme.Parse("#64D2FF")!.Value;
        foreach (var id in new[] { "shutdown", "restart", "tab:TabFun", "play", "todo", "mic" })
        {
            Color[] usual = IconColours(id, "", ""), chosen = IconColours(id, "#64D2FF", ""), on = IconColours(id, "", "#FF453A"), both = IconColours(id, "#64D2FF", "#FF453A"), same = IconColours(id, "#FF453A", "#FF453A");
            check($"{id}: usual {string.Join(" ", usual.Take(2))}; sky chosen {string.Join(" ", chosen.Take(2))}; on red {string.Join(" ", on.Take(2))}; sky on red {string.Join(" ", both.Take(2))}; red on red {string.Join(" ", same.Take(2))}",
                (id == "play" || chosen.Contains(sky) && !usual.Contains(sky) && both.Contains(sky)) && on.Contains(red) && on.Length > 1 && same.Length > 1);
        }

        // a program put beside the capsule comes like that; its settings
        _settings.Parts = new MiniParts { Right = [new() { Id = OpenPart + "https://ya.ru" }, new() { Id = OpenPart + "https://github.com", Back = "#BF5AF2" }, new() { Id = "cpu", Look = "num" }] };
        BuildMinis();
        check("a site beside the capsule fills its circle by itself: " + string.Join(", ", _sideMinis.Select(m => m.View.Look)), _sideMinis.Count(m => m.View.Look == "fill") == 2);
        TabSettings.IsChecked = true;
        _pinnedOpen = true;
        Expand();
        await Task.Delay(900);
        ShowSettingsPageOf(IslandTopHost);
        _miniChosen = _settings.Parts.Right[0];
        RenderMiniEditor();
        await Task.Delay(700);
        var colours = Within(_miniEditor!).OfType<ColorChooser>().ToList();
        check($"it has a choice of the circle's colour ({colours.Count})", colours.Count == 1);
        Snap(folder, "circles-editor");
        var strip = _miniEditor!.Children[0];
        _settings.Parts.Right[0].Back = "#FF453A";
        MinisRepainted();
        check("a colour being chosen repaints the capsule above, and leaves the choice in place", _miniEditor.Children[0] != strip && Within(_miniEditor).OfType<ColorChooser>().First() == colours[0]
            && _sideMinis.Any(m => m.View.Back == "#FF453A"));
        _miniChosen = _settings.Parts.Right[2];
        RenderMiniEditor();
        await Task.Delay(600);
        Snap(folder, "circles-editor-number");
        _miniChosen = null;
        _settings.Parts = new MiniParts();
        BuildMinis();
        RenderMiniEditor();
    }

    private static void SavePicture(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    /// <summary>A made-up page of things as a picture (in no window: one is no larger than the screen).</summary>
    private void ShowOnSheet(FrameworkElement content, Brush under, string path)
    {
        var host = new Border { Background = under, Child = content, Padding = new Thickness(10) };
        host.Resources["SidePlate"] = FindResource("SidePlate");
        System.Windows.Documents.TextElement.SetFontFamily(host, FontFamily);
        host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        host.Arrange(new Rect(host.DesiredSize));
        host.UpdateLayout();
        double k = 1.6;
        var bmp = new RenderTargetBitmap((int)(host.DesiredSize.Width * k), (int)(host.DesiredSize.Height * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
        bmp.Render(host);
        SavePicture(bmp, path);
    }
}
#endif
