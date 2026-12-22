using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: any time for the timer, to the second, picked on drums — on its tab, on its widgets of every size, in the clock's
/// timer. What was picked last is offered again. At the end it rings with a card: stop, a minute more, the same again.
/// </summary>
public partial class MainWindow
{
    private static readonly Color TimerOrange = Color.FromRgb(0xFF, 0x9F, 0x0A);

    /// <summary>The time offered: the one picked last.</summary>
    private TimeSpan TimerPicked
    {
        get => TimeSpan.FromSeconds(Math.Clamp(_settings.TimerSeconds, 0, 24 * 3600 - 1));
        set
        {
            if (value == TimerPicked) return;
            _settings.TimerSeconds = (int)value.TotalSeconds;
            _settings.SaveSoon();
            if (_timer.Kind == TimerKind.Timer && !_timer.Active) _timer.SetDuration(value);
            TimerPickChanged?.Invoke();
        }
    }

    /// <summary>Picked on one of them: the others (the tab, a widget on Home, one on the desktop) show it too.</summary>
    private event Action? TimerPickChanged;

    private void StartPickedTimer()
    {
        if (TimerPicked <= TimeSpan.Zero) return;
        StartQuickTimer(TimerPicked);
    }

    private void PauseOrGoOn()
    {
        if (_timer.Running) _timer.Pause();
        else { _timer.Start(); PomodoroFocusOn(); }
        RenderTimer();
    }

    private void ClearTimer()
    {
        _timer.Reset();
        PomodoroFocusOff();
        if (_timer.Kind == TimerKind.Timer) _timer.SetDuration(TimerPicked);
        RenderTimer();
    }

    private void MoreTime(int minutes)
    {
        _timer.Add(TimeSpan.FromMinutes(minutes));
        RenderTimer();
    }

    /// <summary>The countdown is over: it rings until it is answered. A pomodoro only says what comes now.</summary>
    private void TimerRang(string title, string text)
    {
        var accent = new SolidColorBrush(TimerOrange);
        if (_timer.Kind == TimerKind.Pomodoro)
        {
            Chime("pomodoro");
            ShowToast("\uE916", title, text, () => OpenTab(TabTimer), accent, ms: 8000, keep: true);
            return;
        }
        var same = _timer.Duration;
        _timer.SetDuration(TimerPicked);
        // it may wait for a while: when it was, too
        RingWithCard("timer", AboutTimer, "\uE916", accent, title, text + " · " + DateTime.Now.ToString("HH:mm"), () => OpenTab(TabTimer), sounds: true,
            (L.T("Стоп"), () => { }), (L.T("+1 мин"), () => StartQuickTimer(TimeSpan.FromMinutes(1))), (L.T("Ещё раз"), () => StartQuickTimer(same)));
    }

    // ---------------------------------------------------------------- the timer's tab

    private DurationPicker? _timerPick;
    private bool _timerPageActive;

    private void InitTimerPick()
    {
        _timerPick = new DurationPicker(30) { Value = TimerPicked, HorizontalAlignment = HorizontalAlignment.Left };
        _timerPick.Changed += v => { TimerPicked = v; UpdateTimerPage(); };
        _timerPick.Entered += () => { if (!_timer.Active) StartPickedTimer(); };
        TimerPickChanged += () => { if (_timerPick.Value != TimerPicked) _timerPick.Value = TimerPicked; };
        TimerCustomRow.Children.Add(_timerPick);
        foreach (int m in new[] { 1, 5, 10 })
        {
            var b = new Button { Style = (Style)FindResource("Pill"), Content = L.F("+{0} мин", m), Padding = new Thickness(13, 6, 13, 6), Margin = new Thickness(0, 0, 6, 0) };
            b.Click += (_, _) => MoreTime(m);
            TimerMoreRow.Children.Add(b);
        }
        if (_timer.Kind == TimerKind.Timer && !_timer.Active) _timer.SetDuration(TimerPicked);
    }

    // ---------------------------------------------------------------- the widgets

