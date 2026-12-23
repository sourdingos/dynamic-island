#if DEBUG   // a measurement, not in the release build
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; wintercost": what each part of the New Year costs the folded island, with music and without (a real Windows only).</summary>
public partial class MainWindow
{
    private async Task OwnWinterCostAsync(Action<string, bool> Check)
    {
        Motion.TestSystemReduced = Motion.TestNoTransparency = false;
        _desktopForTests = true;   // it snows whatever is open
        _settings.LiteGraphics = false;   // Atoll chooses light graphics itself where there is no card
        ApplyGlass();
        _settings.NewYearHats = _settings.NewYearSnow = _settings.NewYearSnowfall = _settings.NewYearFrost = _settings.NewYearFrostAlways = true;
        var me = Process.GetCurrentProcess();
        int ui = (int)Native.GetCurrentThreadId();
        Dictionary<int, double> Threads()
        {
            var d = new Dictionary<int, double>();
            me.Refresh();
            foreach (ProcessThread t in me.Threads)
                try { d[t.Id] = t.TotalProcessorTime.TotalMilliseconds; } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            return d;
        }
        var dwm = Process.GetProcessesByName("dwm").OrderByDescending(p => p.WorkingSet64).FirstOrDefault();
        double Dwm() { try { dwm?.Refresh(); return dwm?.TotalProcessorTime.TotalMilliseconds ?? double.NaN; } catch (Exception) { return double.NaN; } }
        void Set(bool on, string garland, bool snow, bool fall, bool hats, bool frost)
        {
            _settings.NewYearMode = on ? "on" : "off"; _settings.Garland = garland; _settings.NewYearSnow = snow;
            _settings.NewYearSnowfall = fall; _settings.NewYearHats = hats; _settings.NewYearFrost = frost;
            ApplyNewYear();
        }
        _pinnedOpen = false; SetMode(Mode.Compact);
        await Task.Delay(15000);   // the pages made ahead are done by then
        foreach (bool music in new[] { false, true })
        {
            if (_demoMedia != null) { _demoMedia = _demoMedia with { IsPlaying = music }; UpdateMediaUi(); }
            foreach (var (name, set) in new (string, Action)[]
            {
                ("off", () => Set(false, "", false, false, false, false)),
                ("the garland alone", () => Set(true, "lights", false, false, false, false)),
                ("snow on the island alone", () => Set(true, "", true, false, false, false)),
                ("frost and hats alone", () => Set(true, "", false, false, true, true)),
                ("the snowfall alone, as the original draws it", () => { Views.Direct3DSnowfall.TestEveryPicture = true; Set(true, "", false, true, false, false); }),
                ("the snowfall alone", () => { Views.Direct3DSnowfall.TestEveryPicture = false; Set(true, "", false, true, false, false); }),
                ("all of it, as the original draws it", () => { Views.Direct3DSnowfall.TestEveryPicture = true; Set(true, "lights", true, true, true, true); }),
                ("all of it", () => { Views.Direct3DSnowfall.TestEveryPicture = false; Set(true, "lights", true, true, true, true); }),
                ("off again", () => Set(false, "", false, false, false, false)),
            })
            {
                set();
                await Task.Delay(2500);
                ResetCosts();
                long frames = _islandFrames, fell = (_snowfall as Views.Direct3DSnowfall)?.TestFrames ?? 0;
                var a = Threads(); double d = Dwm(); var clock = Stopwatch.StartNew();
                await Task.Delay(6000);
                double wall = clock.Elapsed.TotalMilliseconds;
                var b = Threads(); double dd = Dwm() - d;
                var spent = b.Select(t => (t.Key, Ms: t.Value - a.GetValueOrDefault(t.Key))).OrderByDescending(t => t.Ms).ToList();
                int fallThread = (_snowfall as Views.Direct3DSnowfall)?.TestThread ?? -1;
                string Name(int id) => id == ui ? "interface" : id == fallThread ? "snowfall" : "another";
                Log.Write($"own: cost, {(music ? "music, " : "")}{name}: {spent.Sum(t => t.Ms) / wall * 100:0.0} % of a core ({string.Join(", ", spent.Take(5).Where(t => t.Ms / wall > 0.001).Select(t => $"{Name(t.Key)} {t.Ms / wall * 100:0.0}"))}), "
                    + $"dwm {dd / wall * 100:0.0} %; the island drew {(_islandFrames - frames) / wall * 1000:0} frames a second, the snowfall {((_snowfall as Views.Direct3DSnowfall)?.TestFrames - fell ?? 0) / wall * 1000:0} ({_snowfall?.GetType().Name ?? "none"})");
                Log.Write("own: cost, by name: " + TopCosts(_costs, Stopwatch.GetTimestamp() - _costsFrom, 0).Replace(Environment.NewLine, " | "));
            }
        }
        CloseSnowfall();
        Check("measured", true);
    }
}
#endif
