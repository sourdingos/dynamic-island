using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "Apps" row at the bottom of Home: drop programs, shortcuts, files or folders onto it, click to open.
/// Icons grow with a spring under the cursor; a dot shows which apps are running.
/// </summary>
public partial class MainWindow
{
    private readonly Dictionary<string, (Border Dot, string? Exe)> _appDots = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _appsTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private const double AppIcon = 38;

    private void InitApps()
    {
        _appsTimer.Tick += (_, _) => Measure("apps", UpdateRunningApps);
        HomePage.IsVisibleChanged += (_, _) => { if (HomePage.IsVisible) { UpdateRunningApps(); _appsTimer.Start(); } else _appsTimer.Stop(); };
        BuildApps();
        // Store apps get their names once the index has loaded
        _ = _apps.EnsureLoadedAsync().ContinueWith(_ => Dispatcher.InvokeAsync(BuildApps));
    }

    /// <summary>Those of the row that are on this computer.</summary>
    private IEnumerable<string> DockHere => _settings.DockApps.Where(p => AppIndex.IsStoreApp(p) || SiteLinks.IsSite(p) || File.Exists(p) || Directory.Exists(p));

    private void BuildApps()
    {
        AppsRow.Children.Clear();
        _appDots.Clear();
        // (own) what isn't on this computer (now) isn't shown, but not forgotten either: it may be installed yet, on a computer the profile was taken to
        foreach (var path in DockHere) AppsRow.Children.Add(MakeAppItem(path));
        AppsRow.Children.Add(MakePlusButton());
        if (!DockHere.Any())
        {
            var hint = new TextBlock
            {
                Text = L.T("Добавьте сюда приложения и сайты кнопкой «+»"),
                Style = (Style)FindResource("Muted"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 8),
            };
            AppsRow.Children.Add(hint);
        }
        UpdateRunningApps();
        RefitIsland();
    }

