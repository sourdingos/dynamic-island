using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: how things move, as the user likes it: how fast the island opens and goes from page to page, how far it swings past its
/// size, and how many times a second what lives on the folded capsule is drawn (the character, the live background, the
/// decorations, the music's waves), with what that costs measured on this very computer.
/// </summary>
public partial class MainWindow
{
    // ---------------------------------------------------------------- the capsule's own beat

    private bool _beating;
    private TimeSpan _beatLast;

    /// <summary>How many times a second the folded capsule is drawn: 0 is the usual (10–15), <see cref="AsTheScreen"/> every frame of the screen.</summary>
    private int CapsuleRate => _settings.CapsuleFps switch { <= 0 => 0, < 45 => 30, < 200 => 60, _ => AsTheScreen };
    private const int AsTheScreen = 1000;

    /// <summary>Something on the folded capsule moves by itself, and somebody can see it.</summary>
    private bool CapsuleAlive => _mode == Mode.Compact && !_hidden && !_fullscreenHidden && !_gameMode && IsVisible
        && (_settings.Character != "none" || _seasonPace > 0 && Season.Kind != "liquid" || _garlandShown && Garland.Moves && !Garland.GlowElsewhere);

    /// <summary>
    /// The usual beat is a timer, about thirty times a second, and only every second or third one draws. A finer one goes with the
    /// frames of the screen, every so many of them, so that its steps are even. From the gaze loop.
    /// </summary>
    private void SyncBeat()
    {
        bool want = CapsuleRate > 0 && CapsuleAlive;
        if (want == _beating) return;
        _beating = want;
        _beatLast = TimeSpan.Zero;
        if (want) CompositionTarget.Rendering += CapsuleBeat; else CompositionTarget.Rendering -= CapsuleBeat;
    }