    /// <summary>
    /// The timer on a card: the drums while nothing runs, a ring with what is left while it does. digits: of the drums;
    /// ring: how wide it is. Any kind that runs is shown (a pomodoro, the stopwatch).
    /// </summary>
    private (Grid Face, Action Update) TimerFace(double digits, double ring)
    {
        var pick = new DurationPicker(digits, "WFg", "WDim", "WFill", longNames: false) { Value = TimerPicked, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        pick.Changed += v => { TimerPicked = v; TickWidgets(); };
        pick.Entered += StartPickedTimer;
        Action follow = () => { if (pick.Value != TimerPicked) pick.Value = TimerPicked; };
        pick.IsVisibleChanged += (_, _) => { TimerPickChanged -= follow; if (pick.IsVisible) { follow(); TimerPickChanged += follow; } };

        var (gauge, set) = RingGauge(ring, Math.Max(5, ring / 16), AccC(TimerOrange));
        gauge.HorizontalAlignment = HorizontalAlignment.Center;
        gauge.VerticalAlignment = VerticalAlignment.Center;
        var time = W("", ring / 4.3, FontWeights.Light, null, big: true); time.HorizontalAlignment = HorizontalAlignment.Center;
        var ends = W("", Math.Max(9, ring / 11.5), FontWeights.SemiBold, Dim); ends.HorizontalAlignment = HorizontalAlignment.Center;
        gauge.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { time, ends } });
        var face = new Grid { Children = { pick, gauge } };
        return (face, () =>
        {
            bool on = _timer.Active;
            pick.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            gauge.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on) return;
            time.Text = _timer.Display;
            // when it rings; for a pomodoro, what it is now
            ends.Text = _timer.Kind == TimerKind.Timer && _timer.Running ? (DateTime.Now + _timer.Remaining).ToString("HH:mm") : _timer.Phase;
            set(Math.Max(0.01, _timer.Progress));
        });
    }

    /// <summary>The buttons of a running one: pause, a minute more, away with it.</summary>
    private (StackPanel Row, Action Update) TimerKeys(double size)
    {
        var play = Glyph("\uE769", size * 0.4);
        var orange = new SolidColorBrush(Color.FromArgb(0x60, TimerOrange.R, TimerOrange.G, TimerOrange.B));
        var pause = WKey(play, orange, null, PauseOrGoOn, size, size, name: L.T("Пауза или дальше"));
        var more = WKey(W("+1", size * 0.36, FontWeights.SemiBold), null, null, () => MoreTime(1), size, size, name: L.T("Ещё минута"));
        var off = WKey(Glyph("\uE711", size * 0.34), null, null, ClearTimer, size, size, name: L.T("Сбросить"));
        more.Margin = new Thickness(6, 0, 6, 0);
        var row = Row(pause, more, off);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        return (row, () =>
        {
            play.Text = _timer.Running ? "\uE769" : "\uE768";
            more.Visibility = _timer.Kind == TimerKind.Timer ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    private Border TimerGo(double height)
    {
        var go = WKey(Row(Glyph("\uE768", 12, Brushes.White), new TextBlock { Text = L.T("Старт"), FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Margin = new Thickness(7, 0, 0, 0) }),
            new SolidColorBrush(AccC(TimerOrange)), Brushes.White, StartPickedTimer, double.NaN, height, height / 2, name: L.T("Запустить таймер"));
        foreach (var t in ((StackPanel)go.Tag).Children.OfType<TextBlock>()) t.VerticalAlignment = VerticalAlignment.Center;
        return go;
    }

    private Action TimerWidget(Grid body) => _buildSize == WidgetSize.Medium ? TimerMedium(body) : TimerSmall(body);

    /// <summary>1×1: the drums and "start"; running: the ring with its buttons.</summary>
    private Action TimerSmall(Grid body)
    {
        var (face, update) = TimerFace(20, 86);
        face.VerticalAlignment = VerticalAlignment.Top;
        face.Margin = new Thickness(-6, -4, -6, 0);
        var go = TimerGo(32);
        var (keys, keysNow) = TimerKeys(32);
        go.VerticalAlignment = keys.VerticalAlignment = VerticalAlignment.Bottom;
        body.Children.Add(face); body.Children.Add(go); body.Children.Add(keys);
        return () =>
        {
            update(); keysNow();
            ShowGo(go, keys);
        };
    }

    /// <summary>"Start" while nothing runs (faint with no time picked), the running one's buttons while it does.</summary>
    private void ShowGo(Border go, FrameworkElement keys)
    {
        go.Visibility = _timer.Active ? Visibility.Collapsed : Visibility.Visible;
        go.Opacity = TimerPicked > TimeSpan.Zero ? 1 : 0.4;
        keys.Visibility = _timer.Active ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>2×1: the drums, ready times and "start" beside them; running: the ring, and more buttons.</summary>
    private Action TimerMedium(Grid body)
    {
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        var (face, update) = TimerFace(23, 122);
        face.MinWidth = 134;
        var go = TimerGo(36);
        go.VerticalAlignment = VerticalAlignment.Bottom;
        var presets = new UniformGrid { Columns = 3, VerticalAlignment = VerticalAlignment.Top };
        foreach (int m in new[] { 1, 3, 5, 10, 15, 30 })
        {
            var p = Pill(L.F("{0} мин", m), () => StartQuickTimer(TimeSpan.FromMinutes(m)), null, double.NaN, 34);
            p.Margin = new Thickness(2, 0, 2, 5);
            p.Padding = new Thickness(0);
            presets.Children.Add(p);
        }
        var right = new Grid { Margin = new Thickness(18, 0, 0, 0), Children = { presets, go } };
        Grid.SetColumn(right, 1);
        var (keys, keysNow) = TimerKeys(44);
        keys.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(keys, 1);
        body.Children.Add(face); body.Children.Add(right); body.Children.Add(keys);
        return () =>
        {
            update(); keysNow();
            ShowGo(go, keys);
            right.Visibility = go.Visibility;
        };
    }

    /// <summary>The timer in the clock's own tab and opened from its widget: large drums, ready times under them.</summary>
    private Action TimerLarge(Grid body, bool caption)
    {
        var (face, update) = TimerFace(30, 150);
        face.Height = 152;
        var go = TimerGo(40);
        var (keys, keysNow) = TimerKeys(42);
        var presets = new UniformGrid { Columns = 4, Margin = new Thickness(0, 12, 0, 0) };
        foreach (int m in new[] { 1, 3, 5, 10, 15, 25, 45, 60 })
        {
            var p = Pill(m < 60 ? L.F("{0} мин", m) : L.T("1 ч"), () => StartQuickTimer(TimeSpan.FromMinutes(m)), null, double.NaN, 32);
            p.Margin = new Thickness(3);
            p.Padding = new Thickness(0);
            presets.Children.Add(p);
        }
        var s = new StackPanel();
        if (caption) s.Children.Add(Caption("\uE916", L.T("Таймер"), new SolidColorBrush(TimerOrange)));
        face.Margin = new Thickness(0, caption ? 6 : 0, 0, 10);
        go.Margin = new Thickness(3, 0, 3, 0);
        s.Children.Add(face); s.Children.Add(go); s.Children.Add(keys); s.Children.Add(presets);
        body.Children.Add(s);
        return () =>
        {
            update(); keysNow();
            ShowGo(go, keys);
        };
    }
}
