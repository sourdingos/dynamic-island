using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>Own: a reminder that has no time of its own: it is counted from the computer being switched on, or waking up.</summary>
public sealed class StartReminder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    /// <summary>After the computer was switched on (and signed in to).</summary>
    public bool On { get; set; } = true;
    /// <summary>After it has woken from sleep or hibernation.</summary>
    public bool Wake { get; set; } = true;
    /// <summary>So many minutes after that (0: at once).</summary>
    public int Minutes { get; set; } = 10;
    /// <summary>Every time, else only the next time.</summary>
    public bool Each { get; set; } = true;
    /// <summary>The note it was set on, or "".</summary>
    public string Note { get; set; } = "";
}

/// <summary>
/// Own: as the computer begins its work, an ordinary <see cref="Reminder"/> is made of each that waits for that, with its time; from there on it
/// rings, is put off and shown like any other. Pure, but for the question when this work has begun (<see cref="SignedInAt"/>).
/// </summary>
public static partial class StartReminders
{
    public const int Most = 24 * 60;
    public static readonly int[] Ready = [5, 10, 15, 20, 30, 60];

    /// <summary>Has it been switched on since that moment was noted? The first time here, or with a profile from another computer, nobody knows: no.</summary>
    public static bool Anew(DateTime? seen, DateTime at) => seen is { } s && Math.Abs((at - s).TotalSeconds) >= 5;

    /// <summary>The computer was switched on, or (<paramref name="woke"/>) has woken, at this moment. Returns whether any was waiting for it.</summary>
    public static bool Begin(List<StartReminder> waiting, List<Reminder> reminders, bool woke, DateTime at)
    {
        bool any = false;
        foreach (var s in waiting.Where(s => woke ? s.Wake : s.On).ToList())
        {
            any = true;
            reminders.RemoveAll(r => r.Of == s.Id && !r.Notified);   // of the last time: the computer went off before it could ring
            reminders.Add(new Reminder { Title = s.Title, When = at.AddMinutes(s.Minutes), Note = s.Note, Of = s.Id, Since = (woke ? "wake+" : "on+") + s.Minutes });
            if (!s.Each) waiting.Remove(s);
        }
        return any;
    }

    /// <summary>"сразу", "через 10 мин", "через 1 ч 30 мин".</summary>
    private static string Later(int minutes) => minutes <= 0 ? L.T("сразу") : minutes < 60 || minutes % 60 != 0 && minutes < 100 ? L.F("через {0} мин", minutes)
        : minutes % 60 == 0 ? L.F("через {0} ч", minutes / 60) : L.F("через {0} ч {1} мин", minutes / 60, minutes % 60);

    /// <summary>"Каждый раз через 10 мин после включения и сна", "При следующем включении, через 5 мин".</summary>
    public static string Words(StartReminder s)
    {
        var after = s is { On: true, Wake: true } ? L.T("после включения и после сна") : s.Wake ? L.T("после сна") : L.T("после включения");
        return s.Each ? L.F("Каждый раз {0} {1}", Later(s.Minutes), after) : L.F("Один раз, {0} {1}", Later(s.Minutes), after);
    }

    /// <summary>For the notice of one that rings: "через 10 мин после включения" ("": an ordinary one).</summary>
    public static string Said(string since)
    {
        var parts = since.Split('+');
        return parts.Length == 2 && int.TryParse(parts[1], out int m) ? Later(m) + " " + (parts[0] == "wake" ? L.T("после сна") : L.T("после включения")) : "";
    }

    [GeneratedRegex(@"(?:(?<now>сразу|right|immediately)|(?:через\s+)?(?:(?<n>\d{1,4})\s*(?<u>мин\w*|м|час\w*|ч|min\w*|m|h\w*)|(?<half>полчаса|half an hour)|(?<hour>час|an hour)))?\s*,?\s*(?:после|after)\s+(?:(?<wake>сна|пробуждения|выхода\s+из\s+(?:сна|спящего\s+режима|гибернации)|sleep|waking(?:\s+up)?|resume)|(?<on>(?:включения|запуска|старта|загрузки)(?:\s+(?:компьютера|компа|пк|ноутбука|ноута|windows|винды))?|(?:startup|start|boot|switching on|turning on)))(?![\p{L}\d])", RegexOptions.IgnoreCase)]
    private static partial Regex Spoken();

    /// <summary>"проверить почту через 10 минут после включения" → that reminder; null: nothing of the kind is said.</summary>
    public static StartReminder? Parse(string text)
    {
        if (Spoken().Match(text) is not { Success: true } m) return null;
        int minutes = m.Groups["half"].Success ? 30 : m.Groups["hour"].Success ? 60 : m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) * (m.Groups["u"].Value.ToLowerInvariant() is ['ч', ..] or ['h', ..] ? 60 : 1) : 0;
        if (minutes > Most) return null;
        bool each = Regex.IsMatch(text, @"кажд\w+\s+раз|всегда|every\s+time|always", RegexOptions.IgnoreCase);
        var title = Regex.Replace(text.Remove(m.Index, m.Length), @"кажд\w+\s+раз|every\s+time", "", RegexOptions.IgnoreCase);
        return new() { Title = Regex.Replace(title, @"\s{2,}", " ").Trim(' ', ',', '—', '-', ':'), On = m.Groups["on"].Success, Wake = m.Groups["wake"].Success, Minutes = minutes, Each = each };
    }

    // ================================================================ when the work has begun

    /// <summary>
    /// When the user signed in: that is "switched on" as he sees it. (How long the computer runs would say it wrong: Windows' fast start goes on
    /// counting where it stopped.) Else when the desktop came up, else when the computer did.
    /// </summary>
    public static DateTime SignedInAt()
    {
        try
        {
            if (WTSQuerySessionInformationW(IntPtr.Zero, -1, 24, out var p, out int bytes))   // this session: WTSSessionInfo
                try { if (bytes >= Marshal.SizeOf<SessionInfo>() && Marshal.PtrToStructure<SessionInfo>(p).Logon is > 0 and var at) return DateTime.FromFileTime(at); }
                finally { WTSFreeMemory(p); }
            int here = Process.GetCurrentProcess().SessionId;
            var shells = Process.GetProcessesByName("explorer");
            try { if (shells.Where(s => s.SessionId == here).Select(s => (DateTime?)s.StartTime).Min() is { } up) return up; }
            finally { foreach (var s in shells) s.Dispose(); }
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentOutOfRangeException) { Log.Write("signed in at: " + ex.GetType().Name); }
        return DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SessionInfo
    {
        public int State, Id, BytesIn, BytesOut, FramesIn, FramesOut, PackedIn, PackedOut;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Station;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)] public string Domain;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string User;
        public long Connect, Disconnect, LastInput, Logon, Now;
    }

    [DllImport("wtsapi32.dll")] private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int what, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr p);

    /// <summary>Told of sleep and waking also where the computer only dozes (Modern Standby): a window hears of that only if it asks to.</summary>
    public static void HearOfSleep(IntPtr window)
    {
        try { if (RegisterSuspendResumeNotification(window, 0) == IntPtr.Zero) Log.Write("sleep: not told of it"); }
        catch (EntryPointNotFoundException) { /* before Windows 8 */ }
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr RegisterSuspendResumeNotification(IntPtr window, int flags);
}
