using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace DynamicIsland.Services;

/// <summary>
/// Own: the island's sounds. Made here from tones (no files, nothing of anybody's), or a file of the user's own. They play
/// in a sound session of their own, "Atoll" beside the island's music in Windows' mixer: turning the radio down doesn't
/// take the timer with it. A ringing one can lower everything else for its time, the way a call does: Windows does that
/// itself and gives the music its volume back, whatever happens to the island.
/// </summary>
public static class Signals
{
    public const int Rate = 44100;
    private const double Gap = 0.55;       // between two times of one that repeats

    /// <summary>The sounds offered, in order; "windows" is Windows' own, "file" the user's.</summary>
    public static readonly (string Id, string Name)[] Sounds =
    [
        ("chime", L.T("Перезвон")), ("bell", L.T("Колокольчик")), ("marimba", L.T("Маримба")), ("crystal", L.T("Хрусталь")),
        ("digital", L.T("Электронные часы")), ("gong", L.T("Гонг")), ("drop", L.T("Капля")), ("knock", L.T("Стук")), ("windows", L.T("Звук Windows")),
    ];

    /// <summary>One sound being played.</summary>
    public sealed class Ringing
    {
        internal volatile bool Stopped;
        internal volatile bool Over;
        /// <summary>It goes quiet at once (in a few hundredths of a second, without a click).</summary>
        public void Stop() => Stopped = true;
        public bool Playing => !Over && !Stopped;
    }

    private static readonly Dictionary<string, float[]> Made = [];
    private static readonly Guid Session = new("6f0c1d1e-3b0e-4a57-9a55-0d6d9f6f7a11");

    /// <summary>Tests: nothing is played, what would have been is written here.</summary>
    internal static List<string>? TestLog { get; set; }

    /// <param name="sound">Its id, or the path of the user's own file.</param>
    /// <param name="volume">0…1.</param>
    /// <param name="seconds">It repeats for so long; 0: once.</param>
    /// <param name="over">Everything else is turned down meanwhile.</param>
    public static Ringing Play(string sound, double volume, double seconds = 0, bool over = false)
    {
        var ring = new Ringing();
        if (sound.Length == 0 || volume <= 0) { ring.Over = true; return ring; }
        if (TestLog is { } log) { log.Add($"{sound} {volume:0.00} {seconds:0}{(over ? " over" : "")}"); return ring; }
        var t = new Thread(() =>
        {
            try
            {
                float[] samples;
                try { samples = Samples(sound); }
                catch (Exception e)
                {
                    // the user's file is gone, a Windows without its sounds: an alarm is heard anyway
                    Log.Write($"signal {(Path.IsPathRooted(sound) ? "file" : sound)}: {e.GetType().Name}: {e.Message}; the usual one");
                    samples = Samples("chime");
                }
                var source = new Source(samples, Math.Clamp(volume, 0, 1), seconds, ring);
                try { OnDevice(source, ring, over); }
                catch (Exception e) when (!source.Started)
                {
                    Log.Write("signal: " + e.GetType().Name + ": " + e.Message + "; the simple way");
                    Simply(source, ring);
                }
            }
            catch (Exception e) { Log.Write($"signal {(Path.IsPathRooted(sound) ? "file" : sound)}: {e.GetType().Name}: {e.Message}"); }
            finally { ring.Over = true; }
        }) { IsBackground = true, Name = "Atoll signal" };
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
        return ring;
    }

    // ---------------------------------------------------------------- playing

    /// <summary>The sound, again and again for its time, at its volume; stopped, it fades out in 60 ms. 44.1 kHz, stereo, float.</summary>
    internal sealed class Source(float[] samples, double volume, double seconds, Ringing ring) : ISampleProvider
    {
        private readonly long _until = seconds > 0 ? (long)(seconds * Rate) : 0;
        private readonly int _gap = (int)(Gap * Rate);
        private long _at;      // frames so far
        private int _pos;      // frame within one time (with its gap)
        private double _fade = 1;
        public bool Started => _at > 0;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public int Read(Span<float> buffer)
        {
            int frames = samples.Length / 2, i = 0;
            for (; i + 1 < buffer.Length; i += 2)
            {
                if (_pos >= frames + (_until > 0 ? _gap : 0))
                {
                    if (_at >= _until) break;   // its last time is over
                    _pos = 0;
                }
                if (ring.Stopped) { _fade -= 1 / (0.06 * Rate); if (_fade <= 0) break; }
                double k = volume * _fade;
                buffer[i] = _pos < frames ? (float)(samples[_pos * 2] * k) : 0;
                buffer[i + 1] = _pos < frames ? (float)(samples[_pos * 2 + 1] * k) : 0;
                _pos++; _at++;
            }
            return i;
        }
    }

