using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: what sounds and how. Each kind of event has a sound of its own, its length, or none (Settings → Notifications).
/// A finished timer and a reminder ring until they are answered: a card with buttons under the island, for as long as chosen.
/// </summary>
public partial class MainWindow
{
    /// <summary>What can sound: its name, what is said of it, its sound and how long it rings (seconds; 0: once) unless chosen otherwise.</summary>
    private static readonly (string Kind, string Name, string About, string Sound, int Seconds)[] SoundKinds =
    [
        ("timer", L.T("Таймер"), L.T("Звенит, пока не выключите"), "chime", 30),
        ("pomodoro", L.T("Помодоро"), L.T("Пора отдохнуть или за работу"), "marimba", 0),
        ("reminder", L.T("Напоминания"), L.T("Звенит, пока не ответите"), "bell", 10),
        ("event", L.T("События календаря"), L.T("Когда событие начинается"), "bell", 0),
        ("message", L.T("Сообщения из программ"), L.T("Telegram, Discord и другие уже звучат сами"), "", 0),
        ("important", L.T("Важные сообщения"), L.T("Те, где есть ваши важные слова"), "crystal", 0),
        ("done", L.T("Загрузки и готовые задания"), L.T("Файл скачан, копирование закончено"), "drop", 0),
        ("alarm", L.T("Будильник"), L.T("Звенит минуту, даже если все звуки выключены"), "windows", 60),
    ];

    private string SoundOf(string kind) => _settings.SoundOf.TryGetValue(kind, out var s) ? s : SoundKinds.First(k => k.Kind == kind).Sound;
    private int SecondsOf(string kind) => _settings.SoundSeconds.TryGetValue(kind, out var s) ? s : SoundKinds.First(k => k.Kind == kind).Seconds;
    private double SoundVolume => Math.Clamp(_settings.SoundVolume, 0, 100) / 100.0 * (QuietNight ? 0.35 : 1);

    /// <summary>What rings until it is answered.</summary>
    private Signals.Ringing? _ring;

    /// <summary>The sound of an event, once.</summary>
    private void Chime(string kind)
    {
        if (!_settings.Sounds || _ring?.Playing == true) return;   // something rings already: that is heard
        Signals.Play(SoundOf(kind), SoundVolume);
    }

    /// <summary>It rings for its time, over the music if so chosen.</summary>
    private void Ring(string kind)
    {
        StopRing();
        if (!_settings.Sounds && kind != "alarm") return;
        int seconds = SecondsOf(kind);
        _ring = Signals.Play(SoundOf(kind), SoundVolume, seconds, over: _settings.SoundOver && seconds > 0);
    }

    private void StopRing()
    {
        _ring?.Stop();
        _ring = null;
    }

    // ---------------------------------------------------------------- a card to answer

    private Views.SideToast? _ringCard;
    private Views.NotificationStack.Item? _ringKept;

    /// <summary>
    /// Something that is to be answered: it rings, and a card with its buttons stands under the island (or at the top of the
    /// screen while the island is put away). Nobody there: it goes quiet by itself and stays among Home's notices.
    /// </summary>
    private void RingWithCard(string kind, string glyph, Brush badge, string title, string? text, Action? open, params (string Label, Action Do)[] buttons)
    {
        if (_ringCard == null)
        {
            _ringCard = new Views.SideToast { HideFromCapture = HideFromCapture };
            _ringCard.Gone += StopRing;   // answered (a button, a click) or its time is over: quiet
        }
        _ringKept = new(glyph, badge, title, text, DateTime.Now, open);
        var kept = _ringKept;
        HomeMissed.Add(kept);
        void Seen() => HomeMissed.Forget(kept);
        Ring(kind);
        int ms = Math.Max(12, SecondsOf(kind)) * 1000 + 4000;
        _ringCard.Show(AlarmCardPlace(), glyph, badge, title, text, () => { Seen(); open?.Invoke(); }, ms,
            buttons.Select(b => (b.Label, (Action)(() => { Seen(); b.Do(); }))).ToList(), under: true, sticky: true);
        Character.Cheer();
        MenuBuddy.Cheer();
        PulseGlow(badge is SolidColorBrush sb ? sb.Color : Color.FromRgb(0x0A, 0x84, 0xFF));
    }

    // ---------------------------------------------------------------- Settings → Notifications → Sounds

    private static string SoundName(string sound) =>
        sound.Length == 0 ? L.T("Без звука") : Path.IsPathRooted(sound) ? Path.GetFileNameWithoutExtension(sound) : Signals.Sounds.FirstOrDefault(s => s.Id == sound).Name ?? sound;

