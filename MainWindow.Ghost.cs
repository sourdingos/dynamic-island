using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: a see-through island, for those it is in the way of. Folded (or showing a notice) it lets every click and the
/// wheel through to the window underneath and nearly disappears under the cursor; the click the user chose opens it
/// (<see cref="OpeningClick"/>, heard by <see cref="GhostClicks"/>), or the key. Things dragged onto it still land on it.
/// The key that opens the island is any the user presses (<see cref="Hotkeys"/>).
/// </summary>
public partial class MainWindow
{
    private GhostClicks? _ghostClicks;
    private bool _ghostDim;                    // the cursor is over it: only a trace of it is seen
    private long _ghostDimAt;
    private bool _ghostHeld, _ghostHeldFromHere;   // a mouse button is down; it went down over the island
    private bool _ghostBrings;                 // something may be being dragged here: the island takes the mouse
    private bool _ghostOpened;                 // that click opened it: WPF may not feel the cursor leave (it never felt it come)
    private long _ghostOff;                    // …since when the cursor has been off the open island

    /// <summary>The mouse goes through the island now. Not while something is done to it, dragged onto it or shown to be answered.</summary>
    private bool GhostNow => _settings.Ghost && _mode is Mode.Compact or Mode.Toast && !_dragging && !_editMode && !_atelier && !_hidden && !_fullscreenHidden && !_ghostBrings;

    private OpeningClick.Kind GhostKind => !_settings.Ghost ? OpeningClick.Kind.None : _settings.GhostOpen switch
    {
        "double" => OpeningClick.Kind.Double,
        "right" => OpeningClick.Kind.Right,
        "rightdouble" => OpeningClick.Kind.RightDouble,
        _ => OpeningClick.Kind.None,
    };

    /// <summary>~30 times a second, from the gaze loop.</summary>
    private void UpdateGhost(Native.POINT cursor)
    {
        if ((_ghostClicks?.Kind ?? OpeningClick.Kind.None) != GhostKind)
        {
            _ghostClicks?.Dispose();
            _ghostClicks = GhostKind == OpeningClick.Kind.None ? null : new GhostClicks(GhostKind, () => Dispatcher.BeginInvoke(GhostClicked, DispatcherPriority.Input));
        }
        if (!_settings.Ghost && !_ghostDim) return;
        if (_flyoutUp) { LeaveGhost(show: false); return; }   // Start or the like is open over it: it is put away
        if (Root.Opacity == 0) return;                         // hidden for a picture of the screen
        if (_ghostOpened)
        {
            if (_mode != Mode.Expanded) _ghostOpened = false;
            else if (CursorOnIsland()) _ghostOff = 0;
            else if (_ghostOff == 0) _ghostOff = Environment.TickCount64;
            else if (Environment.TickCount64 - _ghostOff > 300) { _ghostOpened = false; TryCollapse(); }
        }

        (int Left, int Top, int Right, int Bottom)? zone = IslandOnScreen(_ghostDim ? 8 : 2) is { } r && r.Contains(new Point(cursor.X, cursor.Y))
            ? ((int)r.Left, (int)r.Top, (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom)) : null;
        // pressed elsewhere and still held as it arrives: a file on its way here, perhaps
        bool held = Native.KeyDown(0x01) || Native.KeyDown(0x02);
        if (held && !_ghostHeld) _ghostHeldFromHere = zone != null;
        _ghostHeld = held;
        _ghostBrings = held && !_ghostHeldFromHere;

        bool over = zone != null && GhostNow;
        // in a full-screen game no click opens it: there a double click is a shot, and the hook has no business
        _ghostClicks?.Over(over && !_gameMode && !_fullscreenFront ? zone : null);
        double level = Math.Clamp(_settings.GhostOpacity, 2, 60) / 100.0;
        bool again = over && Root.Opacity > level + 0.05 && Environment.TickCount64 - _ghostDimAt > 600;   // something else brought it back meanwhile
        if (over == _ghostDim && !again) return;
        _ghostDim = over;
        _ghostDimAt = Environment.TickCount64;
        if (over) { _expandDelay.Stop(); Release(); Unsquish(0); }
        Fade(Root, over ? level : 1, over ? 120 : 180, 0);
    }

