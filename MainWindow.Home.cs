using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: Home as a phone's home screen. Beside the blocks it always had (quick actions, music, weather, apps) it holds
/// widgets — the same ones as on the desktop: a note to write in, the to-do list, a timer, the calendar… — each in the
/// size the user gave it. Everything stands where it was put (<see cref="HomeBoard"/>). A click opens the tab a widget
/// is about, or the widget itself, larger, in Home's place. How Home is changed: MainWindow.HomeEdit.cs.
/// </summary>
public partial class MainWindow
{
    private sealed record HomeWidget(Border Tile, FrameworkElement View, Border Wash, Action Update, (int Cols, int Rows) Cells);

    /// <summary>What stands where on Home now.</summary>
    private HomeBoard _homeBoard = new();

    private readonly Dictionary<string, HomeWidget> _homeWidgets = [];
    private readonly DispatcherTimer _homeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly HashSet<string> _homeFailures = [];
    private int _homeTicks;
    /// <summary>The widget opened in Home's place, and what refreshes it.</summary>
    private (string Id, Action Update)? _homeOpen;

    private const string HomeKey = "homegrid";
    /// <summary>A tile of Home as it is named in the order: a widget is "w:notes", a block has its own name.</summary>
    private static string TileKey(string widget) => "w:" + widget;

    /// <summary>
    /// The widgets Home offers: the shapes that read well there (the first one is what it comes in), and what a click on it
    /// opens — a tab, "open" (the widget itself, larger) or nothing.
    /// </summary>
    private static readonly (string Id, string Shapes, string Opens)[] HomeKinds =
    [
        ("notes", "MSTL", "TabNotes"), ("todo", "MTLS", "open"), ("reminders", "MLT", "TabCalendar"), ("clipboard", "MLT", "TabClip"),
        ("calendar", "SM", "TabCalendar"), ("month", "MSL", "TabCalendar"), ("timer", "SM", "TabTimer"), ("stopwatch", "SM", "TabTimer"),
        ("games", "MSL", "TabFun"), ("gameshelf", "MSTL", "TabFun"), ("gameone", "MSTL", "TabFun"), ("manga", "MSL", "TabFun"), ("mangashelf", "MSTL", "TabFun"),
        ("usage", "MSL", "TabDay"), ("focus", "SM", ""), ("volume", "ST", ""), ("countdown", "SM", "open"),
        ("clock", "SM", "open"), ("worldclock", "MSL", "open"), ("weather", "MSL", "TabWeather"), ("sun", "SM", "TabWeather"), ("music", "MS", "TabMusic"), ("photos", "MSTL", "open"),
        ("control", "MSTL", "TabSystem"), ("sweep", "MST", "open"), ("power", "MS", ""), ("mixer", "ML", "TabSystem"), ("output", "MS", "TabSystem"), ("discord", "MS", "TabSystem"),
        ("privacy", "MS", "TabSystem"), ("devices", "MS", "TabSystem"), ("temps", "MS", "TabSystem"),
        ("system", "MSL", "TabSystem"), ("top", "ML", "TabSystem"), ("cpu", "SM", "TabSystem"), ("gpu", "SM", "TabSystem"), ("ram", "SM", "TabSystem"), ("disk", "SM", "TabSystem"),
        ("net", "SM", "TabSystem"), ("battery", "S", "TabSystem"), ("calc", "L", ""), ("water", "S", ""), ("breathe", "S", ""), ("moon", "S", ""), ("tree", "M", ""),
    ];

    /// <summary>Widgets drawn in white alone: on the light island they stand on a dark card.</summary>
    private static readonly HashSet<string> WhiteOnly = ["system", "focus", "volume", "breathe", "moon", "countdown", "sun"];

    private static (int Cols, int Rows) HomeCells(WidgetSize s) => s switch
    {
        WidgetSize.Small => (2, 2), WidgetSize.Medium => (4, 2), WidgetSize.Tall => (2, 4), WidgetSize.Wide => (6, 4), WidgetSize.Grand => (4, 6), _ => (4, 4),
    };

    private void InitHomeGrid()
    {
        SyncHomeColors();
        _homeTimer.Tick += (_, _) => Measure("home", TickHome);
        HomePage.IsVisibleChanged += (_, _) =>
        {
            if (HomePage.IsVisible) { FitHomeHeight(); TickHome(); _homeTimer.Start(); }
            else { _homeTimer.Stop(); if (_homeEditing) EditHome(false); CloseHomeWidget(); HomeScroll.ScrollTo(0, now: true); }
        };
        HomeScroll.Scrolled += PlaceHomeThumb;
        InitHomeEdit();
    }