    private void CapsuleBeat(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_beatLast == TimeSpan.Zero) _beatLast = now;
        double dt = (now - _beatLast).TotalSeconds;
        if (dt <= 0 || !Due(dt, CapsuleRate)) return;
        _beatLast = now;
        if (!CapsuleAlive) { SyncBeat(); return; }
        if (Morphing && !(_w.IsSettled && _h.IsSettled)) return;   // on its way somewhere: every frame goes to that
        dt = Math.Min(dt, 0.15);
        Measure("capsule's beat", () =>
        {
            Native.GetCursorPos(out var cursor);
            if (_fakeCursor is Native.POINT fake) cursor = fake;
            DriveCharacter(Character, cursor, MoodNow, dt);
            if (_seasonPace > 0 && !Season.Still) SeasonTick();
            if (_garlandShown && Garland.Moves && !Garland.GlowElsewhere && !Garland.Still) { _garlandLast = DateTime.UtcNow; Garland.Step(dt * GarlandPace); }
        });
    }

    /// <summary>Is it time for the next of so many frames a second? A little before its time counts: the screen's next frame would be late for it.</summary>
    internal static bool Due(double since, int rate) => rate >= AsTheScreen || rate <= 0 || since >= 1.0 / rate - 0.0035;

    /// <summary>
    /// The capsule stands still but for its waves (music plays): they need no more frames than the rest of it is given. With a fast
    /// screen that is half of the work and more.
    /// </summary>
    private bool WavesMayWait(TimeSpan now) => _onlyWaves && _lastFrame != TimeSpan.Zero && !Due((now - _lastFrame).TotalSeconds, CapsuleRate == 0 ? 60 : CapsuleRate);
    private bool _onlyWaves;

    // ---------------------------------------------------------------- what the folded capsule costs, measured here

    private double _capsuleLoad = -1;      // percent of the whole processor
    private (long At, TimeSpan Cpu, int Rate)? _loadFrom;

    /// <summary>Once a second: while the island is folded and left alone, how much of the processor the program takes, over ten seconds at a time.</summary>
    private void MeasureCapsule()
    {
        if (_mode != Mode.Compact || _hidden || _fullscreenHidden || Island.IsMouseOver) { _loadFrom = null; return; }
        long now = Stopwatch.GetTimestamp();
        if (_loadFrom is { } from && from.Rate == CapsuleRate)
        {
            double s = Stopwatch.GetElapsedTime(from.At, now).TotalSeconds;
            if (s < 10) return;
            var cpu = OwnCpu();
            double load = (cpu - from.Cpu).TotalSeconds / s / Environment.ProcessorCount * 100;
            _capsuleLoad = _capsuleLoad < 0 || _loadRate != CapsuleRate ? load : _capsuleLoad * 0.6 + load * 0.4;
            _loadRate = CapsuleRate;
            _loadFrom = (now, cpu, CapsuleRate);
            return;
        }
        _loadFrom = (now, OwnCpu(), CapsuleRate);
    }
    private int _loadRate;

    private static TimeSpan OwnCpu() { using var me = Process.GetCurrentProcess(); return me.TotalProcessorTime; }

    // ---------------------------------------------------------------- Settings → Appearance → Animation

    /// <summary>The level of motion was changed beside these rows.</summary>
    private Action? MotionChosen;

    private void BuildPace()
    {
        var bounce = SettingsSlider(L.T("Упругость"), 0, 100, 5, () => _settings.AnimationBounce, v => { _settings.AnimationBounce = v; ApplyMotionLevel(); }, v => v == 0 ? L.T("без отскока") : v + "%");
        var speed = SettingsSlider(L.T("Скорость"), 50, 250, 10, () => _settings.AnimationSpeed, v => { _settings.AnimationSpeed = v; ApplyMotionLevel(); }, v => v == 100 ? L.T("обычная") : L.F("{0} от обычной", (v / 100.0).ToString("0.0", CultureInfo.CurrentCulture) + "×"));
        var look = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Посмотреть, как открывается"), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
        look.Click += (_, _) => _ = ShowPace();
        var said = SettingsHint("");
        said.Margin = new Thickness(0, 0, 0, 6);
        var load = SettingsHint("");
        void Tell()
        {
            bounce.Visibility = Services.Motion.Calm ? Visibility.Collapsed : Visibility.Visible;
            speed.Visibility = look.Visibility = Services.Motion.Reduced ? Visibility.Collapsed : Visibility.Visible;
            said.Text = CapsuleRate switch
            {
                0 => L.T("Персонаж, живой фон, украшения и волны музыки на свёрнутом острове. Обычно хватает 10–15 кадров в секунду: так остров берёт меньше всего."),
                30 => L.T("Движения на капсуле заметно плавнее. Процессора это берёт больше обычного: примерно на четверть, а с живым фоном или украшениями раза в полтора."),
                60 => L.T("Внимание: остров берёт больше процессора, чем обычно: примерно в полтора раза, а пока на капсуле движется живой фон, украшения или волны музыки, в два с половиной. На ноутбуке быстрее сядет батарея."),
                _ => L.F("Внимание: это самый дорогой вариант. На капсуле рисуется каждый кадр экрана (у вашего {0} в секунду): на экране 60 Гц это то же, что «60 кадров», на более быстром ещё дороже. На ноутбуке быстрее сядет батарея.", ScreenRate()),
            };
            load.Text = _capsuleLoad < 0 || _loadRate != CapsuleRate ? L.T("Сколько это берёт на вашем компьютере, появится здесь, когда остров побудет свёрнутым полминуты.")
                : L.F("Сейчас свёрнутый остров берёт {0} процессора.", _capsuleLoad.ToString(_capsuleLoad < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + "%");
        }
        var rate = SettingsChoice(L.T("Плавность на капсуле"), "CapsuleFps", [("0", L.T("Обычная")), ("30", L.T("30 кадров")), ("60", L.T("60 кадров")), ("1000", L.T("Как у экрана"))],
            () => CapsuleRate.ToString(CultureInfo.InvariantCulture), v => { _settings.CapsuleFps = int.Parse(v, CultureInfo.InvariantCulture); Views.CharacterView.CalmRate = CalmRate; SyncBeat(); Tell(); });
        var name = (TextBlock)((DockPanel)rate).Children[0];
        name.Width = double.NaN;
        name.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(name, Dock.Top);   // over its choices: beside them they'd take two lines
        foreach (var row in new UIElement[] { speed, bounce, look, rate, said, load }) PaceHost.Children.Add(row);
        MotionChosen = Tell;
        PaceHost.IsVisibleChanged += (_, _) => { if (PaceHost.IsVisible) Tell(); };
        Tell();
    }

    /// <summary>How many times a second a calm character is drawn (it breathes slowly).</summary>
    private double CalmRate => CapsuleRate == 0 ? 15 : CapsuleRate;

    private int ScreenRate()
    {
        var dm = new DevMode { dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf<DevMode>() };
        var screen = System.Windows.Forms.Screen.FromHandle(_hwnd);
        return EnumDisplaySettings(screen.DeviceName, -1, ref dm) && dm.dmDisplayFrequency > 1 ? dm.dmDisplayFrequency : 60;
    }

    /// <summary>The island folds and opens again, for whoever is choosing how it does that.</summary>
    private async Task ShowPace()
    {
        bool pinned = _pinnedOpen;
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay((int)Services.Motion.Paced(700) + 350);
        _pinnedOpen = pinned;
        if (_mode == Mode.Compact && !_hidden) Expand();
    }
}
