using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: the program in front. While it is a game, or one of the user's list, the island's shortcuts are given back to Windows: the keys go
/// to the game, and nothing of the island's opens over it; they are taken again as it goes. And the settings of that, and of «Очистка фона».
/// </summary>
public partial class MainWindow
{
    /// <summary>The program worked in last, never this one: it stays known while the island itself is in front.</summary>
    private (uint Pid, string Path) _front;
    private bool _keysQuiet;
    /// <summary>In front of what they keep quiet now, for the settings.</summary>
    private string _keysQuietFor = "";
#if DEBUG
    /// <summary>Tests: this program is in front.</summary>
    private ForegroundApp.App? _frontTold;
#endif

    /// <summary>Every second (from SlowTick).</summary>
    private void WatchFront()
    {
        var app = ForegroundApp.Current();
        uint pid = 0;
        if (app != null) Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
#if DEBUG
        if (_frontTold is { } told) app = told;
#endif
        if (app != null) _front = (pid, app.Path);
        bool quiet = app != null && KeysQuietIn(app);
        if (quiet) _keysQuietFor = app!.Name;
        if (quiet == _keysQuiet) return;
        _keysQuiet = quiet;
        Log.Write("shortcuts: " + (quiet ? "off for the program in front" : "on again"));
        UnregisterHotkeys();
        RegisterHotkeys();
    }

    private bool KeysQuietIn(ForegroundApp.App app) =>
        AppList.Contains(_settings.KeysOffIn, app.Key, app.Path)
        || _settings.KeysOffInGames && (Games.ByProgram(app.Path) is { Ignored: false } || _settings.TrackGames && CountsGames && GameOf(app.Path) is { Ignored: false } || _fullscreenFront && FpsMeter.CountsAsGame(app.Key, app.Path, false, []));

    /// <summary>Settings → Actions → Keys: when they keep quiet.</summary>
    private void BuildQuietKeys()
    {
        var now = SettingsHint("");
        void Tell()
        {
            bool any = _settings.KeysOffInGames || _settings.KeysOffIn.Count > 0;
            now.Text = !any ? L.T("Сейчас сочетания острова работают поверх любой программы.")
                : _keysQuietFor.Length > 0 ? L.F("Последний раз молчали перед «{0}».", _keysQuietFor) : L.T("Как только такая программа окажется впереди, клавиши достанутся ей; уйдёт — сочетания острова вернутся сами.");
        }
        var list = AppsEditor(L.T("Например, фоторедактор или удалённый рабочий стол, где эти сочетания нужны самой программе"), L.T("Перед какой программой отключать клавиши"),
            L.T("Перед программами из какой папки отключать клавиши"), () => _settings.KeysOffIn, Tell);
        foreach (var row in new UIElement[]
        {
            new TextBlock { Text = L.T("Не мешать другим программам"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 8) },
            SettingsSwitch(L.T("Отключать горячие клавиши острова в играх"), () => _settings.KeysOffInGames, v => { _settings.KeysOffInGames = v; Tell(); }),
            SettingsHint(L.T("Игрой считается то, что есть во вкладке «Развлечения», и любая программа на весь экран, кроме браузеров и Проводника.")),
            SettingsSwitch(L.T("Снимок экрана и запись оставить (Ctrl+Alt+S, Ctrl+Alt+R)"), () => _settings.KeysOffButShots, v => _settings.KeysOffButShots = v),
            new TextBlock { Text = L.T("И в этих программах:"), FontSize = 13, Margin = new Thickness(0, 4, 0, 6) },
            list, now,
        }) KeysQuietHost.Children.Add(row);
        now.IsVisibleChanged += (_, _) => { if (now.IsVisible) Tell(); };
        Tell();
    }