    // ---------------------------------------------------------------- what stands where

    /// <summary>After BuildHome: what is shown, the widgets, and everything in the user's order.</summary>
    private void ArrangeHome()
    {
        bool actions = _settings.HomeActions && ActionsGrid.Children.Count > 0, music = _settings.HomeMusic, weather = _settings.HomeWeather;
        if (!actions && !music && !weather && !_settings.HomeApps && _settings.HomeWidgets.Count == 0 && _settings.HomeButtons.Count == 0) music = true;   // never leave Home empty
        ActionsGrid.Visibility = actions ? Visibility.Visible : Visibility.Collapsed;
        HomeMusic.Visibility = music ? Visibility.Visible : Visibility.Collapsed;
        HomeWeather.Visibility = weather ? Visibility.Visible : Visibility.Collapsed;
        HomeApps.Visibility = _settings.HomeApps ? Visibility.Visible : Visibility.Collapsed;

        var own = _settings.HomeWidgets.Keys.Where(id => HomeKinds.Any(k => k.Id == id)).Select(TileKey)
            .Concat(_settings.HomeButtons.Keys.Where(id => AllActions.Any(a => a.Id == id)).Select(ButtonKey)).Concat(_settings.HomeMinis.Keys.Select(MiniKey)).ToList();
        var order = HomeLayout.Order(_settings.TileOrder.GetValueOrDefault(HomeKey), _settings.TileOrder.GetValueOrDefault("home"), _settings.HomeWeatherFirst, own)
            .Where(k => k switch { "ActionsGrid" => actions, "HomeMusic" => music, "HomeWeather" => weather, "HomeApps" => _settings.HomeApps, _ => true });
        ShowBoard(HomeBoard.Of(order, KindOnHome, HomeCellsOf, _settings.HomePlaces, k => k is "HomeMusic" or "HomeWeather"));
        if (HomePage.IsVisible) TickHome();
        Remeasure();
    }

    /// <summary>What stands across Home as high as it needs to be, what comes there by itself, and the tiles.</summary>
    private static HomeBoard.Kind KindOnHome(string key) => key switch
    {
        "ActionsGrid" or "HomeApps" => HomeBoard.Kind.Across, "HomeMissed" or "ClaudePlanTile" => HomeBoard.Kind.Guest, _ => HomeBoard.Kind.Tile,
    };

    /// <summary>The size a tile comes in: the music and the weather share a row, a widget has its first shape.</summary>
    private (int Cols, int Rows) HomeCellsOf(string key) => key switch
    {
        "HomeMusic" => (5, 1), "HomeWeather" => (3, 1),
        _ when IsButton(key) => (_settings.HomeButtons.GetValueOrDefault(key[2..]) == "wide" ? 2 : 1, 1),
        _ when IsMini(key) => (1, 1),
        _ => HomeCells(HomeShape(key[2..], _settings.HomeWidgets.GetValueOrDefault(key[2..], ""))),
    };

    /// <summary>The board as it is to be seen: a tile with another size is made anew, one that is gone is taken away.</summary>
    private void ShowBoard(HomeBoard board)
    {
        _homeBoard = board;
        var cells = board.Bands.SelectMany(b => b.Tiles).ToDictionary(t => t.Key, t => (t.Cols, t.Rows));
        SyncTiles(_homeWidgets, TileKey, w => w.Tile, w => w.Cells, MakeHomeWidget);
        SyncTiles(_homeButtons, ButtonKey, b => b.Tile, b => b.Cells, MakeHomeButton);
        SyncTiles(_homeMinis, MiniKey, m => m.Tile, m => m.Cells, MakeHomeMini);
        HomeTiles.Board = board;

        void SyncTiles<T>(Dictionary<string, T> there, Func<string, string> key, Func<T, UIElement> tile, Func<T, (int, int)> size, Func<string, (int Cols, int Rows), T?> make) where T : class
        {
            string mark = key("");
            foreach (var (id, t) in there.ToList())
                if (!cells.TryGetValue(key(id), out var c) || c != size(t)) { HomeTiles.Children.Remove(tile(t)); there.Remove(id); }
            foreach (var (k, c) in cells)
                if (k.StartsWith(mark, StringComparison.Ordinal) && k[mark.Length..] is var id && !there.ContainsKey(id) && make(id, c) is { } made) { there[id] = made; HomeTiles.Children.Add(tile(made)); }
        }
    }

