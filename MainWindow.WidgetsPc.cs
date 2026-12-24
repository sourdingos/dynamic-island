using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the System tab as widgets, each part by itself, on Home and on the desktop: the control centre, power, the volume of
/// each program, the sound's output, Discord, who listens and looks, the charge of devices, temperatures and fans. What they
/// show is read in the background and only while one of them is seen.
/// </summary>
public partial class MainWindow
{
    // ---------------------------------------------------------------- what they show

    private long _pcFedAt;
    private int _pcTicks;
    private bool _soundsBusy, _sensorsBusy, _devicesBusy;
    private AudioService? _soundsProbe;                       // used on the background thread only
    private List<AudioService.AppSound> _soundsNow = [];
    private readonly Dictionary<string, long> _soundSetAt = []; // a volume just set here: what was read before it doesn't take it back
    private List<HeadsetBattery.Reading>? _devicesNow;        // null: not asked yet
    private DateTime _devicesAt;
    private List<AudioOutputs.Output> _outputsNow = [];

    private bool PcWants(params string[] ids) =>
        HomeWants(ids) || HomePage.IsVisible && _homeOpen is { } o && ids.Contains(o.Id) || _widgets.Any(p => !p.Value.Paused && ids.Contains(p.Key));

    /// <summary>Every second from Home and from the desktop's widgets (once a second in all).</summary>
    private void FeedPcWidgets()
    {
        long now = Environment.TickCount64;
        if (now - _pcFedAt < 900) return;
        _pcFedAt = now;
        if (Settings.ReadOnly) { if (_controlNow.Count == 0) _ = RefreshControlsAsync(); return; }
        _pcTicks++;
        if (_pcTicks % 4 == 1 && !SystemPage.IsVisible && PcWants("control", "output")) _ = RefreshControlsAsync();
        if (!_soundsBusy && PcWants("mixer"))
        {
            _soundsBusy = true;
            _ = Task.Run(() => (_soundsProbe ??= new AudioService()).AppSounds()).ContinueWith(t => Dispatcher.BeginInvoke(() =>
            {
                _soundsBusy = false;
                if (!t.IsFaulted) _soundsNow = t.Result;
            }));
        }
        if (!_sensorsBusy && _pcTicks % 3 == 1 && PcWants("temps", "cpu", "gpu", "system"))
        {
            _sensorsBusy = true;
            _ = Task.Run(HardwareSensors.Read).ContinueWith(t => Dispatcher.BeginInvoke(() =>
            {
                _sensorsBusy = false;
                if (!t.IsFaulted) _sensors = t.Result;
            }));
        }
        if (PcWants("devices")) _ = ReadDevicesAsync(TimeSpan.FromMinutes(1));
    }

    /// <summary>The charge of what is connected: Logitech's (through its receiver or G HUB) and any Bluetooth device Windows knows it of.</summary>
    private async Task ReadDevicesAsync(TimeSpan every)
    {
        if (_devicesBusy || DateTime.Now - _devicesAt < every) return;
        _devicesBusy = true;
        _devicesAt = DateTime.Now;
        try
        {
            var check = Task.Run(async () =>
            {
                var list = await HeadsetBattery.ReadFromGHubAsync();
                if (list.Count == 0 && HeadsetBattery.Read() is { } r) list.Add(r);
                foreach (var b in BluetoothBattery.Read()) if (list.All(x => !x.Device.Equals(b.Device, StringComparison.OrdinalIgnoreCase))) list.Add(b);
                return list;
            });
            // a device that doesn't answer never holds the rest
            if (await Task.WhenAny(check, Task.Delay(6000)) == check) _devicesNow = check.Result; else _devicesNow ??= [];
        }
        catch (Exception e) { Log.Write("devices' charge: " + e.GetType().Name + ": " + e.Message); _devicesNow ??= []; }
        finally { _devicesBusy = false; }
    }

    // ---------------------------------------------------------------- the control centre