    /// <summary>The open island grows or shrinks to fit the Home page after its content changed.</summary>
    private void RefitIsland()
    {
        if (_mode != Mode.Expanded) return;
        Dispatcher.BeginInvoke(() => { if (_mode == Mode.Expanded) MorphTo(TargetSize(Mode.Expanded)); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private Views.GooMenu? _goo;

    /// <summary>
    /// The "+" at the end of the row: a goo menu (Find, File, Folder, Downloads) that pours out bubbles and then
    /// says what was added. One for good: the row is rebuilt whenever an app is added, the menu just moves along.
    /// </summary>
    private FrameworkElement MakePlusButton()
    {
        if (_goo != null) return _goo;
        _goo = new Views.GooMenu(AppIcon,
        [
            ("\uE721", L.T("Найти")),
            ("\uE8A5", L.T("Файл")),
            ("\uE8B7", L.T("Папка")),
            ("\uE896", L.T("Загрузки")),
        ])
        { Margin = new Thickness(6, 2, 6, 8), VerticalAlignment = VerticalAlignment.Top, Bounds = HomePage };
        AutomationProperties.SetName(_goo, L.T("Добавить приложение"));
        _goo.Picked += async i =>
        {
            switch (i)
            {
                case 0: await ToggleAppSearch(true); break;
                case 1: if (PickPath(folder: false, L.T("Добавить файл или программу"), L.T("Все файлы") + "|*.*") is { } file) AddAndSay(file); break;
                case 2: if (PickPath(folder: true, L.T("Добавить папку")) is { } folder) AddAndSay(folder); break;
                case 3: AddAndSay(DownloadWatcher.DownloadsFolder()); break;
            }
        };
        return _goo;
    }

    /// <summary>Adds a file or folder to the row, and the "+" says so (or that it was there already).</summary>
    private void AddAndSay(string path)
    {
        bool had = _settings.DockApps.Contains(path, StringComparer.OrdinalIgnoreCase);
        AddApps([path]);
        var name = Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
        _goo?.Toast(had ? "\uE946" : "\uE73E", had ? L.F("Уже есть: {0}", name) : L.F("Добавлено: {0}", name));
    }

    // ------------------------------------------------------------------ search by name

    private async Task ToggleAppSearch(bool open)
    {
        AppSearchPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _pinnedOpen = open;   // don't fold away while typing
        AppSearchResults.Children.Clear();
        AppSearchBox.Text = "";
        RefitIsland();
        if (!open) return;
        Activate();
        AppSearchBox.Focus();
        Keyboard.Focus(AppSearchBox);
        await _apps.EnsureLoadedAsync();
        ShowAppResults("");
    }

    private void AppSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        AppSearchPlaceholder.Visibility = AppSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowAppResults(AppSearchBox.Text);
    }

    private async void AppSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; await ToggleAppSearch(false); }
        else if (e.Key == Key.Enter && AppSearchResults.Children.Count > 0 && AppSearchResults.Children[0] is Button first)
        {
            e.Handled = true;
            first.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
    }

    private void ShowAppResults(string q)
    {
        AppSearchResults.Children.Clear();
        // an address typed instead of a name: the site itself is offered first
        var site = SiteLinks.AddressFrom(q);
        if (site != null)
        {
            var b = new Button { Style = (Style)FindResource("AccentPill"), Content = L.F("Сайт: {0}", SiteLinks.NameOf(site)), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 6) };
            b.Click += async (_, _) => { AddApps([site]); await ToggleAppSearch(false); };
            AppSearchResults.Children.Add(b);
        }
        var found = _apps.Search(q, 12)
            .Where(a => !_settings.DockApps.Contains(a.Path, StringComparer.OrdinalIgnoreCase))
            .Take(8).ToList();
        if (q.Trim().Length > 0 && found.Count == 0 && site == null)
        {
            AppSearchResults.Children.Add(new TextBlock { Text = L.T("Ничего не найдено"), Style = (Style)FindResource("Muted"), Margin = new Thickness(4, 2, 0, 0) });
            RefitIsland();
            return;
        }
        foreach (var app in found)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = _apps.Icon(app.Path);
            if (icon != null) content.Children.Add(new Image { Source = icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 8, 0) });
            content.Children.Add(new TextBlock { Text = app.Name, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis });
            var b = new Button { Style = (Style)FindResource("GhostPill"), Content = content, Padding = new Thickness(10, 6, 12, 6), Margin = new Thickness(0, 0, 6, 6) };
            var path = app.Path;
            b.Click += async (_, _) =>
            {
                AddApps([path]);
                await ToggleAppSearch(false);
            };
            AppSearchResults.Children.Add(b);
        }
        RefitIsland();
    }

    /// <summary>Any program, file or folder on disk — not only what the Start menu knows.</summary>
    private async void AppAddFile_Click(object sender, RoutedEventArgs e)
    {
        if (PickPath(folder: false, L.T("Добавить файл или программу"), L.T("Все файлы") + "|*.*") is not { } path) return;
        AddApps([path]);
        await ToggleAppSearch(false);
    }

    private async void AppAddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (PickPath(folder: true, L.T("Добавить папку")) is not { } path) return;
        AddApps([path]);
        await ToggleAppSearch(false);
    }

    private bool OverApps(DragEventArgs e)
    {
        if (!HomeApps.IsVisible) return false;
        var p = e.GetPosition(HomeApps);
        return p.X >= 0 && p.Y >= 0 && p.X <= HomeApps.ActualWidth && p.Y <= HomeApps.ActualHeight;
    }

    private void AddApps(IEnumerable<string> files)
    {
        int added = 0;
        foreach (var f in files)
            if (!_settings.DockApps.Contains(f, StringComparer.OrdinalIgnoreCase)) { _settings.DockApps.Add(f); added++; }
        _settings.Save();
        BuildApps();
        if (added > 0) Kick(2);
    }

    private FrameworkElement MakeAppItem(string path)
    {
        bool site = SiteLinks.IsSite(path);
        var name = site ? SiteLinks.NameOf(path) : AppIndex.IsStoreApp(path)
            ? _apps.NameOf(path) ?? "App"
            : Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
        FrameworkElement img = site ? SiteTile(path) : new Image { Width = AppIcon, Height = AppIcon, Source = ShellIcons.Get(path, 96) ?? SmallAppIcon(path) };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        var scale = new ScaleTransform(1, 1);
        var lift = new TranslateTransform();
        img.RenderTransformOrigin = new Point(0.5, 0.9);
        img.RenderTransform = new TransformGroup { Children = { scale, lift } };

        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 4, 0, 0), Opacity = 0 };
        dot.SetResourceReference(Border.BackgroundProperty, "Fg");
        var stack = new StackPanel { Width = 50 };
        stack.Children.Add(img);
        stack.Children.Add(dot);
        var cell = new Border { Background = Brushes.Transparent, Child = stack, Cursor = Cursors.Hand, ToolTip = name, Padding = new Thickness(0, 2, 0, 0) };

        void Spring(double s, double y)
        {
            if (Services.Motion.Reduced) { StandStill(scale); lift.BeginAnimation(TranslateTransform.YProperty, null); return; }
            var ease = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut };
            var d = TimeSpan.FromMilliseconds(260);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(s, d) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(s, d) { EasingFunction = ease });
            lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, d) { EasingFunction = ease });
        }
        cell.MouseEnter += (_, _) => Spring(1.22, -3);
        cell.MouseLeave += (_, _) => Spring(1, 0);
        cell.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Spring(0.86, 0);
            Dispatcher.InvokeAsync(async () => { await Task.Delay(120); Spring(1.22, -3); });
            Launch();
        };
        void Launch() { if (site) SafeShell.OpenUrl(path); else AppIndex.Launch(path); }

        var menu = new ContextMenu();
        var open = new MenuItem { Header = L.T("Открыть") };
        open.Click += (_, _) => Launch();
        var folder = new MenuItem { Header = L.T("Показать в папке") };
        folder.Click += (_, _) => SafeShell.ShowInFolder(path);
        var remove = new MenuItem { Header = L.T("Убрать из приложений") };
        remove.Click += (_, _) =>
        {
            _settings.DockApps.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
            _settings.Save();
            BuildApps();
        };
        menu.Items.Add(open);
        if (!AppIndex.IsStoreApp(path) && !site) menu.Items.Add(folder);
        menu.Items.Add(new Separator());
        menu.Items.Add(remove);
        cell.ContextMenu = menu;

        _appDots[path] = (dot, TargetExe(path));
        return cell;
    }

    /// <summary>A site among the programs: its letter on its colour (its own icon would have to be downloaded).</summary>
    private static FrameworkElement SiteTile(string url)
    {
        var (letter, top, bottom) = SiteLinks.Badge(url);
        var fill = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);
        fill.Freeze();
        return new Border
        {
            Width = AppIcon - 2, Height = AppIcon - 2, Margin = new Thickness(1), CornerRadius = new CornerRadius(10), Background = fill,
            Child = new TextBlock { Text = letter, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) },
        };
    }

    private static ImageSource? SmallAppIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return null;
            var s = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            s.Freeze();
            return s;
        }
        catch { return null; }
    }

    /// <summary>The program behind a shortcut, to tell whether it is running.</summary>
    private static string? TargetExe(string path)
    {
        try
        {
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return Path.GetFileNameWithoutExtension(path);
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            dynamic shell = Activator.CreateInstance(shellType)!;
            var target = (string)shell.CreateShortcut(path).TargetPath;
            return target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(target) : null;
        }
        catch { return null; }
    }

    private bool _appsBusy;

    /// <summary>Which of them run: asked aside, a few hundred processes take their time.</summary>
    private void UpdateRunningApps()
    {
        if (_appDots.Count == 0 || _appsBusy) return;
        _appsBusy = true;
        _ = Task.Run(() =>
        {
            Process[] all = [];
            try
            {
                all = Process.GetProcesses();
                return all.Select(p => p.ProcessName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
            catch { return null; }   // Windows couldn't list the processes this time: the dots stay as they are
            finally { foreach (var p in all) p.Dispose(); }
        }).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            _appsBusy = false;
            if (!Failed(t) && t.Result is { } running) ShowRunningApps(running);
        }));
    }

    private void ShowRunningApps(HashSet<string> running)
    {
        foreach (var (dot, exe) in _appDots.Values)
        {
            double to = exe != null && running.Contains(exe) ? 0.8 : 0;
            if (Math.Abs(dot.Opacity - to) > 0.01) dot.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(300)));
        }
    }
}
