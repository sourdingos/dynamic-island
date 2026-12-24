#if DEBUG   // the film about this build: not in the release build
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Threading;

namespace DynamicIsland.Services;

/// <summary>
/// The time of a film. A frame of it takes longer to draw than to watch, so time stands while one is drawn and then goes on
/// by exactly one step: for the island's own motion, for WPF's animations and timers and for .NET's, all alike. From
/// <see cref="Take"/> on this process answers Windows' clocks itself (only its own calls of them).
/// </summary>
internal static class FilmClock
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] private static extern unsafe byte* GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32.dll")] private static extern unsafe byte* VirtualAlloc(IntPtr at, nint size, uint type, uint protect);
    [DllImport("kernel32.dll")] private static extern unsafe bool VirtualProtect(byte* at, nint size, uint protect, out uint was);

    private static unsafe long* _clocks;   // a counter of 100 ns, milliseconds, the date, a counter of 100 ns
    private static long[] _from = [];
    private static double _gone;
    private static Func<object?, object?>? _frame;
    private static Action<int>? _timers;
    private static Action<TimeSpan>? _wpf;
    private static TimeSpan _wpfFrom;
    private static AutoResetEvent? _netTimers;

    /// <summary>The seconds of the film so far.</summary>
    public static double Now => _gone;

    /// <summary>Time stands: what waits for it to pass must not be begun.</summary>
    public static unsafe bool Stands => _clocks != null;

    /// <summary>From now on time stands, at this moment of this day.</summary>
    public static unsafe void Take(Dispatcher ui, DateTime wall)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        // WPF: its own clock for tests, going on from what it shows now
        var asm = typeof(Visual).Assembly;
        var media = asm.GetType("System.Windows.Media.MediaContext")!;
        object context = media.GetMethod("From", any)!.Invoke(null, [ui])!;
        object manager = media.GetProperty("TimeManager", any)!.GetValue(context)!;
        var clock = manager.GetType().GetProperty("Clock", any)!;
        var time = asm.GetType("System.Windows.Media.Animation.IClock")!.GetProperty("CurrentTime", any)!;
        _wpfFrom = (TimeSpan)time.GetValue(clock.GetValue(manager))!;
        object test = Activator.CreateInstance(manager.GetType().GetNestedType("TestTimingClock", any)!, nonPublic: true)!;
        var set = test.GetType().GetProperty("CurrentTime", any)!;
        _wpf = t => set.SetValue(test, t);
        _wpf(_wpfFrom);
        clock.SetValue(manager, test);
        _frame = media.GetMethod("RenderMessageHandler", any)!.CreateDelegate<Func<object?, object?>>(context);
        _timers = typeof(Dispatcher).GetMethod("PromoteTimers", any)!.CreateDelegate<Action<int>>(ui);
        _netTimers = typeof(Timer).Assembly.GetType("System.Threading.TimerQueue")?.GetField("s_timerEvent", any)?.GetValue(null) as AutoResetEvent;

        // Windows' clocks: each answers with a number kept here
        var page = VirtualAlloc(IntPtr.Zero, 4096, 0x3000, 0x40);
        _clocks = (long*)page;
        _from = [System.Diagnostics.Stopwatch.GetTimestamp(), Environment.TickCount64, DateTime.SpecifyKind(wall, DateTimeKind.Local).ToFileTimeUtc(), Environment.TickCount64 * 10_000];
        Set();
        byte[] returned = [], written = [0x48, 0x89, 0x01, 0xB8, 1, 0, 0, 0] /* mov [rcx], rax; mov eax, 1 */, inInfo = [0x89, 0x41, 0x04, 0xB8, 1, 0, 0, 0] /* mov [rcx + 4], eax; mov eax, 1 */;
        int at = 64;
        foreach (var (name, which, how) in new[]
        {
            ("QueryPerformanceCounter", 0, written), ("GetTickCount64", 1, returned), ("GetTickCount", 1, returned),
            ("GetSystemTimeAsFileTime", 2, written), ("GetSystemTimePreciseAsFileTime", 2, written), ("QueryUnbiasedInterruptTime", 3, written),
            ("GetLastInputInfo", 1, inInfo),   // someone is always there: the character doesn't fall asleep
        })
        {
            byte* answer = page + at;
            byte[] code = [0x48, 0xA1, .. BitConverter.GetBytes((long)(_clocks + which)) /* mov rax, [the number] */, .. how, 0xC3];
            for (int i = 0; i < code.Length; i++) answer[i] = code[i];
            at += 32;
            Answer(GetProcAddress(GetModuleHandleW(how == inInfo ? "user32.dll" : "kernel32.dll"), name), answer);
        }
        Log.Write($"film: time stands at {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}, .NET's timers {(_netTimers == null ? "go by themselves" : "are woken")}");
    }

    /// <summary>Whoever calls this function gets that answer: the pointer it jumps through is changed, or its first bytes.</summary>
    private static unsafe void Answer(byte* function, byte* answer)
    {
        if (function == null) return;
        byte* jump = function[0] == 0x48 ? function + 1 : function;
        if (jump[0] == 0xFF && jump[1] == 0x25)
        {
            byte* slot = jump + 6 + *(int*)(jump + 2);
            VirtualProtect(slot, 8, 0x04, out uint was);
            *(byte**)slot = answer;
            VirtualProtect(slot, 8, was, out _);
        }
        else
        {
            VirtualProtect(function, 12, 0x40, out uint was);
            function[0] = 0x48; function[1] = 0xB8; *(byte**)(function + 2) = answer; function[10] = 0xFF; function[11] = 0xE0;   // mov rax, answer; jmp rax
            VirtualProtect(function, 12, was, out _);
        }
    }

    private static unsafe void Set()
    {
        long ticks = (long)Math.Round(_gone * 10_000_000);
        _clocks[0] = _from[0] + ticks; _clocks[1] = _from[1] + ticks / 10_000; _clocks[2] = _from[2] + ticks; _clocks[3] = _from[3] + ticks;
        _wpf?.Invoke(_wpfFrom + TimeSpan.FromTicks(ticks));
    }

    /// <summary>Time goes on by so much; whatever was waiting for it has its turn.</summary>
    public static async Task Step(double seconds)
    {
        _gone += seconds;
        Set();
        for (int i = 0; i < 2; i++)
        {
            _timers!(Environment.TickCount);
            _netTimers?.Set();
            Thread.Sleep(1);   // .NET's timers answer from threads of their own
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        }
        _frame!(null);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
    }
}
#endif