    /// <summary>Where everything stands now is kept. (Until something is moved nothing is: what is new finds its place by itself.)</summary>
    private void KeepHome()
    {
        _settings.TileOrder[HomeKey] = _homeBoard.Order();
        _settings.HomePlaces = _homeBoard.Places();
        foreach (var (key, at) in _settings.HomePlaces)
        {
            // for a version from before the free sizes: the shape nearest to it
            if (key.StartsWith("w:", StringComparison.Ordinal) && at.Length == 4 && _settings.HomeWidgets.ContainsKey(key[2..]))
                _settings.HomeWidgets[key[2..]] = HomeKinds.First(k => TileKey(k.Id) == key).Shapes.MinBy(s => HomeCells(FromLetter(s)) is var (c, r) ? Math.Abs(c - at[2]) + Math.Abs(r - at[3]) : 99).ToString();
        }
        _settings.Save();
    }

    private static WidgetSize HomeShape(string id, string letter)
    {
        string shapes = HomeKinds.First(k => k.Id == id).Shapes;
        return FromLetter(letter is { Length: 1 } && shapes.Contains(letter[0]) ? letter[0] : shapes[0]);
    }

    /// <summary>They lay themselves out for any room there is.</summary>
    private static readonly HashSet<string> FreeWidgets = ["power", .. FunShelves];

    /// <summary>
    /// The design a widget is drawn from in so much room, and how much smaller or larger. One that shows a single thing is drawn to
    /// fill the room; the others take the largest design whose words can still be read, and stretch: more rows, longer names.
    /// </summary>
    private static (WidgetSize Design, double Scale) HomeDesign(string id, double w, double h)
    {
        if (FreeWidgets.Contains(id)) return (w < HomeGrid.Across(3) + 1 ? WidgetSize.Small : WidgetSize.Medium, FunShelves.Contains(id) ? 1 : 0.79);
        bool one = ZoomWidgets.Contains(id);
        var ways = (one ? NativeSizes(id) : HomeKinds.First(k => k.Id == id).Shapes).Select(FromLetter)
            .Select(s => (Shape: s, Size: SizeOf(s))).Select(s => (s.Shape, K: Math.Min(w / s.Size.W, h / s.Size.H), Area: s.Size.W * s.Size.H)).ToList();
        if (one) { var best = ways.MaxBy(x => x.Area * x.K * x.K); return (best.Shape, best.K); }
        var easy = ways.Where(x => x.K >= 0.7).ToList();
        var most = easy.Count > 0 ? easy.MaxBy(x => x.Area) : ways.MaxBy(x => x.K);
        return (most.Shape, Math.Min(most.K, 0.95));
    }

    /// <summary>The room Home gives the widget being built, in the widget's own measure (null: as much as it was drawn for).</summary>
    private Size? _buildRoom;

    /// <summary>So many rows, each so high, are drawn for this design: more where Home gives it more height.</summary>
    private int MoreRows(int drawn, double each) => _buildRoom is { } room ? drawn + Math.Max(0, (int)Math.Floor((room.Height - SizeOf(_buildShape).H) / each + 0.25)) : drawn;

    /// <summary>A desktop widget in a tile of the island, as large as its cells, in the island's colours.</summary>
    private HomeWidget? MakeHomeWidget(string id, (int Cols, int Rows) cells)
    {
        double across = HomeGrid.Across(cells.Cols), down = HomeGrid.Down(cells.Rows);
        var (design, k) = HomeDesign(id, across, down);
        var (view, content, wash) = NewWidgetView();
        view.Width = across / k; view.Height = down / k;
        view.LayoutTransform = new ScaleTransform(k, k);
        view.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "WFg");
        if (ZoomWidgets.Contains(id))
        {
            // laid out as it was drawn, in the middle
            var (nw, nh) = SizeOf(design);
            var m = content.Margin;
            (content.Width, content.Height, content.Margin) = (nw - m.Left - m.Right, nh - m.Top - m.Bottom, new Thickness(0));
            content.HorizontalAlignment = HorizontalAlignment.Center; content.VerticalAlignment = VerticalAlignment.Center;
        }
        _buildSize = LayoutOf(design); _buildShape = design; _buildAccent = null;
        _buildRoom = ZoomWidgets.Contains(id) ? null : new Size(view.Width, view.Height);   // (one that is only made larger has the room it was drawn for)
        Action update;
        try { update = BuildWidget(id, content, wash); update(); }
        catch (Exception e) { Log.Write($"home widget {id}: {e}"); return null; }
        finally { _buildRoom = null; }

