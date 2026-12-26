using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: reminders counted from the computer being switched on or waking up: in 5, 10, 15, 20, 30, 60 minutes or any other number, each time or
/// only the next. Set on the calendar's page and on a note. Here: when that moment is, and how such a reminder is chosen.
/// </summary>
public partial class MainWindow
{
    // ================================================================ the moment

    /// <summary>At the program's start: has the computer been switched on since the last time? (Started again in the same session: no.)</summary>
    private void SeeStart()
    {
        if (Settings.ReadOnly) return;
        var (seen, at) = (_settings.SignedInSeen, StartReminders.SignedInAt());
        bool anew = StartReminders.Anew(seen, at);
        if (seen != null && !anew) return;
        _settings.SignedInSeen = at;
        Log.Write($"signed in at {at:HH:mm:ss}{(anew ? "" : ", seen for the first time")}");
        if (anew) StartedOrWoke(woke: false, at);
        _settings.Save();
    }

    private void StartedOrWoke(bool woke, DateTime at)
    {
        if (!StartReminders.Begin(_settings.StartReminders, _settings.Reminders, woke, at)) return;
        RemindersChanged();
    }

    /// <summary>It has slept: said by Windows, or seen by the clock. It counts as awake once the screen is on: at night it may wake for itself.</summary>
    private bool _slept;
    private long _wokeAt = long.MinValue / 2;
    private (long Ticks, ulong Awake)? _sleepClock;

    /// <summary>Each second or so.</summary>
    private void WatchSleep()
    {
        Native.QueryUnbiasedInterruptTime(out ulong awake);   // stands still while the computer sleeps, the other one doesn't
        long ticks = Environment.TickCount64;
        if (_sleepClock is { } was && ticks - was.Ticks - (long)((awake - was.Awake) / 10_000) > 60_000) _slept = true;
        _sleepClock = (ticks, awake);
        if (_slept && !_displayOff) Woke("the clock");
    }

    /// <summary>WM_POWERBROADCAST: 18 it wakes (for whatever reason), 7 the user is there.</summary>
    private void OnPowerBroadcast(int what)
    {
        if (what == 18) _slept = true;
        else if (what == 7) Dispatcher.BeginInvoke(() => Woke("Windows"));
    }

    private void Woke(string told)
    {
        _slept = false;
        // one waking is told of in several ways
        long now = Environment.TickCount64;
        if (now - _wokeAt < 90_000) return;
        _wokeAt = now;
        Log.Write("woken up, told by " + told);
        StartedOrWoke(woke: true, DateTime.Now);
    }

    // ================================================================ how one is chosen

    private sealed class StartEditor
    {
        public required StackPanel View;
        public bool On = true, Wake = true, Each = true;
        public int Minutes = 10;
        public TextBlock? Says;
        public Action Show = () => { };
        public void Set(StartReminder? s) { (On, Wake, Each, Minutes) = s == null ? (true, true, true, 10) : (s.On, s.Wake, s.Each, s.Minutes); Show(); }
        public StartReminder Made(string title, string note = "") => new() { Title = title, On = On, Wake = Wake, Each = Each, Minutes = Minutes, Note = note };
    }

    /// <summary>A chip that is on or off.</summary>
    private (Button Chip, Action<bool> Show) OnOffChip(string text, Action click)
    {
        var word = new TextBlock { Text = text };
        var b = new Button { Style = (Style)FindResource("ToolChip"), Content = word, Margin = new Thickness(0, 0, 6, 0), Focusable = false };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return (b, on =>
        {
            if (on) { b.SetResourceReference(BackgroundProperty, "AccentBlue"); b.BorderBrush = Brushes.Transparent; b.Foreground = Brushes.White; }
            else { b.ClearValue(BackgroundProperty); b.ClearValue(BorderBrushProperty); b.ClearValue(ForegroundProperty); }
            b.Tag = on;
        });
    }

    private StartEditor MakeStartEditor(TextBlock? says)
    {
        var e = new StartEditor { View = new StackPanel(), Says = says };
        var show = new List<Action>();
        void Row(string name, params UIElement[] what)
        {
            var called = new TextBlock { Text = name, Style = (Style)FindResource("Muted"), FontSize = 12, Width = 66, VerticalAlignment = VerticalAlignment.Center };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { called } };
            foreach (var w in what) row.Children.Add(w);
            e.View.Children.Add(row);
        }
        Button Chip(string text, Func<bool> on, Action click)
        {
            var (chip, light) = OnOffChip(text, () => { click(); e.Show(); });
            show.Add(() => light(on()));
            return chip;
        }
        // one of the two at least
        Row(L.T("После"), Chip(L.T("включения компьютера"), () => e.On, () => { e.On = !e.On; if (!e.On) e.Wake = true; }), Chip(L.T("выхода из сна"), () => e.Wake, () => { e.Wake = !e.Wake; if (!e.Wake) e.On = true; }));