    /// <summary>A list of programs made by hand: what is on it (a click takes it off), one that runs now or its name typed, any program or folder on the disk.</summary>
    private StackPanel AppsEditor(string empty, string askProgram, string askFolder, Func<List<string>> list, Action? changed = null)
    {
        var chips = new WrapPanel();
        var none = SettingsHint(empty);
        none.Margin = new Thickness(0, 0, 0, 6);
        var picker = new ComboBox { Style = (Style)FindResource("SoftCombo"), ToolTip = L.T("Программы, запущенные сейчас") };
        Button Do(string text, Thickness margin, Action click, string? tip = null)
        {
            var b = new Button { Style = (Style)FindResource("GhostPill"), Content = text, Padding = new Thickness(12, 5.5, 12, 5.5), Margin = margin, ToolTip = tip };
            b.Click += (_, _) => click();
            return b;
        }
        void Show() => BuildAppChips(chips, none, list(), Changed);
        void Changed() { Show(); changed?.Invoke(); }
        var add = Do(L.T("Добавить"), new Thickness(8, 0, 0, 0), () => AddAppFrom(picker, list(), Changed));
        DockPanel.SetDock(add, Dock.Right);
        var disk = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10),
            Children =
            {
                new TextBlock { Text = L.T("Или выберите на диске:"), Style = (Style)FindResource("Muted"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) },
                Do(L.T("Программа…"), new Thickness(0, 0, 6, 0), () => { if (PickPath(folder: false, askProgram, ProgramFilter) is { } path) AddApp(path, list(), Changed); }, L.T("Любой .exe — даже если программа сейчас не запущена")),
                Do(L.T("Папка…"), default, () => { if (PickPath(folder: true, askFolder) is { } path) AddApp(path, list(), Changed); }, L.T("Всё, что запускается из этой папки (например, папка с игрой)")),
            },
        };
        var all = new StackPanel { Children = { chips, none, new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { add, picker } }, disk } };
        all.IsVisibleChanged += async (_, _) =>
        {
            if (!all.IsVisible) return;
            Show();
            if (Settings.ReadOnly) return;
            try
            {
                // what runs now, out of sight too
                var names = await Task.Run(() => SweepScan.Look(new Sweep.Rules { Self = Environment.ProcessId }).Where(p => !p.Folders).Select(p => p.Exe).Distinct().OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList());
                if (picker.IsDropDownOpen) return;
                picker.Items.Clear();
                foreach (var n in names) picker.Items.Add(n);
            }
            catch (Exception ex) { Log.Error("programs that run", ex); }
        };
        Show();
        return all;
    }

    // ================================================================ «Очистка фона»

    private OwnKey? _sweepKey;
    private OwnKey SweepKey => _sweepKey ??= new()
    {
        Id = 12, Name = L.T("Очищать фон клавишами"), Get = () => _settings.SweepHotkey, Set = v => _settings.SweepHotkey = v,
        Hint = () => _settings.SweepHotkey.Length == 0 ? L.T("Нажмите, затем нажмите сами клавиши: Ctrl+Alt+Z, F8, Pause — любые.")
            : _settings.SweepAsk ? L.T("Открывает список того, что закроется.") : L.T("Закрывает сразу, без списка."),
    };

    private Border SweepTile()
    {
        TextBlock Name(string text) => new() { Text = text, FontSize = 13, Margin = new Thickness(0, 6, 0, 6) };
        var only = new StackPanel { Children = { Name(L.T("Закрывать только эти")), AppsEditor(L.T("Пока ничего не выбрано: очистка ничего не закроет"), L.T("Какую программу закрывать"), L.T("Программы из какой папки закрывать"), () => _settings.SweepOnly, SweepRulesChanged) } };
        var keeps = new StackPanel();
        foreach (var (_, about, get, set) in SweepKeeps) keeps.Children.Add(SettingsSwitch(about, get, v => { set(v); SweepRulesChanged(); }));
        void Sync() { only.Visibility = SweepOnlyThese ? Visibility.Visible : Visibility.Collapsed; keeps.Visibility = SweepOnlyThese ? Visibility.Collapsed : Visibility.Visible; Remeasure(); }
        var mode = SettingsChoice(L.T("Закрывать"), "SweepMode", SweepModes, () => _settings.SweepMode, v => { _settings.SweepMode = v; Sync(); SweepRulesChanged(); });
        var look = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Открыть список"), Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
        look.Click += (_, _) => OpenHomePart("sweep");
        var start = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Автозагрузка Windows…"), Padding = new Thickness(12, 7, 12, 7), ToolTip = L.T("Что запускается вместе с Windows. Выключенное там больше не придётся закрывать") };
        start.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose(); } catch (Exception ex) { Log.Write("startup apps: " + ex.Message); } };
        var tile = SettingsTile(L.T("ОЧИСТКА ФОНА"),
            SettingsHint(L.T("Закрывает программы и всё, что работает в фоне, одной кнопкой: перед игрой или когда компьютер тормозит. «Только фон» оставляет открытые окна и вкладки браузера. Сама Windows, её службы, антивирус и игры не закрываются никогда; то, что запущено от администратора, тоже остаётся.")),
            new WrapPanel { Margin = new Thickness(0, 0, 0, 12), Children = { look, start } },
            mode, only, keeps,
            Name(L.T("Никогда не закрывать")),
            AppsEditor(L.T("Исключений нет. Добавить можно и прямо в списке: замочек справа от программы"), L.T("Какую программу не закрывать"), L.T("Программы из какой папки не закрывать"), () => _settings.SweepNever, SweepRulesChanged),
            SettingsSwitch(L.T("Сначала показывать список"), () => _settings.SweepAsk, v => _settings.SweepAsk = v),
            SettingsHint(L.T("Выключено: кнопка, кружок и клавиша закрывают сразу. Вернуть закрытое можно в любом случае, пока остров работает: кнопка «Вернуть закрытое».")),
            SettingsSwitch(L.T("Закрывать силой то, что спрашивает о сохранении"), () => _settings.SweepForce, v => _settings.SweepForce = v),
            SettingsHint(L.T("Внимание: всё несохранённое пропадёт. Выключено: такая программа останется открытой, остров скажет, какая ждёт ответа. Браузеры закрываются как при выключении компьютера: окна и вкладки они помнят, а недописанное на страницах может пропасть.")),
            SettingsSwitch(L.T("Выгружать из памяти то, что осталось"), () => _settings.SweepUnload, v => _settings.SweepUnload = v),
            SettingsHint(L.T("Оставшиеся программы отдают память, с которой сейчас не работают. Помогает, когда памяти мало; первые секунды после возврата к ним они отвечают медленнее.")),
            SettingsSwitch(L.T("Очищать само, когда запускается игра"), () => _settings.SweepWithGame, v => _settings.SweepWithGame = v),
            SettingsHint(L.T("Закрывается то, что работает в фоне, и браузеры. Другие открытые окна остаются: вопрос о несохранённом выскочил бы поверх игры.")),
            SettingsSwitch(L.T("Возвращать закрытое, когда игра закончится"), () => _settings.SweepBackAfter, v => _settings.SweepBackAfter = v),
            KeyRow(SweepKey));
        tile.IsVisibleChanged += (_, _) => { if (tile.IsVisible) Sync(); };
        only.Visibility = SweepOnlyThese ? Visibility.Visible : Visibility.Collapsed;
        keeps.Visibility = SweepOnlyThese ? Visibility.Collapsed : Visibility.Visible;
        return tile;
    }
}