    private static readonly (int Seconds, string Name)[] SoundLengths =
        [(0, L.T("Один раз")), (5, L.T("5 секунд")), (10, L.T("10 секунд")), (30, L.T("30 секунд")), (60, L.T("Минуту")), (300, L.T("5 минут"))];

    private Border SoundsTile()
    {
        var rows = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        Signals.Ringing? heard = null;   // what is being listened to
        string hearing = "";

        void Hear(string kind, Button? play)
        {
            bool again = heard?.Playing == true && hearing == kind;
            heard?.Stop();
            if (again) return;
            hearing = kind;
            heard = Signals.Play(SoundOf(kind), Math.Max(SoundVolume, 0.05));
        }

        foreach (var (kind, name, about, _, _) in SoundKinds)
        {
            var label = new TextBlock { Text = name, FontSize = 13 };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var sub = new TextBlock { Text = about, Style = (Style)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap };
            var pick = new Button { Style = (Style)FindResource("Pill"), Padding = new Thickness(12, 6, 12, 6), VerticalAlignment = VerticalAlignment.Center };
            var play = new Button { Style = (Style)FindResource("IconButton"), Content = "\uE768", Width = 30, Height = 30, FontSize = 12, ToolTip = L.T("Послушать"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(play, L.T("Послушать") + ": " + name);
            void Show()
            {
                string sound = SoundOf(kind);
                int secs = SecondsOf(kind);
                pick.Content = SoundName(sound) + (sound.Length > 0 && secs > 0 ? " · " + L.F(secs < 60 ? "{0} с" : "{0} мин", secs < 60 ? secs : secs / 60) : "") + "  ▾";
                play.IsEnabled = sound.Length > 0;
                play.Opacity = sound.Length > 0 ? 1 : 0.3;
            }
            pick.Click += (_, _) => SoundMenu(kind, pick, () => { Show(); _settings.Save(); }, () => Hear(kind, null));
            play.Click += (_, _) => Hear(kind, play);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(play, Dock.Right); DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(play); row.Children.Add(pick);
            row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), Children = { label, sub } });
            row.IsVisibleChanged += (_, _) => { if (row.IsVisible) Show(); else heard?.Stop(); };
            Show();
            rows.Children.Add(row);
        }

        var all = SettingsSwitch(L.T("Звуки острова"), () => _settings.Sounds, v => { _settings.Sounds = v; if (!v) StopRing(); });
        return SettingsTile(L.T("ЗВУКИ"), all,
            SettingsSlider(L.T("Громкость сигналов"), 10, 100, 5, () => _settings.SoundVolume, v => _settings.SoundVolume = v, v => v + "%"),
            SettingsSwitch(L.T("Приглушать музыку, пока звенит таймер или напоминание"), () => _settings.SoundOver, v => _settings.SoundOver = v),
            rows,
            SettingsHint(L.T("Нажмите на название звука, чтобы выбрать другой, свой файл или «Без звука».")));
    }

    /// <summary>The sounds to choose from, how long it rings, the user's own file.</summary>
    private void SoundMenu(string kind, FrameworkElement at, Action changed, Action hear)
    {
        var menu = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        MenuItem Item(string text, bool on, Action pick)
        {
            var i = new MenuItem { Header = new TextBlock { Text = text }, IsCheckable = true, IsChecked = on };
            i.Click += (_, _) => pick();
            menu.Items.Add(i);
            return i;
        }
        string now = SoundOf(kind);
        void Take(string sound) { _settings.SoundOf[kind] = sound; changed(); if (sound.Length > 0) hear(); }
        if (kind != "alarm") Item(L.T("Без звука"), now.Length == 0, () => Take(""));   // an alarm without a sound is no alarm
        foreach (var (id, name) in Signals.Sounds) { var sound = id; Item(name, now == id, () => Take(sound)); }
        bool own = Path.IsPathRooted(now);
        Item(own ? L.F("Свой файл: {0}", Path.GetFileName(now)) : L.T("Свой файл…"), own, () =>
        {
            if (PickPath(folder: false, L.T("Звук: mp3, wav, m4a…"), L.T("Звуки") + "|*.mp3;*.wav;*.m4a;*.aac;*.wma;*.flac;*.ogg") is { } file) Take(file);
        });
        if (SoundKinds.First(k => k.Kind == kind).Seconds > 0 && kind != "alarm")
        {
            menu.Items.Add(new Separator());
            foreach (var (secs, name) in SoundLengths) { int s = secs; Item(name, SecondsOf(kind) == s, () => { _settings.SoundSeconds[kind] = s; changed(); }); }
        }
        menu.IsOpen = true;
    }
}
