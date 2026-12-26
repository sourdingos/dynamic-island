using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>Home tab: quick actions (screenshots, OCR, QR, colour picker, clean text, recording, command).</summary>
public partial class MainWindow
{
    // colour of each action's icon chip (iOS Control Centre style)
    private static readonly Dictionary<string, (string Top, string Bottom)> ActionColors = new()
    {
        ["region"] = ("#3A9BFF", "#0A6CE0"), ["full"] = ("#7B79F7", "#4B49C9"), ["ocr"] = ("#FFB340", "#F08A00"),
        ["qr"] = ("#4AE06F", "#22B348"), ["picker"] = ("#FF5C7F", "#E0264F"), ["cleantext"] = ("#6FDBFF", "#2BA6D6"),
        ["record"] = ("#FF6B61", "#E0352B"), ["command"] = ("#A0A0A8", "#6C6C74"),
        ["dnd"] = ("#8E8CF8", "#5E5CE6"), ["mic"] = ("#FF9F6B", "#F0702E"), ["sound"] = ("#5AC8FA", "#2BA6D6"), ["output"] = ("#6FDBFF", "#2BA6D6"),
        ["theme"] = ("#FFD60A", "#E0B400"), ["lock"] = ("#A0A0A8", "#6C6C74"), ["note"] = ("#FFD60A", "#E0B400"), ["remind"] = ("#FF9F6B", "#F0702E"), ["timer5"] = ("#FFB340", "#F08A00"), ["find"] = ("#3A9BFF", "#0A6CE0"),
        ["sleep"] = ("#8E8CF8", "#5E5CE6"), ["restart"] = ("#FFB340", "#F08A00"), ["shutdown"] = ("#FF6B61", "#E0352B"), ["signout"] = ("#5AC8FA", "#2BA6D6"),
        ["sweep"] = ("#4AE3C4", "#1FAE90"),
    };

