using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: the keys of the island. Shortcuts the user picks by pressing them (to open it; to make it see-through and back), and
/// Tab, which turns the pages of the open island: Shift+Tab back. While the cursor is on the open island and another program
/// has the keyboard, Tab is asked of Windows for that time only (a shortcut of its own, not a look at what is typed); in a
/// text field of the island it goes from field to field as anywhere, Ctrl+Tab turns the page from there too.
/// </summary>
public partial class MainWindow
{
    // ---------------------------------------------------------------- shortcuts the user picks

    /// <summary>A shortcut picked by pressing it. Trouble: what was wrong with the last one tried.</summary>
    private sealed class OwnKey
    {
        public required int Id;
        public required string Name;
        public required Func<string> Get;
        public required Action<string> Set;
        public required Func<string> Hint;
        public string? Trouble;
    }

    private OwnKey? _openKey, _ghostKey;

    private OwnKey OpenKey => _openKey ??= new()
    {
        Id = 7, Name = L.T("Открывать остров клавишами"), Get = () => _settings.OpenHotkey, Set = v => _settings.OpenHotkey = v,
        Hint = () => _settings.OpenHotkey.Length > 0 ? L.T("Ещё раз — свернуть. Esc или клик мимо — тоже.")
            : GhostKind == OpeningClick.Kind.None && _settings.Ghost ? L.T("Без клавиши и клика остров открывается только из значка в трее.")
            : L.T("Нажмите, затем нажмите сами клавиши: Ctrl+Alt+Z, F8, Pause — любые."),
    };

    private OwnKey GhostKey => _ghostKey ??= new()
    {
        Id = 9, Name = L.T("Включать прозрачность клавишами"), Get = () => _settings.GhostHotkey, Set = v => _settings.GhostHotkey = v,
        Hint = () => _settings.GhostHotkey.Length > 0 ? L.T("Каждое нажатие переключает режим, остров скажет, какой включён.")
            : L.T("Нажмите, затем нажмите сами клавиши: Ctrl+Alt+Z, F8, Pause — любые."),
    };

    private OwnKey[] OwnKeys => [OpenKey, GhostKey];

    /// <summary>Turns the key on; false when another program already owns it.</summary>
    private bool RegisterKey(OwnKey k)
    {
        if (_hwnd == IntPtr.Zero) return true;
        Native.UnregisterHotKey(_hwnd, k.Id);
        if (Hotkeys.Parse(k.Get()) is not { } key) return true;   // off
        bool ok = Native.RegisterHotKey(_hwnd, k.Id, key.Mods | Native.MOD_NOREPEAT, key.Vk);
        if (!ok) Log.Write($"{k.Get()} is taken by another program");
        return ok;
    }

    /// <summary>The island's other shortcuts: what each one does, for a key that is already one of them.</summary>
    private string? OwnHotkeyUse(string key, OwnKey by) => key switch
    {
        "" => null,
        "Ctrl+Alt+I" => L.T("показать или спрятать остров"),
        "Ctrl+Alt+T" => L.T("сменить тему"),
        "Ctrl+Alt+S" => L.T("снимок области"),
        "Ctrl+Alt+R" => L.T("запись экрана"),
        "Ctrl+Alt+Shift+D" => L.T("отчёт о работе острова"),
        "Ctrl+Alt+Space" when _settings.CommandHotkey == "Alt+Space" => L.T("командная строка"),
        _ when key == _settings.CommandHotkey => L.T("командная строка"),
        _ when by != OpenKey && key == _settings.OpenHotkey => L.T("открыть остров"),
        _ when by != GhostKey && key == _settings.GhostHotkey => L.T("прозрачный или обычный"),
        _ => null,
    };

    /// <summary>A new key. One that can't be had: the old one stays, and the settings say why.</summary>
    private void PickKey(OwnKey k, string key)
    {
        string old = k.Get();
        if (OwnHotkeyUse(key, k) is { } use) { k.Trouble = L.F("{0} уже занято самим островом: {1}. Осталось прежнее.", key, use); return; }
        k.Set(key);
        if (!RegisterKey(k))
        {
            k.Set(old);
            RegisterKey(k);
            k.Trouble = L.F("{0} уже занято другой программой. Осталось прежнее.", key);
            return;
        }
        k.Trouble = null;
        _settings.Save();
    }

