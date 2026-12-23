using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>What moves inside the island: the animated season themes and (own) the backgrounds chosen for any theme. It runs only while it can be seen.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _seasonTimer = new(DispatcherPriority.Render);
    private DateTime _seasonLast;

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
        // it is cut to the island's rounded shape: drawn into a picture first, that is done once a frame and not for each of its dots and lines
        Season.CacheMode = kind.Length > 0 && kind != "liquid" ? new BitmapCache { RenderAtScale = Dpi } : null;
        LookOfScene();
        // liquid glass: the tiles become clear glass with a bright upper rim, so the colours show through them
        ApplyTheme();
        if (IsLoaded) RefreshLookControls();
        if (_seasonTimer.Interval == TimeSpan.Zero)
        {
            _seasonTimer.Interval = TimeSpan.FromMilliseconds(33);
            _seasonTimer.Tick += (_, _) => Measure("season scene", SeasonTick);
        }
        _seasonLast = DateTime.UtcNow;
        if (kind.Length > 0) _seasonTimer.Start(); else _seasonTimer.Stop();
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

    private void SeasonTick()
    {
        if (Season.Kind.Length == 0) { _seasonTimer.Stop(); return; }
        if (Morphing) { _seasonLast = DateTime.UtcNow; return; }   // the scene waits while the island moves
        var now = DateTime.UtcNow;
        double dt = (now - _seasonLast).TotalSeconds;
        _seasonLast = now;
        KeepSharp(Season);
        bool folded = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        // nobody sees it: hidden, over a game or full-screen app — don't spend anything on it
        if (_hidden || _fullscreenHidden || _gameMode || !IsVisible) return;
        if (Lite)
        {
            // light graphics: a still picture of it, drawn again only when the island is folded or opened (its size draws it by itself)
            if (Season.Still && Season.Compact == folded) return;
            Season.Still = true;
            Season.Compact = folded;
            _seasonTimer.Interval = TimeSpan.FromMilliseconds(250);
            Season.InvalidateVisual();
            return;
        }
        Season.Still = false;
        Season.Compact = folded;
        // the folded pill is tiny: half the frame rate is plenty there
        // liquid glass doesn't move by itself (the glass work is on the backdrop): a few checks a second do
        _seasonTimer.Interval = TimeSpan.FromMilliseconds(Season.Kind == "liquid" ? 250 : (folded ? 66 : 33) * (Season.Slow ? 1.5 : 1));
        if (Season.Kind == "waves") Season.Level = Math.Min(1, (_demoMedia != null ? 0.35 : _audio.Peak) * 1.5);
        Season.Step(dt);
    }
}