    private static Brush ChipBrush(string id)
    {
        var (top, bottom) = ActionColors.GetValueOrDefault(id, ("#3A9BFF", "#0A6CE0"));
        var b = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);
        b.Freeze();
        return b;
    }

    public static readonly (string Id, string Glyph, string Label)[] AllActions =
    [
        ("region", "", L.T("Область")),
        ("full", "", L.T("Весь экран")),
        ("ocr", "", L.T("Текст с экрана")),
        ("qr", "", L.T("QR-код")),
        ("picker", "", L.T("Пипетка")),
        ("cleantext", "", L.T("Чистый текст")),
        ("record", "", L.T("Запись экрана")),
        ("command", "", L.T("Команда")),
        // (own) switches and shortcuts from the other tabs
        ("dnd", "\uE708", L.T("Не беспокоить")),
        ("mic", "\uE720", L.T("Микрофон")),
        ("sound", "\uE767", L.T("Звук")),
        ("output", "\uE7F6", L.T("Вывод звука")),
        ("theme", "\uE793", L.T("Тема")),
        ("lock", "\uE72E", L.T("Блокировка")),
        ("note", "\uE70B", L.T("Новая заметка")),
        ("remind", "\uEA8F", L.T("Напоминание")),
        ("timer5", "\uE916", L.T("Таймер 5 минут")),
        ("find", "\uE721", L.T("Поиск")),
        ("sleep", "\uE708", L.T("Сон")),
        ("restart", "\uE777", L.T("Перезагрузка")),
        ("shutdown", "\uE7E8", L.T("Выключение")),
        ("signout", "\uF3B1", L.T("Выйти из системы")),
        ("sweep", SweepGlyph, L.T("Очистка фона")),
    ];

    /// <summary>What can be done with the computer itself. Done at once: Windows asks by itself if something isn't saved.</summary>
    private static readonly string[] PowerActions = ["lock", "sleep", "restart", "shutdown", "signout"];

    private readonly ScreenRecording _recording = new();
    private bool _busy;

    private void InitHome()
    {
        InitHomeGrid();
        BuildHome();
        InitTileReorder();
    }

    // three big ones get a wide tile, the rest are round buttons - like Control Centre
    private static readonly HashSet<string> WideActions = ["region", "full", "ocr"];

    private static Brush TintBrush(string hex, byte alpha = 0x2E)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static Brush TintText(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private void BuildHome()
    {
        ActionsGrid.Children.Clear();
        // in the order the user put them (Settings or Ctrl + drag on Home)
        var chosen = _settings.Actions.Select(id => AllActions.FirstOrDefault(a => a.Id == id)).Where(a => a.Id != null).Distinct().ToList();
        var wide = chosen.Where(a => IsWideAction(a.Id)).ToList();
        var round = chosen.Where(a => !IsWideAction(a.Id)).ToList();
        double wideWidth = wide.Count == 0 ? 0 : Math.Floor((568 - 8.0 * wide.Count) / wide.Count);
        // up to seven in a row; more of them stand in even rows
        int inRow = round.Count <= 7 ? Math.Max(5, round.Count) : (int)Math.Ceiling(round.Count / Math.Ceiling(round.Count / 7.0));
        double roundWidth = round.Count == 0 ? 0 : Math.Floor(Math.Min(113, 566.0 / inRow));

        foreach (var (id, _, _) in wide.Concat(round))
        {
            var b = new Button { Style = (Style)FindResource(IsWideAction(id) ? "WideAction" : "RoundAction"), Width = IsWideAction(id) ? wideWidth : roundWidth, Uid = id };
            PaintAction(b);
            b.Click += (_, _) => _ = RunAction(id);
            ActionsGrid.Children.Add(b);
        }
        ArrangeHome();
    }

    /// <summary>A button as it is now: recording, muted and the like are filled with colour.</summary>
    private void PaintAction(Button b)
    {
        string id = b.Uid;
        var (glyph, label, on) = ActionFace(id);
        b.DataContext = on;
        b.Tag = glyph;
        b.Content = label;
        if (IsWideAction(id)) { b.Background = ChipBrush(id); return; }
        // round: coloured line icon on a quiet circle; one that is on fills it (recording and what is switched off: red)
        var (top, bottom) = ActionColors.GetValueOrDefault(id, ("#3A9BFF", "#0A6CE0"));
        b.Foreground = on ? Brushes.White : TintText(top);
        b.Background = on ? TintBrush(id == "dnd" ? bottom : "#FF453A", 0xFF) : TintBrush(top, 0x22);
    }

    private bool IsWideAction(string id) => !_settings.ActionsRound && WideActions.Contains(id);

    /// <summary>The icon and the name of an action as it is now, and whether it is on.</summary>
    private (string Glyph, string Label, bool On) ActionFace(string id)
    {
        var (_, glyph, label) = AllActions.First(a => a.Id == id);
        bool on = ActionOn(id);
        return (id switch { "record" when on => "\uE71A", "mic" when on => "\uEC54", "sound" when on => "\uE74F", _ => glyph },
                id switch { "record" when on => L.T("Стоп"), "mic" when on => L.T("Выключен"), "sound" when on => L.T("Без звука"), _ => label }, on);
    }

    /// <summary>Is what this button switches on now? (For the microphone and the sound: are they off.)</summary>
    private bool ActionOn(string id) => id switch
    {
        "record" => _recording.IsRecording,
        "dnd" => FocusMode.IsOn,
        "mic" => _audio.MicMuted == true,
        "sound" => _audio.MasterMuted,
        _ => false,
    };

    /// <summary>The buttons that show a state follow it (it may be changed anywhere: another tab, Discord, Windows).</summary>
    private void RefreshActions()
    {
        foreach (var b in ActionsGrid.Children.OfType<Button>())
            if (b.DataContext is bool was && was != ActionOn(b.Uid)) PaintAction(b);
        foreach (var (id, b) in _homeButtons) if (b.On != ActionOn(id)) PaintHomeButton(id, b);
    }

    /// <summary>The actions that are done at once; false: not one of them.</summary>
    private bool RunSwitch(string id)
    {
        switch (id)
        {
            case "dnd": if (FocusMode.IsOn) FocusMode.End(); else FocusMode.Start(TimeSpan.FromHours(1)); _focusByPomodoro = false; break;
            case "mic": _audio.MicMuted = !(_audio.MicMuted ?? false); break;
            case "sound": _audio.MasterMuted = !_audio.MasterMuted; break;
            case "output": _ = SwitchOutput(); break;
            case "theme": ToggleTheme(); break;
            case "lock" or "sleep" or "restart" or "shutdown" or "signout": ControlCenter.Power(id); break;
            case "note": NewNoteFromHome(); break;
            case "remind": NewReminder(); break;
            case "timer5": StartQuickTimer(TimeSpan.FromMinutes(5)); break;
            case "find": ToggleCommandBar(); break;
            case "sweep": PressSweep(); break;
            default: return false;
        }
        RefreshActions();
        return true;
    }

    public async Task RunAction(string id)
    {
        if (RunSwitch(id)) return;
        if (_busy) return;
        _busy = true;
        try
        {
            switch (id)
            {
                case "region": await RegionScreenshotAsync(); break;
                case "full": await FullScreenshotAsync(); break;
                case "ocr": await OcrFromScreenAsync(); break;
                case "qr": await QrFromScreenAsync(); break;
                case "picker": await PickColorAsync(); break;
                case "cleantext": CleanClipboard(); break;
                case "record": ToggleRecording(); break;
                case "command": RunCommand(); break;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"action {id}: {ex}");
            ShowToast("", L.T("Не получилось"), ex.Message);
        }
        finally { _busy = false; }
    }

    /// <summary>Take a picture of the desktop without the island in it.</summary>
    private async Task<(BitmapSource Image, System.Drawing.Rectangle Bounds)> CaptureWithoutIslandAsync()
    {
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
        SetIslandOpacity(0);
        await Task.Delay(160);
        try { return CaptureService.CaptureDesktop(); }
        finally { if (!_fullscreenHidden) SetIslandOpacity(1); }
    }

    private async Task<BitmapSource?> PickRegionAsync()
    {
        var (desktop, _) = await CaptureWithoutIslandAsync();
        var picked = await RegionPicker.PickRegionAsync(desktop);
        return picked?.Image;
    }

    /// <summary>A full-screen program (a game) is in front: a snapshot must not open windows and take its focus.</summary>
    private bool FullscreenInFront => _hwnd != IntPtr.Zero && Native.IsFullscreenAppActive(_hwnd);

    private async Task RegionScreenshotAsync()
    {
        // in a game the region picker would take the focus: the whole screen is saved instead
        if (FullscreenInFront) { await FullScreenshotAsync(); return; }
        var img = await PickRegionAsync();
        if (img != null) ShotTaken(img);
    }

    private async Task HideForShot()
    {
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
        SetIslandOpacity(0);
        await Task.Delay(160);
    }

    private async Task FullScreenshotAsync()
    {
        bool game = FullscreenInFront;
        await HideForShot();
        BitmapSource img;
        try { img = CaptureService.CaptureMonitorUnderCursor(); }
        finally { if (!_fullscreenHidden) SetIslandOpacity(1); }
        ShotTaken(img, quick: game);
    }

    /// <summary>The editor, or (chosen in Settings, or in a game) saved and copied with only the island's notice.</summary>
    private void ShotTaken(BitmapSource img, bool quick = false)
    {
        CountShot();
        if (!quick && !_settings.ScreenshotQuick) { new ScreenshotEditor(img).Show(); return; }
        var path = CaptureService.SavePng(img);
        bool copied = false;
        try { Clipboard.SetImage(img); copied = true; }
        catch (Exception ex) { Log.Write("screenshot to clipboard: " + ex.Message); }   // another program holds the clipboard
        ShowToast("\uE722", copied ? L.T("Снимок сохранён и скопирован") : L.T("Снимок сохранён, но не скопирован: буфер обмена занят"),
            System.IO.Path.GetFileName(path), () => new ScreenshotEditor(img).Show());
        // the user's own choice, as after saving in the editor; never in a game (it would take the game's focus)
        if (_settings.ScreenshotReveal && !quick) SafeShell.ShowInFolder(path);
    }


    private async Task OcrFromScreenAsync()
    {
        var img = await PickRegionAsync();
        if (img == null) return;
        var text = await CaptureService.RecognizeTextAsync(img);
        if (text.Length == 0)
        {
            ShowToast("", L.T("Текст не найден"), L.T("Попробуйте выделить крупнее"));
            return;
        }
        Clipboard.SetText(text);
        ShowToast("", "Текст скопирован", text.Replace(Environment.NewLine, " "), () =>
        {
            var editor = new ScreenshotEditor(img);
            editor.Show();
            _ = editor.RunOcrAsync();
        });
    }

    private async Task QrFromScreenAsync()
    {
        var img = await PickRegionAsync();
        if (img == null) return;
        var text = CaptureService.DecodeQr(img);
        if (text == null)
        {
            ShowToast("", L.T("QR-код не найден"), L.T("Выделите код целиком"));
            return;
        }
        Clipboard.SetText(text);
        bool link = Services.SafeShell.IsWebUrl(text);
        ShowToast("", link ? L.T("Ссылка из QR — нажмите, чтобы открыть") : L.T("QR-код скопирован"), text,
            link ? () => Services.SafeShell.OpenUrl(text) : null, ms: 4500);
    }

    private async Task PickColorAsync()
    {
        var (desktop, _) = await CaptureWithoutIslandAsync();
        var c = await RegionPicker.PickColorAsync(desktop);
        if (c is not Color color) return;
        var hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        Clipboard.SetText(hex);
        ShowToast("", L.F("{0} скопирован", hex), $"rgb({color.R}, {color.G}, {color.B})", null, new SolidColorBrush(color));
    }

    private void CleanClipboard()
    {
        if (!Clipboard.ContainsText())
        {
            ShowToast("", L.T("В буфере нет текста"), null);
            return;
        }
        var clean = CaptureService.CleanText(Clipboard.GetText());
        Clipboard.SetText(clean); // plain text only: formatting, links and styles are gone
        ShowToast("", L.T("Текст очищен"), L.T("Без форматирования, лишних пробелов и невидимых символов"));
    }

    private void RunCommand()
    {
        var cmd = _settings.Command.Trim();
        if (cmd.Length == 0)
        {
            OpenTab(TabSettings);
            Dispatcher.BeginInvoke(() =>
            {
                CommandBox.Focus();
                CommandBox.BringIntoView();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" " + cmd)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            });
            ShowToast("", L.T("Команда запущена"), cmd);
        }
        catch (Exception e) { ShowToast("", L.T("Не удалось запустить"), e.Message); }
    }

    // ------------------------------------------------------------------ recording

    private void InitRecording()
    {
        _recording.Finished += (path, error) => Dispatcher.BeginInvoke(() =>
        {
            BuildHome();
            UpdateEyesVisibility();
            if (_mode == Mode.Compact) MorphTo(TargetSize(Mode.Compact));
            if (path != null)
                ShowToast("", L.T("Запись сохранена"), System.IO.Path.GetFileName(path),
                    () => SafeShell.ShowInFolder(path), ms: 5000);
            else
            {
                Log.Write("recording failed: " + error);
                ShowToast("", L.T("Запись не удалась"), error);
            }
        });
    }

    private void ToggleRecording()
    {
        if (_recording.IsRecording)
        {
            _recording.Stop();
            return;
        }
        _recording.Start(_settings.RecordSystemAudio, _settings.RecordMicrophone);
        BuildHome();
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
        UpdateEyesVisibility();
        MorphTo(TargetSize(Mode.Compact));
        var what = (_settings.RecordSystemAudio, _settings.RecordMicrophone) switch
        {
            (true, true) => L.T("со звуком и микрофоном"),
            (true, false) => L.T("со звуком компьютера"),
            (false, true) => L.T("с микрофоном"),
            _ => L.T("без звука"),
        };
        ShowToast("", L.T("Запись экрана началась"), L.F("{0} · стоп: Ctrl+Alt+R или кнопка на «Главной»", what),
            null, (Brush)FindResource("Danger"), ms: 2200);
    }

    // ------------------------------------------------------------------ Ctrl + drag a tile

    /// <summary>
    /// Tiles the user may put in another order with Ctrl + drag, kept between starts: Home's blocks, its buttons
    /// (wide among wide, round among round), music and weather; on System, its rows and the tiles in each row.
    /// </summary>
    private void InitTileReorder()
    {
        // Home's own: a tile goes where it is taken, as when Home is being changed
        Views.TileReorder.Attach(HomeTiles, KeepHome, move: (held, other) =>
        {
            string key = Views.TileReorder.KeyOf(held), onto = Views.TileReorder.KeyOf(other);
            if (_homeBoard.Find(key) == null) ShowBoard(_homeBoard.MoveAcross(key, HomeTiles.RowAt(HomeTiles.SlotOf(other).Top).Band, HomeTiles.RowAt(HomeTiles.SlotOf(other).Top).Row));
            else if (_homeBoard.Find(onto) is { } to) ShowBoard(_homeBoard.Move(key, to.Band, to.Tile.Col, to.Tile.Row));
            return true;
        });
        void Keep(string name, Panel panel) { _settings.TileOrder[name] = Views.TileReorder.Order(panel); _settings.Save(); }
        void Reorderable(string name, Panel panel, Action? after = null)
        {
            Views.TileReorder.Apply(panel, _settings.TileOrder.GetValueOrDefault(name));
            after?.Invoke();
            Views.TileReorder.Attach(panel, () => { Keep(name, panel); after?.Invoke(); });
        }

        Views.TileReorder.Attach(ActionsGrid, () =>
        {
            var shown = Views.TileReorder.Order(ActionsGrid);
            _settings.Actions = shown.Concat(_settings.Actions.Where(a => !shown.Contains(a))).ToList();
            _settings.Save();
        }, can: (a, b) => WideActions.Contains(Views.TileReorder.KeyOf(a)) == WideActions.Contains(Views.TileReorder.KeyOf(b)));
        Reorderable("system", SystemPage);
        foreach (var (name, row) in new[] { ("system-load", SystemLoads), ("system-row2", SystemRow2), ("system-row3", SystemRow3) })
            Reorderable(name, row, () => EvenGaps(row));
    }

    /// <summary>A row of tiles keeps its gaps between neighbours, not at the ends, whatever their order.</summary>
    private static void EvenGaps(Panel row)
    {
        var tiles = row.Children.OfType<FrameworkElement>().ToList();
        for (int i = 0; i < tiles.Count; i++)
            tiles[i].Margin = new Thickness(i == 0 ? 0 : 5, tiles[i].Margin.Top, i == tiles.Count - 1 ? 0 : 5, tiles[i].Margin.Bottom);
    }
}
