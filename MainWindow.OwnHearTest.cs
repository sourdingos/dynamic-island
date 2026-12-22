#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Windows;
using DynamicIsland.Services;
using NAudio.Wave;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; hear": the island's sounds listened to on the sound device itself; the music of another program gives way to a timer.</summary>
public partial class MainWindow
{
    private async Task OwnHearAsync(string folder, Action<string, bool> check)
    {
        var samples = new List<float>();
        IWaveIn ears;
        int rate;
        try
        {
#pragma warning disable CS0618   // the newer way listens to one program; here it is all that comes out
            var loop = new WasapiLoopbackCapture();
#pragma warning restore CS0618
            rate = loop.WaveFormat.SampleRate;
            int channels = loop.WaveFormat.Channels;
            loop.DataAvailable += (_, e) =>
            {
                var all = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded));
                lock (samples) for (int i = 0; i < all.Length; i += channels) samples.Add(all[i]);
            };
            loop.StartRecording();
            ears = loop;
        }
        catch (Exception e) { check("there is a sound device: " + e.GetType().Name + ": " + e.Message, false); return; }

        // how loud it is for the next ms (at one tone, or all of it); a device with nothing to play brings nothing: silence
        async Task<double> Hear(int ms, double tone = 0)
        {
            lock (samples) samples.Clear();
            await Task.Delay(ms);
            float[] s;
            lock (samples) s = [.. samples];
            double n = rate * ms / 1000.0;
            if (tone <= 0) return Math.Sqrt(s.Sum(x => (double)x * x) / n);
            double re = 0, im = 0;
            for (int i = 0; i < s.Length; i++) { re += s[i] * Math.Cos(Math.Tau * tone * i / rate); im += s[i] * Math.Sin(Math.Tau * tone * i / rate); }
            return 2 * Math.Sqrt(re * re + im * im) / n;
        }

        _settings.Sounds = true; _settings.NightDim = false; _settings.SoundVolume = 80; _settings.SoundOver = true;
        _settings.SoundOf.Clear(); _settings.SoundSeconds.Clear();
        double quiet = await Hear(600);
        check($"nothing plays: silence ({quiet:0.0000})", quiet < 0.0005);
        foreach (var (id, _) in Signals.Sounds)
        {
            Signals.Play(id, 0.8);
            double level = await Hear(700);
            check($"{id} is heard ({level:0.000})", level > 0.005);
            await Task.Delay(id == "gong" ? 2800 : id == "windows" ? 6000 : 1700);
        }
        Ring("timer");
        double first = await Hear(1500);
        await Task.Delay(5000);
        double later = await Hear(2500);
        check($"a timer rings and goes on ringing ({first:0.000}, six seconds later {later:0.000})", first > 0.02 && later > 0.02);
        StopRing();
        await Task.Delay(500);
        double after = await Hear(700);
        check($"stopped: silence ({after:0.0000})", after < 0.0005);

        _pinnedOpen = false;
        SetMode(Mode.Compact);
        _timer.SetKind(TimerKind.Timer); _timer.SetDuration(TimeSpan.FromSeconds(1)); _timer.Start();
        await Task.Delay(1300);
        double end = await Hear(2500);
        check($"the end of a real timer is heard ({end:0.000})", end > 0.02);
        _ringCard?.TestPress(0);
        await Task.Delay(500);
        check($"\"Stop\" stops it ({after = await Hear(700):0.0000})", after < 0.0005);
        _settings.SoundOf["timer"] = "";
        Ring("timer");
        check($"switched off for the timer: silence ({after = await Hear(1000):0.0000})", after < 0.0005);
        _settings.SoundOf.Clear();

        // music in another program
        var wav = Path.Combine(folder, "tone.wav");
        using (var w = new WaveFileWriter(wav, new WaveFormat(44100, 16, 2)))
            for (int i = 0; i < 44100 * 10; i++) { short v = (short)(9000 * Math.Sin(Math.Tau * 440 * i / 44100)); w.WriteSample(v / 32768f); w.WriteSample(v / 32768f); }
        using var music = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"$p = New-Object Media.SoundPlayer '{wav}'; $p.PlayLooping(); Start-Sleep 60\"") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            // (Windows gives it its volume back slowly after the ringing before)
            double playing = 0;
            for (int i = 0; i < 20 && playing < 0.2; i++) playing = await Hear(700, 440);
            check($"music plays in another program ({playing:0.000})", playing > 0.2);
            var soft = Signals.Play("drop", 0.02, 4);
            await Task.Delay(1500);
            double beside = await Hear(900, 440);
            soft.Stop();
            check($"a sound that doesn't ask for it leaves the music alone ({beside:0.000})", beside > playing * 0.9);
            await Task.Delay(1500);
            var over = Signals.Play("drop", 0.02, 6, over: true);
            await Task.Delay(2500);
            double under = await Hear(900, 440);
            check($"a ringing timer turns the music down ({playing:0.000} -> {under:0.000})", under < playing * 0.6);
            over.Stop();
            await Task.Delay(4000);
            double back = await Hear(900, 440);
            check($"and gives it back ({back:0.000})", back > playing * 0.9);
            _settings.SoundOver = false;
            Ring("timer");
            await Task.Delay(2500);
            double let = await Hear(900, 440);
            StopRing();
            check($"switched off: a ringing timer leaves the music alone ({let:0.000})", let > playing * 0.8);
        }
        finally { try { music.Kill(); } catch (InvalidOperationException) { } }
        ears.StopRecording();
        (ears as IDisposable)?.Dispose();
    }
}
#endif
