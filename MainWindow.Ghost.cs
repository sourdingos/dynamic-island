using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: a see-through island, for those it is in the way of. Folded (or showing a notice) it lets every click and the
/// wheel through to the window underneath and nearly disappears under the cursor; the click the user chose opens it
/// (<see cref="OpeningClick"/>, heard by <see cref="GhostClicks"/>), or the key. Things dragged onto it still land on it.
/// The key that opens the island, and the one that makes it see-through and back, are in MainWindow.Keys.cs.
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
        FadeIsland(over ? level : 1, over ? 120 : 180);
    }

    /// <summary>The island is put away (or hidden by something else): the gaze loop rests then, so this is done at once.</summary>
    private void LeaveGhost(bool show)
    {
        _ghostClicks?.Over(null);
        if (!_ghostDim) return;
        _ghostDim = false;
        if (show) FadeIsland(1, 180);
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
        GrowToOpen();
        OpenSmart();
        _ghostOpened = true;
        _ghostOff = 0;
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
        var still = SettingsHint(L.T("Остров стоит на месте, пока вы не нажмёте на него или на клавишу ниже."));
        void Refresh()
        {
            GhostHost.Visibility = _settings.Ghost ? Visibility.Visible : Visibility.Collapsed;
            HoverDelayHost.Visibility = HoverChoice == "open" ? Visibility.Visible : Visibility.Collapsed;
            YieldBlock.Visibility = _settings.Ghost ? Visibility.Collapsed : Visibility.Visible;   // it lets everything through anyway
            still.Visibility = HoverChoice == "wait" ? Visibility.Visible : Visibility.Collapsed;
            note.Text = GhostKind switch
            {
                OpeningClick.Kind.Double => L.T("Первый клик двойного достаётся окну под островом, второй открывает остров."),
                OpeningClick.Kind.Right => L.T("Меню правой кнопки у того, что прямо под островом, в этом случае не откроется."),
                OpeningClick.Kind.RightDouble => L.T("Одиночный правый клик дойдёт до окна под островом с задержкой в треть секунды."),
                _ => L.T("Остров открывают только клавиша и значок в трее."),
            };
        }
        var hover = SettingsChoice(L.T("Наведение"), "HoverChoice",
            [("wait", L.T("Ничего")), ("open", L.T("Открывает")), ("through", L.T("Делает прозрачным"))],
            () => HoverChoice, v => { HoverChoice = v; Refresh(); });
        OpeningHost.Children.Add(hover);
        OpeningHost.Children.Add(still);
        GhostToggled += () =>
        {
            if (!OpeningHost.IsVisible) return;   // it looks again when it is shown
            foreach (var chip in Within(hover).OfType<RadioButton>()) if ((string)chip.Tag == HoverChoice) chip.IsChecked = true;
            Refresh();
        };
        GhostHost.Children.Add(SettingsHint(L.T("Остров не мешает: под курсором он почти не виден, а клики и колёсико достаются окну под ним. Файлы на него по-прежнему можно перетащить. Жесты на свёрнутом острове в этом режиме не работают.")));
        GhostHost.Children.Add(SettingsChoice(L.T("Открывать"), "GhostOpen",
            [("double", L.T("Двойной клик")), ("right", L.T("Правый клик")), ("rightdouble", L.T("Двойной правый")), ("none", L.T("Только клавишей"))],
            () => _settings.GhostOpen, v => { _settings.GhostOpen = v; Refresh(); }));
        GhostHost.Children.Add(note);
        GhostHost.Children.Add(SettingsSlider(L.T("Видимость под курсором"), 0, 60, 5, () => _settings.GhostOpacity, v => _settings.GhostOpacity = v, v => v == 0 ? L.T("не виден") : v + "%"));
        GhostHost.Children.Add(SettingsHint(L.T("Чтобы поймать этот клик, остров слушает мышь — только пока курсор над ним, и ничего не записывает.")));
        OpenKeyHost.Children.Add(KeyRow(OpenKey));
        OpenKeyHost.Children.Add(KeyRow(GhostKey));
        OpeningHost.IsVisibleChanged += (_, _) => { if (OpeningHost.IsVisible) Refresh(); };
        Refresh();
    }
}