        var own = new TextBox { Style = (Style)FindResource("SoftBox"), Width = 62, Height = 28, MaxLength = 4, TextAlignment = TextAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(own, L.T("Свои минуты"));
        bool filling = false;
        own.PreviewTextInput += (_, a) => { if (!a.Text.All(char.IsAsciiDigit)) a.Handled = true; };
        own.TextChanged += (_, _) =>
        {
            if (filling || !int.TryParse(own.Text, out int n) || n is < 0 or > StartReminders.Most) return;
            e.Minutes = n;
            e.Show();
        };
        var minutes = new List<UIElement>();
        foreach (int n in StartReminders.Ready) minutes.Add(Chip(n.ToString(), () => e.Minutes == n && !own.IsKeyboardFocusWithin, () => { e.Minutes = n; filling = true; own.Text = ""; filling = false; }));
        foreach (var chip in minutes.Cast<Button>()) (chip.Padding, chip.MinWidth) = (new Thickness(10, 6, 10, 6), 38);
        var field = AtelierPlaceholder(own, L.T("свои"));
        minutes.Add(field);
        minutes.Add(new TextBlock { Text = L.T("мин"), Style = (Style)FindResource("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        show.Add(() =>
        {
            if (own.IsKeyboardFocusWithin) return;
            filling = true;
            own.Text = StartReminders.Ready.Contains(e.Minutes) ? "" : e.Minutes.ToString();
            filling = false;
        });
        Row(L.T("Через"), [.. minutes]);
        Row(L.T("Повтор"), Chip(L.T("Каждый раз"), () => e.Each, () => e.Each = true), Chip(L.T("Только в следующий раз"), () => !e.Each, () => e.Each = false));

        // the island must be there to remind
        var off = new TextBlock { Text = L.T("Остров не запускается вместе с Windows: после включения напомнить будет некому."), FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 380 };
        off.SetResourceReference(TextBlock.ForegroundProperty, "Warm");
        var fix = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Запускать"), Margin = new Thickness(10, 0, 0, 0), Focusable = false };
        var warn = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8), Children = { off, fix } };
        fix.Click += (_, _) => { try { Autostart.Set(true); } catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { Log.Write("autostart: " + ex.Message); } e.Show(); };
        e.View.Children.Add(warn);
        e.Show = () =>
        {
            foreach (var s in show) s();
            var was = warn.Visibility;
            warn.Visibility = e.On && !StartsWithWindows() ? Visibility.Visible : Visibility.Collapsed;
            if (was != warn.Visibility && warn.IsLoaded) Remeasure();
            if (e.Says == null) return;
            e.Says.Text = StartReminders.Words(e.Made("")) + (e.Each ? ", " + L.T("начиная со следующего раза") : "");
            e.Says.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        };
        return e;
    }

#if DEBUG
    private bool? _startsTold;   // tests
#endif
    private bool StartsWithWindows()
    {
#if DEBUG
        if (_startsTold is { } told) return told;
#endif
        try { return Autostart.IsEnabled; } catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { return true; }
    }

    private void DeleteStartReminder(StartReminder s)
    {
        _settings.StartReminders.Remove(s);
        foreach (var r in _settings.Reminders.Where(r => r.Of == s.Id && !r.Notified).ToList()) { Answered(r); _settings.Reminders.Remove(r); }
        RemindersChanged();
    }

    /// <summary>One that waits, in the calendar's list: when it is counted from, what it says.</summary>
    private Border StartRow(StartReminder s)
    {
        var row = new DockPanel();
        var del = new Button { Style = (Style)FindResource("IconButton"), Content = "\uE711", Width = 26, Height = 26, FontSize = 10, ToolTip = L.T("Удалить") };
        del.Click += (_, _) => DeleteStartReminder(s);
        DockPanel.SetDock(del, Dock.Right);
        row.Children.Add(del);
        var icon = new TextBlock { Text = s.On ? "\uE7E8" : "\uE708", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Warm");
        row.Children.Add(icon);
        var words = new StackPanel { Children = { new TextBlock { Text = s.Title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }, new TextBlock { Text = StartReminders.Words(s), Style = (Style)FindResource("Muted"), FontSize = 11.5 } } };
        row.Children.Add(words);
        var plate = new Border { CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 5, 4, 5), Margin = new Thickness(-9, 0, -4, 1), Background = Brushes.Transparent, Child = row, Cursor = Cursors.Hand, ToolTip = L.T("Изменить") };
        plate.MouseEnter += (_, _) => plate.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        plate.MouseLeave += (_, _) => plate.Background = Brushes.Transparent;
        plate.MouseLeftButtonUp += (_, e) => { if (_justDragged) return; e.Handled = true; EditStartReminder(s); };
        return plate;
    }
}