    /// <summary>The island is put away (or hidden by something else): the gaze loop rests then, so this is done at once.</summary>
    private void LeaveGhost(bool show)
    {
        _ghostClicks?.Over(null);
        if (!_ghostDim) return;
        _ghostDim = false;
        if (show) Fade(Root, 1, 180, 0);
    }

    /// <summary>The island as it is drawn, in screen pixels (both corners from the screen: its own size setting counts too).</summary>
    private Rect? IslandOnScreen(double more)
    {
        if (!Island.IsVisible || PresentationSource.FromVisual(Island) == null) return null;
        var r = new Rect(Island.PointToScreen(new Point(0, 0)), Island.PointToScreen(new Point(Island.ActualWidth, Island.ActualHeight)));
        r.Inflate(more, more);
        return r;
    }

    /// <summary>The click that opens it was made over it: a notice does what a click on it does, the folded island opens.</summary>
    private void GhostClicked()
    {
        if (!GhostNow) return;
        if (_mode == Mode.Toast) { Toast_Click(ToastView, null!); return; }
        GrowWindow();
        OpenSmart();
        _ghostOpened = true;
        _ghostOff = 0;
    }

    // ---------------------------------------------------------------- the key that opens it

    /// <summary>What was wrong with the chosen key, or how it works.</summary>
    private string? _openKeyTrouble;

    /// <summary>Turns the key on; false when another program already owns it.</summary>
    private bool RegisterOpenHotkey()
    {
        if (_hwnd == IntPtr.Zero) return true;
        Native.UnregisterHotKey(_hwnd, 7);
        if (Hotkeys.Parse(_settings.OpenHotkey) is not { } key) return true;   // off
        bool ok = Native.RegisterHotKey(_hwnd, 7, key.Mods | Native.MOD_NOREPEAT, key.Vk);
        if (!ok) Log.Write($"{_settings.OpenHotkey} is taken by another program");
        return ok;
    }

    /// <summary>The island's other shortcuts: what each one does, for a key that is already one of them.</summary>
    private string? OwnHotkeyUse(string key) => key switch
    {
        "Ctrl+Alt+I" => L.T("показать или спрятать остров"),
        "Ctrl+Alt+T" => L.T("сменить тему"),
        "Ctrl+Alt+S" => L.T("снимок области"),
        "Ctrl+Alt+R" => L.T("запись экрана"),
        "Ctrl+Alt+Shift+D" => L.T("отчёт о работе острова"),
        "Ctrl+Alt+Space" when _settings.CommandHotkey == "Alt+Space" => L.T("командная строка"),
        _ => key.Length > 0 && key == _settings.CommandHotkey ? L.T("командная строка") : null,
    };

    /// <summary>A new key for opening the island. One that can't be had: the old one stays, and the settings say why.</summary>
    private void PickOpenHotkey(string key)
    {
        string old = _settings.OpenHotkey;
        if (OwnHotkeyUse(key) is { } use) { _openKeyTrouble = L.F("{0} уже занято самим островом: {1}. Осталось прежнее.", key, use); return; }
        _settings.OpenHotkey = key;
        if (!RegisterOpenHotkey())
        {
            _settings.OpenHotkey = old;
            RegisterOpenHotkey();
            _openKeyTrouble = L.F("{0} уже занято другой программой. Осталось прежнее.", key);
            return;
        }
        _openKeyTrouble = null;
        _settings.Save();
    }

    private string OpenKeyHint() => _openKeyTrouble
        ?? (_settings.OpenHotkey.Length > 0 ? L.T("Ещё раз — свернуть. Esc или клик мимо — тоже.")
            : GhostKind == OpeningClick.Kind.None && _settings.Ghost ? L.T("Без клавиши и клика остров открывается только из значка в трее.")
            : L.T("Нажмите, затем нажмите сами клавиши: Ctrl+Alt+Z, F8, Pause — любые."));