    /// <summary>A shortcut in Settings: its name, the keys to press, and what became of them. The same one may stand on two pages.</summary>
    private UIElement KeyRow(OwnKey k)
    {
        var picker = new Views.KeyPicker { Shortcut = k.Get() };
        var status = new TextBlock { Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Text = k.Trouble ?? k.Hint() };
        var name = new TextBlock { Text = k.Name, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        void Now() { picker.Shortcut = k.Get(); status.Text = k.Trouble ?? k.Hint(); }
        picker.Listening += on =>
        {
            if (on) { k.Trouble = null; UnregisterHotkeys(); status.Text = L.T("Esc — оставить как было. Ничего не происходит — эти клавиши уже держит другая программа."); }
            else { RegisterHotkeys(); Now(); }
        };
        picker.Refused += () => status.Text = L.T("Эта клавиша нужна для набора — добавьте к ней Ctrl, Alt или Win.");
        picker.Picked += key => { PickKey(k, key); Now(); };
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(picker, Dock.Right);
        picker.VerticalAlignment = VerticalAlignment.Center;
        picker.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(picker);
        row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, status } });
        row.IsVisibleChanged += (_, _) => { if (row.IsVisible) { k.Trouble = null; Now(); } };
        return row;
    }

    // ---------------------------------------------------------------- see-through and back

    /// <summary>The choice in Settings follows the key.</summary>
    private event Action? GhostToggled;

    private void ToggleGhost()
    {
        _settings.Ghost = !_settings.Ghost;
        _settings.Save();
        GhostToggled?.Invoke();
        Log.Write("see-through: " + (_settings.Ghost ? "on" : "off") + " (the key)");
        ShowToast(_settings.Ghost ? "\uED1A" : "\uE7B3", _settings.Ghost ? L.T("Остров прозрачный") : L.T("Остров обычный"),
            _settings.Ghost ? L.T("Клики проходят сквозь него") : _settings.ExpandOnHover ? L.T("Открывается под курсором") : L.T("Открывается по клику"), ms: 1800);
    }

    // ---------------------------------------------------------------- Tab turns the pages

    private const int TabKeyId = 10, TabBackId = 11;
    private bool _tabHeld;                 // Tab is the island's now, whatever program has the keyboard
    /// <summary>Where the cursor rested when a page was turned: a smaller page may end above it, the island stays open until it moves.</summary>
    private Native.POINT? _tabRest;

    /// <summary>~30 times a second, from the gaze loop.</summary>
    private void WatchTabKey(Native.POINT cursor)
    {
        if (_tabRest is { } rest && (Math.Abs(cursor.X - rest.X) > 3 || Math.Abs(cursor.Y - rest.Y) > 3 || _mode != Mode.Expanded))
        {
            _tabRest = null;
            if (_mode == Mode.Expanded && !CursorOnIsland()) _collapseDelay.Start();   // it moved, and away
        }
        HoldTab(_settings.TabTurns && _mode == Mode.Expanded && !IsActive && !_atelier && !_editMode && _menusOpen == 0 && (_tabRest != null || CursorOnIsland()));
    }

    private void HoldTab(bool on)
    {
        if (on == _tabHeld || _hwnd == IntPtr.Zero) return;
        _tabHeld = on;
        if (!on) { Native.UnregisterHotKey(_hwnd, TabKeyId); Native.UnregisterHotKey(_hwnd, TabBackId); return; }
        bool got = Native.RegisterHotKey(_hwnd, TabKeyId, Native.MOD_NOREPEAT, 0x09);
        Native.RegisterHotKey(_hwnd, TabBackId, Native.MOD_SHIFT | Native.MOD_NOREPEAT, 0x09);
        if (!got) Log.Write("Tab is taken by another program");
    }

    private void InitTabKey() => PreviewKeyDown += (_, e) =>
    {
        if (e.Key != Key.Tab || !_settings.TabTurns || _mode != Mode.Expanded || _atelier || _editMode || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) return;
        var on = Keyboard.FocusedElement as DependencyObject;
        if (FindUp<Views.KeyPicker>(on) is { IsListening: true }) return;   // a shortcut is being picked
        e.Handled = true;
        int by = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && NextField(on, by) is { } field) { field.Focus(); if (field is TextBox t) t.SelectAll(); return; }
        TurnPage(by);
    };

    /// <summary>What takes typing: a text field, a drum with a number.</summary>
    private static bool IsField(DependencyObject? d) => d is TextBoxBase { IsReadOnly: false } or PasswordBox or Views.NumberWheel;

    /// <summary>From a field: the next one on the page, round and round. Null: there is no other, or nothing is being typed.</summary>
    private UIElement? NextField(DependencyObject? from, int by)
    {
        if (!IsField(from) || AllPages.FirstOrDefault(p => p.IsVisible) is not { } page) return null;
        var fields = Within(page).Where(d => IsField(d) && d is UIElement { IsVisible: true, IsEnabled: true }).Cast<UIElement>().ToList();
        int at = fields.IndexOf((UIElement)from!);
        return at < 0 || fields.Count < 2 ? null : fields[(at + by + fields.Count) % fields.Count];
    }

    private static IEnumerable<DependencyObject> Within(DependencyObject d)
    {
        if (d is UIElement { Visibility: not Visibility.Visible }) yield break;
        yield return d;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            foreach (var x in Within(VisualTreeHelper.GetChild(d, i))) yield return x;
    }

    /// <summary>The next page (or the one before), in the order the user sees; after the last comes the first.</summary>
    private void TurnPage(int by)
    {
        if (_mode != Mode.Expanded || _atelier || _editMode) return;
        var tabs = PageTabs;
        int at = Array.FindIndex(tabs, t => t.IsChecked == true);   // -1: Settings
        if (tabs.Length < 2 && at >= 0) return;
        Native.GetCursorPos(out var p);
        if (_tabRest != null || CursorOnIsland()) _tabRest = p;
        tabs[at < 0 ? by > 0 ? 0 : tabs.Length - 1 : (at + by + tabs.Length) % tabs.Length].IsChecked = true;
    }
}
