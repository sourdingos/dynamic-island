using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>What moves inside the island: the animated season themes and (own) the backgrounds chosen for any theme. It runs only while it can be seen.</summary>
public partial class MainWindow
{
    private DateTime _seasonLast;
    /// <summary>How often the scene moves (seconds; 0: it doesn't).</summary>
    private double _seasonPace;

    /// <summary>The user's own choice, or what the theme has.</summary>
    private string SceneKind => _settings.Backdrop switch { "" => _settings.Scene ?? "", "none" => _settings.Scene == "liquid" ? "liquid" : "", var own => own };

    /// <summary>Show the scene chosen or the theme's (or none), and start / stop its animation.</summary>
    private void ApplyScene()
    {
        var kind = SceneKind;
        if (!Views.SeasonView.Known(kind)) kind = "";
        Season.Kind = kind;
        Season.Rim = _settings.Scene == "liquid";
        Season.Visibility = kind.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        LookOfScene();
        // liquid glass: the tiles become clear glass with a bright upper rim, so the colours show through them
        ApplyTheme();
        if (IsLoaded) RefreshLookControls();
        _seasonLast = DateTime.UtcNow;
        _seasonPace = kind.Length > 0 ? 0.033 : 0;
        if (Views.SeasonView.GameScenes.Contains(kind)) _ = SceneAhead(kind);
        SeasonTick();
    }

    /// <summary>How much of it is seen, how fast it goes and its colours: the user's for a background they chose, a theme's scene is as it was made.</summary>
    private void LookOfScene()
    {
        bool chosen = _settings.Backdrop.Length > 0 && Season.Kind != "liquid";
        Season.Opacity = chosen ? Math.Clamp(_settings.BackdropSeen, 10, 100) / 100.0 : 1;
        Season.Pace = chosen ? Math.Clamp(_settings.BackdropPace, 10, 300) / 100.0 : 1;
        TintScene();
    }

    /// <summary>The colours of the backgrounds made of colour alone: the cover's while there is a song.</summary>
    private void TintScene()
    {
        if (!Views.SeasonView.Tinted(Season.Kind)) return;
        Season.Palette = _settings.BackdropColor switch
        {
            "accent" => ColorTools.Kin(AccentNow),
            "" when _albumColor is { } cover => ColorTools.Kin(cover),
            _ => Views.SeasonView.OwnPalette,
        };
    }

    /// <summary>
    /// With every beat of the island (UpdateGaze: the character moves in it too): is the scene due? With a clock of its own it made
    /// the island be drawn twice as often as either needs, and every time the whole of it is copied to the screen.
    /// </summary>
    private void SeasonBeat()
    {
        if (_seasonPace <= 0 || _beating || _mode == Mode.Compact && _gazeTicks % BeatEvery != 0) return;
        if ((DateTime.UtcNow - _seasonLast).TotalSeconds >= _seasonPace * 0.75) Measure("season scene", SeasonTick);
    }

    /// <summary>Folded, only every second or third beat moves anything: the character and the scene in the same one.</summary>
    private int BeatEvery => _seasonPace > 0 && !Season.Slow && Season.Kind != "liquid" ? 2 : 3;

    private void SeasonTick()
    {
        if (Season.Kind.Length == 0) { _seasonPace = 0; return; }
        var now = DateTime.UtcNow;
        double dt = (now - _seasonLast).TotalSeconds;
        _seasonLast = now;
        bool folded = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        if (Morphing && _w.IsSettled && _h.IsSettled) return;   // pressed or carried about: it waits, every frame goes to that
        // nobody sees it: hidden, over a game or full-screen app — don't spend anything on it
        if (_hidden || _fullscreenHidden || _gameMode || !IsVisible) return;
        if (Lite)
        {
            // light graphics: a still picture of it, drawn again only when the island is folded or opened (its size draws it by itself)
            if (Season.Still && Season.Folded == folded) return;
            Season.Still = true;
            Season.Folded = folded;
            _seasonPace = 0.25;
            Season.InvalidateVisual();
            return;
        }
        Season.Still = false;
        Season.Folded = folded;
        // the folded pill is tiny: half the frame rate is plenty there
        // liquid glass doesn't move by itself (the glass work is on the backdrop): a few checks a second do
        _seasonPace = Season.Kind == "liquid" ? 0.25 : (folded ? 0.066 : 0.033) * (Season.Slow ? 1.5 : 1);
        if (Season.Kind == "waves") Season.Level = Math.Min(1, (_demoMedia != null ? 0.35 : _audio.Peak) * 1.5);
        // while the island is on its way it is drawn with every frame as it is: only the time goes on
        Season.Step(dt, draw: !Morphing);
    }

    /// <summary>What stands still in the open scene is drawn once and kept: now, piece by piece while nothing else goes on, and not as the island opens.</summary>
    private async Task SceneAhead(string kind)
    {
        await Task.Delay(1500);
        while (Season.Kind == kind && !Lite && IsLoaded)
        {
            bool more = await Dispatcher.InvokeAsync(() => Morphing || Measure("season scene, made ahead", Season.MakeAhead), DispatcherPriority.ApplicationIdle);
            if (!more) break;
            await Task.Delay(60);
        }
    }
}