    /// <summary>"Open by key": the name, the keys to press, and what became of them. The same setting on two pages of Settings.</summary>
    private UIElement OpenKeyRow()
    {
        var picker = new Views.KeyPicker { Shortcut = _settings.OpenHotkey };
        var status = new TextBlock { Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Text = OpenKeyHint() };
        var name = new TextBlock { Text = L.T("Открывать остров клавишами"), FontSize = 13, TextWrapping = TextWrapping.Wrap };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        void Now() { picker.Shortcut = _settings.OpenHotkey; status.Text = OpenKeyHint(); }
        picker.Listening += on =>
        {
            if (on) { _openKeyTrouble = null; UnregisterHotkeys(); status.Text = L.T("Esc — оставить как было. Ничего не происходит — эти клавиши уже держит другая программа."); }
            else { RegisterHotkeys(); Now(); }
        };
        picker.Refused += () => status.Text = L.T("Эта клавиша нужна для набора — добавьте к ней Ctrl, Alt или Win.");
        picker.Picked += key => { PickOpenHotkey(key); Now(); };
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(picker, Dock.Right);
        picker.VerticalAlignment = VerticalAlignment.Center;
        picker.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(picker);
        row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, status } });
        row.IsVisibleChanged += (_, _) => { if (row.IsVisible) { _openKeyTrouble = null; Now(); } };
        return row;
    }

    // ---------------------------------------------------------------- Settings → Behaviour → Opening

    private string HoverChoice
    {
        get => _settings.Ghost ? "through" : _settings.ExpandOnHover ? "open" : "wait";
        set
        {
            _settings.Ghost = value == "through";
            if (!_settings.Ghost) _settings.ExpandOnHover = value == "open";
        }
    }

    /// <summary>What the cursor on the island does, the click and the key that open it; only what applies to the choice is shown.</summary>
    private void BuildOpeningChoices()
    {
        var note = SettingsHint("");
        void Refresh()
        {
            GhostHost.Visibility = _settings.Ghost ? Visibility.Visible : Visibility.Collapsed;
            HoverDelayHost.Visibility = HoverChoice == "open" ? Visibility.Visible : Visibility.Collapsed;
            YieldBlock.Visibility = _settings.Ghost ? Visibility.Collapsed : Visibility.Visible;   // it lets everything through anyway
            note.Text = GhostKind switch
            {
                OpeningClick.Kind.Double => L.T("Первый клик двойного достаётся окну под островом, второй открывает остров."),
                OpeningClick.Kind.Right => L.T("Меню правой кнопки у того, что прямо под островом, в этом случае не откроется."),
                OpeningClick.Kind.RightDouble => L.T("Одиночный правый клик дойдёт до окна под островом с задержкой в треть секунды."),
                _ => L.T("Остров открывают только клавиша и значок в трее."),
            };
        }
        OpeningHost.Children.Add(SettingsChoice(L.T("Наведение"), "HoverChoice",
            [("open", L.T("Открывает")), ("wait", L.T("Ничего")), ("through", L.T("Делает прозрачным"))],
            () => HoverChoice, v => { HoverChoice = v; Refresh(); }));
        GhostHost.Children.Add(SettingsHint(L.T("Остров не мешает: под курсором он почти не виден, а клики и колёсико достаются окну под ним. Файлы на него по-прежнему можно перетащить. Жесты на свёрнутом острове в этом режиме не работают.")));
        GhostHost.Children.Add(SettingsChoice(L.T("Открывать"), "GhostOpen",
            [("double", L.T("Двойной клик")), ("right", L.T("Правый клик")), ("rightdouble", L.T("Двойной правый")), ("none", L.T("Только клавишей"))],
            () => _settings.GhostOpen, v => { _settings.GhostOpen = v; Refresh(); }));
        GhostHost.Children.Add(note);
        GhostHost.Children.Add(SettingsSlider(L.T("Видимость под курсором"), 0, 60, 5, () => _settings.GhostOpacity, v => _settings.GhostOpacity = v, v => v == 0 ? L.T("не виден") : v + "%"));
        GhostHost.Children.Add(SettingsHint(L.T("Чтобы поймать этот клик, остров слушает мышь — только пока курсор над ним, и ничего не записывает.")));
        OpenKeyHost.Children.Add(OpenKeyRow());
        OpeningHost.IsVisibleChanged += (_, _) => { if (OpeningHost.IsVisible) Refresh(); };
        Refresh();
    }
}