        // its colour layer reaches the tile's edge: cut to the tile's own corners
        var cut = new Grid { Children = { view } };
        cut.SizeChanged += (_, _) => RoundHomeWidget(cut);
        var tile = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(0), Child = cut, Uid = TileKey(id), Background = Brushes.Transparent };
        tile.SetResourceReference(Border.BackgroundProperty, "TileBg");
        PaintHomeWidget(id, tile, view, wash);
        if (HomeKinds.First(x => x.Id == id).Opens.Length > 0) tile.Cursor = Cursors.Hand;
        // a click on the tile itself: what a button, a row or a text field takes never gets here
        bool pressed = false;
        tile.MouseLeftButtonDown += (_, _) => pressed = true;
        tile.MouseLeave += (_, _) => pressed = false;
        tile.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed || _justDragged) return;
            pressed = false;
            e.Handled = true;
            OpenHomeWidget(id);
        };
        return new(tile, view, wash, update, cells);
    }

    private void PaintHomeWidget(string id, Border tile, FrameworkElement view, Border wash)
    {
        // a colour of its own (a sky, a cover's) thins out with the plate, and dims with it; on a light island it stays, its text is white
        var plates = Tiles;
        wash.Opacity = _settings.DarkTheme ? plates.Left * (1 + 0.5 * Math.Min(0, plates.Light) / 100) : 1;
        if (!WhiteOnly.Contains(id)) return;
        foreach (var key in new[] { "WFg", "WDim", "WFill", "WTrack" }) view.Resources.Remove(key);
        if (_settings.DarkTheme) { tile.SetResourceReference(Border.BackgroundProperty, "TileBg"); return; }
        LightText(view);
        tile.Background = new LinearGradientBrush(Color.FromRgb(0x3A, 0x3A, 0x40), Color.FromRgb(0x1E, 0x1E, 0x22), 90);
    }

    private void RoundHomeWidget(FrameworkElement cut)
    {
        double r = TryFindResource("TileRadius") is CornerRadius c ? Math.Max(0, c.TopLeft - 1) : 18;
        var shape = new RectangleGeometry(new Rect(cut.RenderSize), r, r);
        shape.Freeze();
        cut.Clip = shape;
    }

    /// <summary>The widgets' text and fills are the island's own (light or dark); a widget with a sky or a cover of its own keeps white.</summary>
    private void SyncHomeColors()
    {
        var app = Application.Current.Resources;
        foreach (var (theirs, ours) in new[] { ("WFg", "Fg"), ("WDim", "Fg2"), ("WFill", "ChipBg"), ("WTrack", "TrackBg") }) HomePage.Resources[theirs] = app[ours];
        foreach (var (id, w) in _homeWidgets)
        {
            if (w.Tile.Child is FrameworkElement cut) RoundHomeWidget(cut);
            PaintHomeWidget(id, w.Tile, w.View, w.Wash);
        }
    }

    // ---------------------------------------------------------------- every second while Home is seen

    private bool HomeWants(params string[] ids) => HomePage.IsVisible && _homeWidgets.Keys.Any(ids.Contains);

    private void TickHome()
    {
        if (!HomePage.IsVisible || Morphing && _homeTicks > 0) return;   // the next second's tick catches up
        _homeTicks++;
        Measure("home: buttons", RefreshActions);
        if (_homeWidgets.Count == 0 && _homeOpen == null) return;
        // what the desktop's own widgets don't measure already
        if (HomeWants("net", "system") && !_widgets.ContainsKey("net") && !_widgets.ContainsKey("system")) SampleNet();
        FeedPcWidgets();
        if ((HomeWants("cpu", "gpu", "ram", "system") || _homeWidgets.TryGetValue("net", out var net) && net.Cells != (2, 2)) && !_statsBusy && _homeTicks % 2 == 1 && !_widgets.Keys.Any(k => k is "cpu" or "gpu" or "ram" or "system"))
        {
            _statsBusy = true;
            _ = Task.Run(() => _stats.Sample()).ContinueWith(t => Dispatcher.BeginInvoke(() =>
            {
                _statsBusy = false;
                if (Failed(t)) { if (_homeFailures.Add("stats")) Log.Write("home stats: " + t.Exception?.GetBaseException()); return; }
                RecordSystem(t.Result, _sensors?.GpuTemp);
            }));
        }
        foreach (var (id, w) in _homeWidgets) UpdateHomeWidget(id, w.Update);
        if (_homeOpen is { } open) UpdateHomeWidget(open.Id, open.Update);
    }

    private void UpdateHomeWidget(string id, Action update)
    {
        long from = System.Diagnostics.Stopwatch.GetTimestamp();
        try { update(); }
        catch (Exception e) { if (_homeFailures.Add(id + e.GetType().Name)) Log.Write($"home widget {id}: {e}"); }
        SpentElsewhere("home: " + id, System.Diagnostics.Stopwatch.GetTimestamp() - from);
    }

    // ---------------------------------------------------------------- a widget opened

    private void OpenHomeWidget(string id)
    {
        string opens = HomeKinds.First(k => k.Id == id).Opens;
        if (opens == "") return;
        if (opens != "open")
        {
            var tab = Tabs.First(t => t.Name == opens);
            if (opens == "TabFun") (_settings.FunPart, _funView) = (id is "manga" or "mangashelf" ? "manga" : "games", "");   // its own half of the tab
            if (tab.Visibility == Visibility.Visible) { tab.IsChecked = true; return; }
        }
        var kind = WidgetKinds.First(k => k.Id == id);
        var (w, h) = ExpandedSize(kind);
        var (view, content, wash) = NewWidgetView();
        view.Width = w; view.Height = h;
        view.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "WFg");
        _buildSize = WidgetSize.Large; _buildShape = WidgetSize.Large; _buildAccent = null;
        Action update;
        try { update = BuildExpanded(id, content, wash); update(); }
        catch (Exception e) { Log.Write($"home widget {id} open: {e}"); return; }

        var back = new Button { Style = (Style)FindResource("GhostPill"), Content = "‹  " + L.T("Главная"), Padding = new Thickness(12, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
        back.Click += (_, _) => CloseHomeWidget();
        var name = new TextBlock { Text = kind.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var cut = new Grid { Children = { view } };
        cut.SizeChanged += (_, _) => RoundHomeWidget(cut);
        var tile = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(0), Child = cut, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        HomeBig.Children.Clear();
        HomeBig.Children.Add(new StackPanel { Children = { new Grid { Children = { back, name } }, tile } });
        HomeView.Visibility = Visibility.Collapsed;
        HomeBig.Visibility = Visibility.Visible;
        _homeOpen = (id, update);
        HomeBig.Opacity = 0;
        HomeBig.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 220)));
        Remeasure();
        Dispatcher.BeginInvoke(TickHome, DispatcherPriority.Loaded);   // once it has its size (a level, a chart)
    }

    private bool CloseHomeWidget()
    {
        if (_homeOpen == null) return false;
        _homeOpen = null;
        HomeBig.Children.Clear();
        HomeBig.Visibility = Visibility.Collapsed;
        HomeView.Visibility = Visibility.Visible;
        TickHome();
        Remeasure();
        return true;
    }

    // ---------------------------------------------------------------- its height

    /// <summary>How high a page may grow on this screen; past that it scrolls.</summary>
    private double PageRoom()
    {
        double screen = 1080;
        try { screen = System.Windows.Forms.Screen.FromHandle(_hwnd).WorkingArea.Height / Dpi / UiScale; } catch (Exception e) when (e is InvalidOperationException or ArgumentException) { }
        return Math.Clamp(screen - 66 - IslandTopMargin - 40, 300, 640);
    }

    /// <summary>Home may grow as high as the screen lets it; past that it scrolls.</summary>
    private void FitHomeHeight()
    {
        double bar = HomeEditBar.Visibility == Visibility.Visible ? HomeEditBar.ActualHeight + 8 : 0, limit = Math.Max(200, PageRoom() - bar);
        if (HomeScroll.Limit == limit) return;
        HomeScroll.Limit = limit;
        // while the page is put away nobody passes this on to it, and its size is asked for before it is seen
        for (DependencyObject? e = HomeScroll; e is UIElement u; e = e == HomePage ? null : VisualTreeHelper.GetParent(e)) u.InvalidateMeasure();
    }

    private void PlaceHomeThumb()
    {
        var (at, part) = HomeScroll.Thumb;
        double view = HomeScroll.ActualHeight;
        HomeThumb.Visibility = part < 0.999 && view > 0 ? Visibility.Visible : Visibility.Collapsed;
        HomeThumb.Height = Math.Max(24, view * part - 8);
        Canvas.SetTop(HomeThumb, 4 + (view - 8 - HomeThumb.Height) * (part < 0.999 ? at / (1 - part) : 0));
    }

    // ---------------------------------------------------------------- the button "New note"

    private void NewNoteFromHome()
    {
        OpenTab(TabNotes);
        RenderNotes();
        Dispatcher.BeginInvoke(() => { _noteNew!.Box.Focus(); Keyboard.Focus(_noteNew.Box); }, DispatcherPriority.Input);
    }
}