    /// <summary>A round switch as the System tab has them: lit when on, dim when there is nothing to switch.</summary>
    private (Border Circle, Action<bool?, string?> Paint) ControlCircle(string id, double size)
    {
        var (glyph, name, color, press) = _controls[id];
        var icon = Glyph(glyph, size * 0.36);
        var circle = WKey(icon, null, null, press, size, size, name: name);
        return (circle, (on, sub) =>
        {
            if (id == "out") icon.Text = _outputGlyph;
            if (on == true) { circle.Background = new SolidColorBrush(color); icon.Foreground = Brushes.White; }
            else { circle.SetResourceReference(Border.BackgroundProperty, "WFill"); icon.SetResourceReference(TextBlock.ForegroundProperty, on == null ? "WDim" : "WFg"); }
            circle.ToolTip = string.IsNullOrEmpty(sub) ? name : name + ": " + sub;
        });
    }

    private Action ControlWidget(Grid body)
    {
        bool large = _buildSize == WidgetSize.Large, medium = _buildSize == WidgetSize.Medium, tall = _buildShape == WidgetSize.Tall;
        var ids = medium || large || tall ? new[] { "wifi", "bt", "vpn", "out", "clean", "air" } : ["wifi", "bt", "vpn", "out"];
        var grid = new UniformGrid { Columns = medium || large ? 3 : 2, Rows = medium || large ? 2 : tall ? 3 : 2 };
        var paint = new List<(string Id, Action<bool?, string?> Do, TextBlock? Sub)>();
        foreach (var id in ids)
        {
            var (circle, show) = ControlCircle(id, large ? 56 : medium ? 36 : 54);
            var name = W(id switch { "out" => L.T("Звук"), "clean" => L.T("Стол"), "air" => L.T("Полёт"), _ => _controls[id].Name }, medium ? 11.5 : 12, FontWeights.SemiBold);
            var sub = W("", 10.5, null, Dim);
            FrameworkElement cell;
            if (medium)
            {
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0), Children = { name, sub } };
                var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(circle, Dock.Left);
                row.Children.Add(circle); row.Children.Add(words);
                cell = row;
            }
            else if (large)
            {
                name.HorizontalAlignment = sub.HorizontalAlignment = HorizontalAlignment.Center;
                name.Margin = new Thickness(0, 6, 0, 0);
                cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { circle, name, sub } };
            }
            else { circle.HorizontalAlignment = HorizontalAlignment.Center; circle.VerticalAlignment = VerticalAlignment.Center; cell = new Grid { Children = { circle } }; }
            grid.Children.Add(cell);
            paint.Add((id, show, medium || large ? sub : null));
        }
        if (large)
        {
            var root = new DockPanel();
            var power = new UniformGrid { Columns = 4, Height = 58, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var id in PowerActions.Where(id => id != "signout")) power.Children.Add(new Grid { Children = { PowerKey(id, 46) } });
            DockPanel.SetDock(power, Dock.Bottom);
            root.Children.Add(power); root.Children.Add(grid);
            body.Children.Add(root);
        }
        else body.Children.Add(grid);
        return () =>
        {
            foreach (var (id, show, sub) in paint)
            {
                bool known = _controlNow.TryGetValue(id, out var now);
                show(known ? now.On : false, now.Sub);
                if (sub != null) sub.Text = known ? now.Sub : "…";
            }
        };
    }

    // ---------------------------------------------------------------- power

    /// <summary>The buttons of the widget: those the user chose, in their order.</summary>
    private List<string> PowerChosen => _settings.PowerButtons.Where(PowerActions.Contains).Distinct().ToList() is { Count: > 0 } own ? own : ["lock", "sleep", "restart", "shutdown"];

    private Border PowerKey(string id, double size)
    {
        var (glyph, name, _) = ActionFace(id);
        var ink = (Color)ColorConverter.ConvertFromString(ActionColors[id].Top);
        var key = WKey(Glyph(glyph, size * 0.38, new SolidColorBrush(ink)), new SolidColorBrush(Color.FromArgb(0x34, ink.R, ink.G, ink.B)), null, () => RunSwitch(id), size, size, name: name);
        key.HorizontalAlignment = HorizontalAlignment.Center; key.VerticalAlignment = VerticalAlignment.Center;
        return key;
    }

    /// <summary>As many buttons as were chosen, laid out so that they are as large as the room lets them; with names, if there is a place under them.</summary>
    private Action PowerWidget(Grid body)
    {
        var ids = PowerChosen;
        var (w, h) = _buildRoom is { } room ? (room.Width, room.Height) : SizeOf(_buildShape);
        if (h < 110) body.Margin = new Thickness(8, 4, 8, 4);
        w -= body.Margin.Left + body.Margin.Right; h -= body.Margin.Top + body.Margin.Bottom;
        const double under = 22;
        (int Cols, double Size, bool Named) best = default;
        for (int cols = 1; cols <= ids.Count; cols++)
        {
            double cw = w / cols, ch = h / Math.Ceiling(ids.Count / (double)cols);
            foreach (bool named in new[] { true, false })
            {
                double size = Math.Min(Math.Min(cw - 8, ch - (named ? under + 6 : 6)), 64);
                if (named && cw < 74 || size < 26) continue;
                if (size > best.Size + (best.Named && !named ? 12 : 0.5)) best = (cols, size, named);
            }
        }
        if (best.Cols == 0) best = (ids.Count, Math.Max(18, Math.Min(w / ids.Count - 4, h)), false);
        var grid = new UniformGrid { Columns = best.Cols };
        foreach (var id in ids)
        {
            var cell = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { PowerKey(id, best.Size) } };
            if (best.Named)
            {
                var name = W(ActionFace(id).Label, 10.5, FontWeights.SemiBold); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 7, 0, 0);
                cell.Children.Add(name);
            }
            grid.Children.Add(cell);
        }
        body.Children.Add(grid);
        return () => { };
    }

    // ---------------------------------------------------------------- the volume of each program

    private List<AudioService.AppSound> SoundsNow => Settings.ReadOnly ? [new(D("Яндекс Музыка", "Yandex Music"), 0.8f, false), new("Discord", 0.6f, false), new("chrome", 0.45f, true)] : _soundsNow;

    private Action MixerWidget(Grid body)
    {
        var accent = Acc(0x64, 0xD2, 0xFF);
        int room = MoreRows(_buildSize == WidgetSize.Large ? 7 : 3, 34);
        var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        body.Children.Add(new StackPanel { Children = { Caption("\uE767", L.T("Громкость программ"), accent), list } });
        var rows = new List<(string Name, TextBlock Icon, JellySlider Slider, TextBlock Value)>();
        string last = "-";
        bool filling = false;
        void Build(List<AudioService.AppSound> apps)
        {
            list.Children.Clear();
            rows.Clear();
            if (apps.Count == 0) { var none = W(L.T("Сейчас ничего не звучит"), 13, null, Dim); none.TextWrapping = TextWrapping.Wrap; list.Children.Add(none); }
            foreach (var app in apps)
            {
                string name = app.Name;
                var icon = Glyph("\uE767", 12);
                var mute = WKey(icon, null, null, () =>
                {
                    if (Settings.ReadOnly) return;
                    _audio.ToggleAppSoundMute(name);
                    _soundsNow = _soundsNow.Select(s => s.Name == name ? s with { Muted = !s.Muted } : s).ToList();
                    _soundSetAt[name] = Environment.TickCount64;
                    TickWidgets();
                }, 28, 28, name: L.T("Выключить или включить звук"));
                var label = W(ProgressWatcher.Friendly(name), 13); label.Width = 96; label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(9, 0, 8, 0);
                var value = W("", 11.5, null, Dim); value.Width = 34; value.TextAlignment = TextAlignment.Right; value.VerticalAlignment = VerticalAlignment.Center;
                var slider = new JellySlider { Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, CanDrag = () => !_widgetsEditing };
                slider.ValueChanged += (_, e) =>
                {
                    value.Text = $"{e.NewValue:0}%";
                    if (filling || Settings.ReadOnly) return;
                    _soundSetAt[name] = Environment.TickCount64;
                    _audio.SetAppVolume(name, (float)(e.NewValue / 100));
                };
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                DockPanel.SetDock(mute, Dock.Left); DockPanel.SetDock(label, Dock.Left); DockPanel.SetDock(value, Dock.Right);
                row.Children.Add(mute); row.Children.Add(label); row.Children.Add(value); row.Children.Add(slider);
                list.Children.Add(row);
                rows.Add((name, icon, slider, value));
            }
        }
        return () =>
        {
            var apps = SoundsNow.Take(room).ToList();
            var key = string.Join("|", apps.Select(a => a.Name));
            if (key != last) { last = key; Build(apps); }
            filling = true;
            foreach (var (name, icon, slider, _) in rows)
            {
                var a = apps.First(x => x.Name == name);
                icon.Text = a.Muted ? "\uE74F" : "\uE767";
                icon.Opacity = a.Muted ? 0.5 : 1;
                if (!slider.IsDragging && Environment.TickCount64 - _soundSetAt.GetValueOrDefault(name) > 2500) slider.Value = Math.Round(a.Volume * 100);
            }
            filling = false;
        };
    }

    // ---------------------------------------------------------------- where the sound goes

    private Action OutputWidget(Grid body)
    {
        var blue = Color.FromRgb(0x0A, 0x84, 0xFF);
        if (_buildSize == WidgetSize.Small)
        {
            var icon = Glyph("\uE7F5", 22, Brushes.White);
            var circle = WKey(icon, new SolidColorBrush(blue), null, () => _ = SwitchOutput(), 58, 58, name: L.T("Переключить вывод звука"));
            circle.HorizontalAlignment = HorizontalAlignment.Left; circle.VerticalAlignment = VerticalAlignment.Top;
            var name = W("", 14, FontWeights.SemiBold); name.TextWrapping = TextWrapping.Wrap; name.MaxHeight = 38;
            var more = W("", 11, null, Dim);
            body.Children.Add(circle);
            body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { name, more } });
            return () =>
            {
                var all = Settings.ReadOnly ? DemoOutputs() : _outputsNow;
                var now = all.FirstOrDefault(o => o.IsDefault);
                icon.Text = OutputGlyph(now);
                name.Text = now?.Name ?? L.T("Вывод звука");
                more.Text = AudioOutputs.Next(all) is { } next ? "→ " + next.Name : now == null ? "" : L.T("другого выхода нет");
            };
        }
        var accent = Acc(0x0A, 0x84, 0xFF);
        int room = MoreRows(_buildSize == WidgetSize.Large ? 8 : 4, 28);
        var list = new StackPanel { Margin = new Thickness(-6, 6, -6, 0) };
        body.Children.Add(new StackPanel { Children = { Caption("\uE7F5", L.T("Вывод звука"), accent), list } });
        string last = "-";
        return () =>
        {
            var all = Settings.ReadOnly ? DemoOutputs() : _outputsNow;
            var key = string.Join("|", all.Select(o => o.Id + o.IsDefault));
            if (key == last) return;
            last = key;
            list.Children.Clear();
            if (all.Count == 0) list.Children.Add(W("  " + L.T("Выходов звука нет"), 13, null, Dim));
            foreach (var one in all.OrderByDescending(o => o.IsDefault).Take(room))
            {
                var o = one;
                var icon = Glyph(OutputGlyph(o), 13, o.IsDefault ? accent : Dim); icon.Width = 26;
                var name = W(o.Name, 13, o.IsDefault ? FontWeights.SemiBold : null); name.VerticalAlignment = VerticalAlignment.Center;
                var row = new DockPanel();
                if (o.IsDefault) { var tick = Glyph("\uE73E", 12, accent); DockPanel.SetDock(tick, Dock.Right); row.Children.Add(tick); }
                row.Children.Add(icon); row.Children.Add(name);
                list.Children.Add(PressRow(row, () => { if (!o.IsDefault) _ = UseOutput(o); }, o.Name));
            }
        };
    }

    /// <summary>A line of a widget that is a button.</summary>
    private Border PressRow(UIElement content, Action press, string name)
    {
        var line = new Border { Child = content, CornerRadius = new CornerRadius(9), Padding = new Thickness(6, 5, 8, 5), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(line, name);
        line.MouseEnter += (_, _) => { if (!_widgetsEditing) line.SetResourceReference(Border.BackgroundProperty, "WFill"); };
        line.MouseLeave += (_, _) => line.Background = Brushes.Transparent;
        line.MouseLeftButtonDown += (_, e) => { if (!_widgetsEditing) e.Handled = true; };
        line.MouseLeftButtonUp += (_, e) => { if (_widgetsEditing) return; e.Handled = true; press(); };
        return line;
    }

    // ---------------------------------------------------------------- Discord and the microphone

    private Action DiscordWidget(Grid body)
    {
        var purple = Color.FromRgb(0x58, 0x65, 0xF2);
        bool small = _buildSize == WidgetSize.Small;
        var badgeIcon = Glyph("\uE7F6", 15, Brushes.White); badgeIcon.HorizontalAlignment = HorizontalAlignment.Center;
        var badge = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(purple), Child = badgeIcon };
        var state = W("", 11.5, null, Dim); state.TextWrapping = TextWrapping.Wrap; state.MaxHeight = 32;
        var words = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { W("Discord", 14, FontWeights.SemiBold), state } };
        var top = new DockPanel { VerticalAlignment = VerticalAlignment.Top, Children = { badge, words } };
        var micIcon = Glyph("\uE720", 15); var earIcon = Glyph("\uE7F6", 15);
        var micName = W("", 12.5, FontWeights.SemiBold); var earName = W("", 12.5, FontWeights.SemiBold);
        Border Key(TextBlock icon, TextBlock text, Action press, string name)
        {
            UIElement inside = icon;
            if (!small) { text.Margin = new Thickness(8, 0, 0, 0); text.VerticalAlignment = VerticalAlignment.Center; inside = Row(icon, text); }
            return WKey(inside, null, null, press, small ? 60 : double.NaN, small ? 48 : 42, small ? 24 : 21, name: name);
        }
        var mic = Key(micIcon, micName, () =>
        {
            if (Settings.ReadOnly) return;
            _audio.MicMuted = !(_audio.MicMuted ?? false);
            TickWidgets();
        }, L.T("Микрофон"));
        var ear = Key(earIcon, earName, () => { if (!Settings.ReadOnly) { _audio.ToggleAppMute("discord"); TickWidgets(); } }, L.T("Звук Discord"));
        var keys = new UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-3, 0, -3, 0) };
        foreach (var k in new[] { mic, ear }) { k.Margin = new Thickness(3, 0, 3, 0); keys.Children.Add(k); }
        body.Children.Add(top); body.Children.Add(keys);
        var red = Solid(0xFF, 0x45, 0x3A);
        void Paint(Border key, TextBlock icon, TextBlock text, bool off, bool there, string onGlyph, string offGlyph, string on, string offName)
        {
            icon.Text = off ? offGlyph : onGlyph;
            text.Text = off ? offName : on;
            if (off) { key.Background = red; icon.Foreground = text.Foreground = Brushes.White; }
            else { key.SetResourceReference(Border.BackgroundProperty, "WFill"); icon.SetResourceReference(TextBlock.ForegroundProperty, "WFg"); text.SetResourceReference(TextBlock.ForegroundProperty, "WFg"); }
            key.Opacity = there ? 1 : 0.4;
            key.IsHitTestVisible = there;
        }
        return () =>
        {
            var app = Settings.ReadOnly ? (Found: true, Muted: false, Peak: 0f) : _audio.AppState("discord");
            bool? muted = Settings.ReadOnly ? false : _audio.MicMuted;
            badge.Opacity = _discordInCall ? 1 : 0.55;
            state.Text = !_discordInCall ? app.Found ? small ? L.T("Не в канале") : L.T("Не в голосовом канале") : L.T("Не запущен")
                : _discordSpeaking ? small ? L.T("Кто-то говорит") : L.T("В канале · кто-то говорит") : small ? L.T("В канале") : L.T("В голосовом канале");
            Paint(mic, micIcon, micName, muted == true, muted != null, "\uE720", "\uEC54", L.T("Микрофон"), L.T("Выключен"));
            Paint(ear, earIcon, earName, app.Muted, app.Found, "\uE7F6", "\uE74F", L.T("Звук"), L.T("Без звука"));
        };
    }

    // ---------------------------------------------------------------- who listens, who looks

    private Action PrivacyWidget(Grid body)
    {
        bool small = _buildSize == WidgetSize.Small;
        var orange = Color.FromRgb(0xFF, 0x9F, 0x0A); var green = Color.FromRgb(0x30, 0xD1, 0x58);
        (StackPanel Part, Action<List<string>> Show) Part(string glyph, string name, Color color)
        {
            var icon = Glyph(glyph, 14); icon.HorizontalAlignment = HorizontalAlignment.Center;
            var dot = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Child = icon };
            var title = W(name, 12.5, FontWeights.SemiBold);
            var who = W("", 11.5, null, Dim); who.TextWrapping = TextWrapping.Wrap; who.MaxHeight = small ? 16 : 48;
            var head = new DockPanel();
            var words = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { title } };
            if (small) words.Children.Add(who);
            head.Children.Add(dot); head.Children.Add(words);
            var part = new StackPanel { Children = { head } };
            if (!small) { who.Margin = new Thickness(0, 8, 8, 0); part.Children.Add(who); }
            return (part, apps =>
            {
                bool on = apps.Count > 0;
                if (on) { dot.Background = new SolidColorBrush(color); icon.Foreground = Brushes.White; } else { dot.SetResourceReference(Border.BackgroundProperty, "WFill"); icon.SetResourceReference(TextBlock.ForegroundProperty, "WDim"); }
                who.Text = on ? string.Join(", ", apps) : L.T("никто");
                if (on) who.SetResourceReference(TextBlock.ForegroundProperty, "WFg"); else who.SetResourceReference(TextBlock.ForegroundProperty, "WDim");
            });
        }
        var (micPart, mic) = Part("\uE720", L.T("Микрофон"), orange);
        var (camPart, cam) = Part("\uE722", L.T("Камера"), green);
        if (small)
        {
            camPart.Margin = new Thickness(0, 14, 0, 0);
            body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { micPart, camPart } });
        }
        else
        {
            var both = new UniformGrid { Columns = 2, Margin = new Thickness(0, 14, 0, 0), Children = { micPart, camPart } };
            body.Children.Add(new StackPanel { Children = { Caption("\uE72E", L.T("Кто слушает и смотрит"), new SolidColorBrush(orange)), both } });
        }
        return () => { mic(_privacy.Mic.ToList()); cam(_privacy.Camera.ToList()); };
    }

    // ---------------------------------------------------------------- the charge of devices

    private static readonly List<HeadsetBattery.Reading> DemoDevices = [new("WH-1000XM5", 78, false, ""), new("MX Master 3S", 45, false, ""), new("Xbox Controller", 15, false, "")];

    private Action DevicesWidget(Grid body)
    {
        bool small = _buildSize == WidgetSize.Small;
        var accent = Acc(0x30, 0xD1, 0x58);
        var list = new StackPanel { Margin = new Thickness(0, small ? 8 : 12, 0, 0) };
        body.Children.Add(new StackPanel { Children = { Caption("\uE83F", small ? L.T("Заряд") : L.T("Заряд устройств"), accent), list } });
        int room = MoreRows(_buildSize == WidgetSize.Large ? 8 : 3, 36);
        string last = "-";
        return () =>
        {
            var all = Settings.ReadOnly ? DemoDevices : _devicesNow;
            var shown = (all ?? []).ToList();
            if (!Settings.ReadOnly && BatteryPercent() is >= 0 and var own) shown.Insert(0, new(L.T("Компьютер"), own, System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online, ""));
            var key = (all == null) + "|" + string.Join("|", shown.Select(r => r.Device + r.Percent + r.Charging));
            if (key == last) return;
            last = key;
            list.Children.Clear();
            if (shown.Count == 0)
            {
                var none = W(all == null ? L.T("Проверяю…") : small ? L.T("Никто не сообщает заряд") : L.T("Нет устройств, которые сообщают заряд. Здесь появятся наушники, мышь или геймпад по Bluetooth и устройства Logitech."), 12, null, Dim);
                none.TextWrapping = TextWrapping.Wrap;
                list.Children.Add(none);
            }
            foreach (var r in shown.Take(room))
            {
                var color = r.Percent <= 20 && !r.Charging ? Solid(0xFF, 0x45, 0x3A) : accent;
                var name = W(r.Device, 12.5); name.VerticalAlignment = VerticalAlignment.Center;
                var percent = W((r.Charging ? "⚡ " : "") + r.Percent + "%", 12.5, FontWeights.SemiBold, r.Percent <= 20 && !r.Charging ? color : null); percent.Margin = new Thickness(8, 0, 0, 0);
                var head = new DockPanel();
                DockPanel.SetDock(percent, Dock.Right);
                head.Children.Add(percent); head.Children.Add(name);
                var (track, fill) = Bar(4, color);
                track.Margin = new Thickness(0, 4, 0, small ? 9 : 11);
                track.SizeChanged += (_, _) => fill.Width = track.ActualWidth * r.Percent / 100.0;
                list.Children.Add(head); list.Children.Add(track);
            }
        };
    }

    // ---------------------------------------------------------------- temperatures and fans

    private Action TempsWidget(Grid body)
    {
        bool small = _buildSize == WidgetSize.Small;
        var accent = Acc(0xFF, 0x9F, 0x0A);
        (StackPanel Part, Action<double?, int?, bool> Show) Part(string name, Color color)
        {
            var title = W(name, 12, FontWeights.SemiBold, new SolidColorBrush(color));
            var temp = W("", small ? 26 : 36, FontWeights.Light, null, big: true); temp.Margin = new Thickness(0, small ? -3 : -2, 0, 0);
            var fan = W("", 11, null, Dim);
            return (new StackPanel { Children = { title, temp, fan } }, (t, f, seen) =>
            {
                temp.Text = t is { } c ? $"{c:0}°" : "—";
                if (t is > 85) temp.Foreground = Solid(0xFF, 0x6B, 0x5E); else temp.SetResourceReference(TextBlock.ForegroundProperty, "WFg");
                fan.Text = SensorLine(null, f, seen);
            });
        }
        var (cpuPart, cpu) = Part(L.T("Процессор"), CpuColor);
        var (gpuPart, gpu) = Part(L.T("Видеокарта"), GpuColor);
        var note = W("", 11, null, Dim); note.TextWrapping = TextWrapping.Wrap; note.VerticalAlignment = VerticalAlignment.Bottom;
        if (small)
        {
            gpuPart.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { cpuPart, gpuPart } });
        }
        else
        {
            body.Children.Add(new StackPanel { Children = { Caption("\uEC4A", L.T("Температуры и вентиляторы"), accent), new UniformGrid { Columns = 2, Margin = new Thickness(0, 12, 0, 0), Children = { cpuPart, gpuPart } } } });
            body.Children.Add(note);
        }
        return () =>
        {
            var s = Settings.ReadOnly ? new HardwareSensors.Reading(48, 1150, 41, 980, true) : _sensors;
            if (s?.GpuFan > 0) _gpuFanSeen = true;
            cpu(s?.CpuTemp, s?.CpuFan, true);
            gpu(s?.GpuTemp, s?.GpuFan, _gpuFanSeen || s?.FromMonitorApp == true);
            // Windows gives the processor's to nobody without a driver
            note.Text = s is { CpuTemp: null } ? L.T("Процессор — если запущен LibreHardwareMonitor") : "";
        };
    }

    // ---------------------------------------------------------------- the load of one part, across two cells

    /// <summary>2×1: the number, what else is known of it, and its last two minutes.</summary>
    private Action LoadMedium(string id, Grid body)
    {
        var kind = WidgetKinds.First(k => k.Id == id);
        var (color, series) = id switch
        {
            "gpu" => (GpuColor, _sysHistory.Gpu), "ram" => (RamColor, _sysHistory.Ram), "net" => (NetColor, _sysHistory.NetDown), _ => (CpuColor, _sysHistory.Cpu),
        };
        if (_buildAccent is { } own) color = own;
        var value = W("", 34, FontWeights.Light, null, big: true);
        var sub = W("", 11.5, FontWeights.SemiBold, Dim);
        var left = new StackPanel { Width = 118, Children = { Caption(kind.Icon, kind.Name, new SolidColorBrush(color)), value, sub } };
        value.Margin = new Thickness(0, 14, 0, 0);
        var graph = new Sparkline { Margin = new Thickness(12, 2, 0, 0) };
        var row = new DockPanel { Children = { left, graph } };
        body.Children.Add(row);
        return () =>
        {
            var st = StatsNow;
            var temps = Settings.ReadOnly ? new HardwareSensors.Reading(48, 1150, 41, 980, true) : _sensors;
            if (id == "net")
            {
                value.FontSize = 22;
                value.Text = Bytes(_netDown) + "/s";
                sub.Text = "↑ " + Bytes(_netUp) + "/s";
                var down = series.ToArray();
                graph.Show(down, Math.Max(64 * 1024, down.DefaultIfEmpty(0).Max()), color);
                return;
            }
            if (st == null) { value.Text = "—"; return; }
            (value.Text, sub.Text) = id switch
            {
                "gpu" => ($"{st.Gpu:0}%", SensorLine(temps?.GpuTemp, temps?.GpuFan, _gpuFanSeen) is { Length: > 0 } g ? g : st.GpuName),
                "ram" => ($"{st.Ram:0}%", L.F("{0:0.0} из {1:0} ГБ", st.RamUsedGb, st.RamTotalGb)),
                _ => ($"{st.Cpu:0}%", SensorLine(temps?.CpuTemp, temps?.CpuFan, true) is { Length: > 0 } c ? c : L.T("загрузка")),
            };
            graph.Show(series.ToArray(), 100, color);
        };
    }

    /// <summary>2×1: every drive, how full it is and what is left.</summary>
    private Action DisksWidget(Grid body)
    {
        var accent = Acc(0xFF, 0x9F, 0x0A);
        var list = new StackPanel { Margin = new Thickness(0, 9, 0, 0) };
        body.Children.Add(new StackPanel { Children = { Caption("\uEDA2", L.T("Диски"), accent), list } });
        int room = MoreRows(_buildSize == WidgetSize.Large ? 8 : 3, 34);
        List<(string Name, double Used, long Free)>? drives = null;
        bool busy = false;
        DateTime at = default;
        string last = "-";
        return () =>
        {
            if (!busy && DateTime.Now - at > TimeSpan.FromSeconds(20))
            {
                // a sleeping or a network drive takes its time: aside
                busy = true; at = DateTime.Now;
                _ = Task.Run(() => DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0)
                    .Select(d => (d.Name.TrimEnd('\\'), (d.TotalSize - d.AvailableFreeSpace) / (double)d.TotalSize, d.AvailableFreeSpace)).ToList())
                    .ContinueWith(t => Dispatcher.BeginInvoke(() => { busy = false; if (!t.IsFaulted) drives = t.Result; }));
            }
            if (drives == null) return;
            var key = string.Join("|", drives.Select(d => $"{d.Name}{d.Used:0.000}"));
            if (key == last) return;
            last = key;
            list.Children.Clear();
            foreach (var (name, used, free) in drives.Take(room))
            {
                var left = W(L.F("{0} свободно", Bytes(free)), 11.5, null, Dim); left.Margin = new Thickness(8, 0, 0, 0);
                var head = new DockPanel();
                DockPanel.SetDock(left, Dock.Right);
                head.Children.Add(left); head.Children.Add(W(name, 12.5, FontWeights.SemiBold));
                var (track, fill) = Bar(4, used > 0.92 ? Solid(0xFF, 0x45, 0x3A) : accent);
                track.Margin = new Thickness(0, 4, 0, 9);
                track.SizeChanged += (_, _) => fill.Width = track.ActualWidth * used;
                list.Children.Add(head); list.Children.Add(track);
            }
        };
    }
}
