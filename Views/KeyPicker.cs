using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Shows a shortcut and takes a new one: click it, then press the keys themselves. Esc leaves it as it was, the cross
/// turns it off. A key is taken by its place on the keyboard, whatever layout is on.
/// </summary>
public sealed class KeyPicker : StackPanel
{
    private readonly Button _keys = new() { MinWidth = 150, Padding = new Thickness(14, 7, 14, 7), Focusable = true, FocusVisualStyle = null };
    private readonly Button _off = new() { Padding = new Thickness(9, 8, 9, 8), Margin = new Thickness(4, 0, 0, 0), ToolTip = L.T("Без клавиши") };
    private string _shortcut = "";

    /// <summary>Waiting for the keys (true), or done with it (false): the shortcuts of the program must be off meanwhile.</summary>
    public event Action<bool>? Listening;
    /// <summary>The keys were pressed; "" when it was turned off.</summary>
    public event Action<string>? Picked;
    /// <summary>These keys can't be a shortcut by themselves.</summary>
    public event Action? Refused;

    public KeyPicker()
    {
        Orientation = Orientation.Horizontal;
        _keys.SetResourceReference(StyleProperty, "Pill");
        _off.SetResourceReference(StyleProperty, "GhostPill");
        var cross = new TextBlock { Text = "\uE711", FontSize = 11 };
        cross.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        _off.Content = cross;
        _keys.Click += (_, _) => { if (IsListening) Stop(); else Start(); };
        _off.Click += (_, _) => { Stop(); if (_shortcut.Length > 0) { Shortcut = ""; Picked?.Invoke(""); } };
        _keys.PreviewKeyDown += (_, e) => { if (IsListening) { e.Handled = true; Press(VkOf(e), Held()); } };
        // Print Screen is only heard as it comes up
        _keys.PreviewKeyUp += (_, e) => { if (!IsListening) return; e.Handled = true; if (e.Key == Key.Snapshot) Press(0x2C, Held()); else ShowKeys(); };
        _keys.LostKeyboardFocus += (_, _) => Stop();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Stop(); };
        Children.Add(_keys);
        Children.Add(_off);
        ShowKeys();
    }

    public bool IsListening { get; private set; }

    public string Shortcut
    {
        get => _shortcut;
        set { _shortcut = value; ShowKeys(); }
    }

    private void Start()
    {
        IsListening = true;
        Window.GetWindow(this)?.Activate();
        Keyboard.Focus(_keys);
        Listening?.Invoke(true);
        ShowKeys();
    }

    private void Stop()
    {
        if (!IsListening) return;
        IsListening = false;
        ShowKeys();
        Listening?.Invoke(false);
    }

    private static uint VkOf(KeyEventArgs e) => (uint)KeyInterop.VirtualKeyFromKey(e.Key switch
    {
        Key.System => e.SystemKey,
        Key.ImeProcessed => e.ImeProcessedKey,
        Key.DeadCharProcessed => e.DeadCharProcessedKey,
        _ => e.Key,
    });

    private static uint Held() =>
        (Native.KeyDown(0x11) ? Hotkeys.Ctrl : 0) | (Native.KeyDown(0x12) ? Hotkeys.Alt : 0) | (Native.KeyDown(0x10) ? Hotkeys.Shift : 0)
        | (Native.KeyDown(0x5B) || Native.KeyDown(0x5C) ? Hotkeys.Win : 0);

    /// <summary>One key pressed while listening, with the modifiers held at that moment (tests call it too).</summary>
    internal void Press(uint vk, uint mods)
    {
        if (!IsListening || vk == 0) return;
        if (vk == 0x1B && mods == 0) { Stop(); return; }
        if (Hotkeys.IsModifier(vk)) { ShowKeys(mods); return; }
        var combo = new Hotkeys.Combo(mods, vk);
        if (Hotkeys.NeedsModifier(combo)) { Refused?.Invoke(); return; }
        Stop();
        Shortcut = Hotkeys.Name(combo);
        Picked?.Invoke(_shortcut);
    }

    private void ShowKeys(uint held = 0)
    {
        _keys.Content = IsListening ? held != 0 ? Hotkeys.Name(new(held, 0)).Replace("#0", "…") : L.T("Нажмите клавиши…")
                      : _shortcut.Length > 0 ? _shortcut : L.T("Назначить клавишу");
        _off.Visibility = _shortcut.Length > 0 && !IsListening ? Visibility.Visible : Visibility.Collapsed;
    }
}