    private static void OnDevice(Source source, Ringing ring, bool over)
    {
        using var devices = new MMDeviceEnumerator();
        var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        if (over)
        {
            // asked for as the device for calls, if it is the same one: what plays there then lowers the rest
            var calls = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Communications);
            if (calls.ID == device.ID) (device, calls) = (calls, device);
            calls.Dispose();
        }
        using (device)
        using (var client = device.CreateAudioClient())
        {
            if (client.SupportsAudioClient2) client.SetClientProperties(over ? AudioStreamCategory.Communications : AudioStreamCategory.Alerts);
            client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality | AudioClientStreamFlags.NoPersist,
                2_000_000, 0, source.WaveFormat, Session);
            int size = client.BufferSize;
            var render = client.AudioRenderClient;
            var chunk = new float[size * 2];
            bool more = Fill(size);
            client.Start();
            while (more)
            {
                Thread.Sleep(30);
                more = Fill(size - client.CurrentPadding);
            }
            for (int i = 0; i < 20 && client.CurrentPadding > 0; i++) Thread.Sleep(20);
            client.Stop();

            bool Fill(int frames)
            {
                if (frames <= 0) return true;
                int got = source.Read(chunk.AsSpan(0, frames * 2)) / 2;
                if (got > 0)
                {
                    var p = render.GetBuffer(got);
                    System.Runtime.InteropServices.Marshal.Copy(chunk, 0, p, got * 2);
                    render.ReleaseBuffer(got, AudioClientBufferFlags.None);
                }
                return got == frames;
            }
        }
    }

    /// <summary>Without the sound engine's own interface (an old driver, an emulator).</summary>
    private static void Simply(Source source, Ringing ring)
    {
        using var output = new WaveOut();
        using var done = new ManualResetEventSlim();
        output.PlaybackStopped += (_, _) => done.Set();
        output.Init(new NAudio.Wave.SampleProviders.SampleToWaveProvider16(source));
        output.Play();
        done.Wait(TimeSpan.FromMinutes(6));
    }

    // ---------------------------------------------------------------- what they are made of

    /// <summary>A sound's samples (44.1 kHz, stereo), made or read once.</summary>
    internal static float[] Samples(string sound)
    {
        lock (Made)
        {
            if (Made.TryGetValue(sound, out var had)) return had;
            var s = sound == "windows" ? FromFile(WindowsSound() ?? throw new FileNotFoundException("no such sound in Windows"))
                  : Path.IsPathRooted(sound) ? FromFile(sound) : Stereo(Make(sound));
            if (Made.Count > 12) Made.Clear();
            return Made[sound] = s;
        }
    }

    private static string? WindowsSound()
    {
        var media = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
        return new[] { "Alarm01.wav", "Windows Notify Calendar.wav", "chimes.wav", "ding.wav" }.Select(n => Path.Combine(media, n)).FirstOrDefault(File.Exists);
    }

    /// <summary>The user's own file (whatever Windows can play), its first half a minute.</summary>
    private static float[] FromFile(string path)
    {
        using var reader = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? (WaveStream)new WaveFileReader(path) : new MediaFoundationReader(path);
        ISampleProvider s = reader.ToSampleProvider();
        if (s.WaveFormat.SampleRate != Rate) s = new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(s, Rate);
        int ch = s.WaveFormat.Channels;
        var chunk = new float[Rate * ch / 4];
        var all = new List<float>();
        while (all.Count < Rate * 2 * 30)
        {
            int n = s.Read(chunk);
            if (n <= 0) break;
            for (int i = 0; i + ch <= n; i += ch) { all.Add(chunk[i]); all.Add(chunk[ch > 1 ? i + 1 : i]); }
        }
        if (all.Count == 0) throw new InvalidDataException("no sound in it");
        // cut off at half a minute: faded out
        int tail = Math.Min(all.Count, Rate / 5);
        if (all.Count >= Rate * 2 * 30) for (int i = 0; i < tail; i++) all[all.Count - 1 - i] *= i / (float)tail;
        return [.. all];
    }

    private static float[] Stereo(double[] mono)
    {
        double peak = mono.Max(Math.Abs);
        int fade = Math.Min(mono.Length, Rate / 25);
        var s = new float[mono.Length * 2];
        for (int i = 0; i < mono.Length; i++)
        {
            double v = mono[i] / peak * 0.92;
            if (i > mono.Length - fade) v *= (mono.Length - i) / (double)fade;
            s[i * 2] = s[i * 2 + 1] = (float)v;
        }
        return s;
    }

    // how a small bell, a bar of wood, a glass and a gong ring: the overtones (times the tone, how loud, how long)
    private static readonly (double Ratio, double Amp, double Long)[] BellTones = [(1, 1, 1), (2.0, .45, .65), (3.01, .28, .45), (4.17, .25, .3), (5.43, .14, .2)],
        WoodTones = [(1, 1, 1), (3.93, .34, .24), (9.2, .1, .09)], GlassTones = [(1, 1, 1), (1.004, .6, 1), (2.0, .16, .5), (4.1, .08, .2)],
        GongTones = [(1, .8, 1), (1.47, .7, .85), (2.09, 1, .7), (2.56, .6, .55), (3.39, .5, .35), (4.1, .35, .25), (5.2, .25, .15)];

    private static double[] Make(string id)
    {
        double G5 = 783.99, B5 = 987.77, C5 = 523.25, E5 = 659.26, C6 = 1046.5, D6 = 1174.66, E6 = 1318.51, G6 = 1567.98, A6 = 1760, E7 = 2637.02;
        switch (id)
        {
            case "bell": return Ring(1.7, BellTones, .55, (0, E6, 1), (.3, C6, .9));
            case "marimba": return Ring(1.5, WoodTones, .3, (0, C5, .9), (.12, E5, .9), (.24, G5, .95), (.36, C6, 1), (.66, G5, .9), (.78, C6, 1));
            case "crystal": return Ring(1.5, GlassTones, .55, (0, A6, 1), (.11, E7, .75));
            case "gong": return Ring(3.0, GongTones, 1.1, (0, 196, 1));
            case "digital":
            {
                var b = new double[(int)(Rate * .62)];
                for (int n = 0; n < 4; n++)
                    for (int i = 0, at = (int)(n * .135 * Rate), len = (int)(.07 * Rate); i < len; i++)
                    {
                        double t = i / (double)Rate, edge = Math.Min(1, Math.Min(i, len - i) / (.004 * Rate));
                        b[at + i] = edge * (Math.Sin(Math.Tau * 2093 * t) + Math.Sin(Math.Tau * 2093 * 3 * t) / 3 + Math.Sin(Math.Tau * 2093 * 5 * t) / 8);
                    }
                return b;
            }
            case "drop":
            {
                var b = new double[(int)(Rate * .42)];
                foreach (var (at, low, gain) in new[] { (0.0, 520.0, 1.0), (.13, 700, .75) })
                {
                    double phase = 0;
                    for (int i = 0, from = (int)(at * Rate); from + i < b.Length; i++)
                    {
                        double t = i / (double)Rate;
                        phase += Math.Tau * (low + 900 * Math.Min(1, t / .06)) / Rate;
                        b[from + i] += gain * Math.Min(1, t / .003) * Math.Exp(-t / .06) * Math.Sin(phase);
                    }
                }
                return b;
            }
            case "knock":
            {
                var b = new double[(int)(Rate * .5)];
                var rnd = new Random(7);
                foreach (double at in new[] { 0.0, .14, .28 })
                    for (int i = 0, from = (int)(at * Rate); from + i < b.Length; i++)
                    {
                        double t = i / (double)Rate;
                        b[from + i] += Math.Min(1, t / .001) * (Math.Exp(-t / .028) * (Math.Sin(Math.Tau * 740 * t) + .5 * Math.Sin(Math.Tau * 1190 * t)) + (rnd.NextDouble() * 2 - 1) * Math.Exp(-t / .004) * .5);
                    }
                return b;
            }
            default: return Ring(2.1, BellTones, .6, (0, G5, .85), (.15, B5, .85), (.3, D6, .9), (.45, G6, 1), (.95, D6, .8), (1.1, G6, .95));   // "chime"
        }
    }

    private static double[] Ring(double seconds, (double Ratio, double Amp, double Long)[] tones, double decay, params (double At, double Freq, double Gain)[] notes)
    {
        var b = new double[(int)(Rate * seconds)];
        foreach (var (at, freq, gain) in notes)
            foreach (var (ratio, amp, lasts) in tones)
            {
                double f = freq * ratio, fade = decay * lasts;
                if (f > 15000) continue;
                for (int i = 0, from = (int)(at * Rate); from + i < b.Length; i++)
                {
                    double t = i / (double)Rate, env = Math.Exp(-t / fade);
                    if (env < .0008) break;
                    b[from + i] += gain * amp * env * Math.Min(1, t / .002) * Math.Sin(Math.Tau * f * t);
                }
            }
        return b;
    }
}
