using System.IO;
using System.Text.RegularExpressions;

namespace DynamicIsland.Services;

/// <summary>
/// Own: «Очистка фона»: what is closed when the computer is to be freed (before a game), what stays and why. Processes are put together
/// into programs: a browser with all its tabs is one, a terminal with what runs in it is one. Pure: what runs, what has a window and what
/// is heard it is told; the closing itself is <see cref="SweepCloser"/>'s.
/// </summary>
public static class Sweep
{
    /// <summary>Why a program stays (Goes: it doesn't). The first four can't be changed by the user, the others are rules he sets.</summary>
    public enum Stay { Goes, Own, Windows, Admin, Never, NotChosen, Open, Front, Game, Heard, Loading, Busy, Shop, Device, Net, Guard, Small }

    public sealed record Proc(int Id, int Parent, string Name, string Path, long Bytes, DateTime Started, bool MayEnd = true, bool Critical = false, bool Console = false)
    {
        /// <summary>The memory it has asked for (<see cref="ProcessList.Proc.Asked"/>).</summary>
        public long Asked { get; init; }
        /// <summary>What it does now: processors it keeps busy, bytes it writes a second (0 till it has been looked at twice).</summary>
        public double Load { get; init; }
        public double Writes { get; init; }
    }

    public sealed class Program
    {
        /// <summary>The file it is started from, lower case; "folders": the Explorer's windows.</summary>
        public required string Key { get; init; }
        /// <summary>The process the others came from.</summary>
        public required Proc Root { get; init; }
        public List<Proc> Procs { get; } = [];
        /// <summary>Its windows on the taskbar.</summary>
        public List<ProcessList.Win> Windows { get; } = [];
        public string Name { get; set; } = "";
        public string Company { get; set; } = "";
        public Stay Why { get; set; }

        public string Path => Root.Path;
        public bool Folders => Key == FoldersKey;
        /// <summary>It has a button on the taskbar; else it works out of sight.</summary>
        public bool Open => Windows.Count > 0;
        public long Bytes => Folders ? 0 : Procs.Sum(p => p.Bytes);
        public long Asked => Folders ? 0 : Procs.Sum(p => Math.Max(p.Bytes, p.Asked));
        public double Load => Folders ? 0 : Procs.Sum(p => p.Load);
        public double Writes => Folders ? 0 : Procs.Sum(p => p.Writes);
        /// <summary>Its file's name without ".exe", lower case.</summary>
        public string Exe => ForegroundApp.KeyOf(Root.Path);
    }

    public const string FoldersKey = "folders";

    /// <summary>What the user has set, and what is so at the moment.</summary>
    public sealed record Rules
    {
        /// <summary>"all": what is open and what isn't seen; "back": only what isn't seen; "only": the programs in <see cref="Only"/>.</summary>
        public string Mode { get; init; } = "all";
        public IReadOnlyCollection<string> Never { get; init; } = [];
        public IReadOnlyCollection<string> Only { get; init; } = [];
        public bool KeepFront { get; init; }
        public bool KeepHeard { get; init; } = true;
        public bool KeepShops { get; init; } = true;
        public bool KeepDevices { get; init; } = true;
        public bool KeepNets { get; init; } = true;
        public bool KeepBusy { get; init; } = true;
        public bool KeepSmall { get; init; } = true;
        /// <summary>Nobody is there to answer (a game has just begun): what has a window and may ask something stays.</summary>
        public bool Quietly { get; init; }
        /// <summary>The program worked in last.</summary>
        public int Front { get; init; }
        /// <summary>One that covers the whole screen now: a game, a film.</summary>
        public int FullScreen { get; init; }
        /// <summary>A file is being downloaded: a browser that is closed would break it off.</summary>
        public bool Loading { get; init; }
        /// <summary>Whose sound is heard, who listens to the microphone.</summary>
        public IReadOnlySet<int> Heard { get; init; } = new HashSet<int>();
        public Func<string, bool> IsGame { get; init; } = _ => false;
        /// <summary>This program itself.</summary>
        public int Self { get; init; }
    }

    // ================================================================ processes → programs

    private static string WindowsFolder { get; } = Environment.GetFolderPath(Environment.SpecialFolder.Windows) is { Length: > 0 } w ? w.TrimEnd('\\') + "\\" : @"C:\Windows\";
    private static bool InWindows(string path) => path.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Parts of the desktop itself: what they have started is nobody's part.</summary>
    private static readonly HashSet<string> Shell = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "sihost", "svchost", "userinit", "winlogon", "services", "wininit", "csrss", "smss", "lsass", "dwm", "fontdrvhost", "taskhostw", "taskeng", "runtimebroker", "applicationframehost",
        "startmenuexperiencehost", "shellexperiencehost", "shellhost", "searchhost", "searchapp", "searchui", "textinputhost", "lockapp", "logonui", "ctfmon", "dllhost", "backgroundtaskhost",
        "securityhealthsystray", "tabtip", "inputpersonalization", "useroobebroker", "widgets", "widgetservice", "widgetboard", "crossdeviceservice", "crossdeviceresume", "aggregatorhost", "conhost",
    };

    /// <summary>A part of whoever has started it, wherever its file is.</summary>
    private static readonly HashSet<string> Helpers = new(StringComparer.OrdinalIgnoreCase) { "msedgewebview2", "crashpad_handler", "crashhandler", "crashhandler64", "conhost", "openconsole", "winpty-agent" };

    private static readonly Regex ManyInOne = new(@"^[a-z]:\\?$|\\(program files|program files \(x86\)|programdata|downloads|desktop|temp|programs|users|local|roaming)$|^[a-z]:\\users\\[^\\]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Does this file lie in the other one's own folder? (Games in a shop's folder are games.)</summary>
    private static bool InFolderOf(string path, string other)
    {
        var folder = Path.GetDirectoryName(other) ?? "";
        return folder.Length > 3 && !ManyInOne.IsMatch(folder) && path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)
            && !path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
    }

    public static List<Program> Together(IReadOnlyList<Proc> all, IReadOnlyList<ProcessList.Win> windows, int self = 0)
    {
        var byId = new Dictionary<int, Proc>(all.Count);
        foreach (var p in all) byId[p.Id] = p;
        var seen = windows.Where(w => !w.Folder).Select(w => w.Process).ToHashSet();
        var seenFiles = seen.Select(id => byId.GetValueOrDefault(id)?.Path ?? "").Where(p => p.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rootOf = new Dictionary<int, Proc>(all.Count);
        // Windows Terminal, which can show the window of a console that somebody else has started: those aren't its children
        var terminal = all.FirstOrDefault(p => seen.Contains(p.Id) && ForegroundApp.KeyOf(p.Path) == "windowsterminal");

        Proc Root(Proc p, int deep = 0)
        {
            if (rootOf.TryGetValue(p.Id, out var known)) return known;
            var root = InTerminal(p) ? terminal! : p;
            // (a number is given again to another process: a parent younger than its child is none)
            if (deep < 40 && p.Parent != p.Id && byId.TryGetValue(p.Parent, out var parent) && parent.Started <= p.Started && Joins(p, parent)) root = Root(parent, deep + 1);
            return rootOf[p.Id] = root;
        }

        bool InTerminal(Proc p) => terminal != null && !seen.Contains(p.Id) && (ForegroundApp.KeyOf(p.Path) == "openconsole"
            || p.Console && InWindows(p.Path) && byId.TryGetValue(p.Parent, out var by) && ForegroundApp.KeyOf(by.Path) == "explorer");

        bool Joins(Proc p, Proc parent)
        {
            var name = ForegroundApp.KeyOf(p.Path);
            if (Helpers.Contains(name)) return true;
            if (parent.Path.Length == 0) return false;
            if (p.Path.Equals(parent.Path, StringComparison.OrdinalIgnoreCase)) return !Shell.Contains(name);
            if (parent.Id == self) return InFolderOf(p.Path, parent.Path);
            if (Shell.Contains(ForegroundApp.KeyOf(parent.Path)) || seen.Contains(p.Id)) return false;
            // a program of Windows' own that nobody sees (a script's console) has no parts: what it runs is a program by itself
            if (InWindows(parent.Path) && !seenFiles.Contains(parent.Path) && !InTerminal(parent)) return false;
            return InFolderOf(p.Path, parent.Path) || p.Console || InWindows(p.Path);
        }

        var programs = new Dictionary<string, Program>(StringComparer.OrdinalIgnoreCase);
        var programOf = new Dictionary<int, Program>();
        foreach (var p in all)
        {
            var root = Root(p);
            if (root.Path.Length == 0) continue;   // Windows doesn't tell what it is: not ours to touch
            var key = root.Path.ToLowerInvariant();
            if (!programs.TryGetValue(key, out var program)) programs[key] = program = new Program { Key = key, Root = root };
            program.Procs.Add(p);
            programOf[p.Id] = program;
        }
        foreach (var w in windows)
        {
            if (w.Folder)
            {
                if (!byId.TryGetValue(w.Process, out var shell)) continue;
                if (!programs.TryGetValue(FoldersKey, out var folders)) programs[FoldersKey] = folders = new Program { Key = FoldersKey, Root = shell };
                folders.Windows.Add(w);
            }
            else if (programOf.TryGetValue(w.Process, out var owner) && !(Shell.Contains(owner.Exe) && InWindows(owner.Path))) owner.Windows.Add(w);
        }
        return [.. programs.Values];
    }

    // ================================================================ what stays

    private static Regex Words(string words) => new($@"(?<![\p{{L}}\d])(?:{words})(?![\p{{L}}\d])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Where games are started from, and the guards against cheating that must not be ended.</summary>
    private static readonly HashSet<string> Shops = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "steamwebhelper", "steamservice", "epicgameslauncher", "epicwebhelper", "galaxyclient", "galaxyclient helper", "upc", "ubisoftconnect", "ubisoftgamelauncher", "uplaywebcore", "eadesktop", "ealauncher",
        "eabackgroundservice", "origin", "battle.net", "riotclientservices", "riotclientux", "riot client", "vgtray", "xboxpcapp", "xboxapp", "gamingservicesui", "gamebar", "gamebarftserver", "playnite.desktopapp",
        "playnite.fullscreenapp", "wgc", "lgc", "gamecenter", "vkplay", "minecraftlauncher", "minecraft", "tlauncher", "legacylauncher", "prismlauncher", "curseforge", "overwolf", "faceit", "faceitclient", "heroic", "itch",
        "hyp", "hoyoplay", "amazon games", "bethesda.net_launcher", "bethesdanetlauncher", "garena", "vortex", "robloxplayerlauncher",
    };
    private static readonly Regex ShopFolders = new(@"\\(steam|epic games\\launcher|gog galaxy|ubisoft game launcher|battle\.net|riot games\\riot client|riot vanguard|rockstar games\\launcher|ea desktop)\\", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>What drives a mouse, a keyboard, sound, a graphics card, a laptop's keys and fans; what the hands are used to: key makers, another taskbar or Start menu.</summary>
    private static readonly Regex Devices = Words(@"autohotkey\w*|powertoys\w*|espanso|everylang|caramba\w*|key ?switcher|x-mouse\w*|startallback\w*|startisback\w*|open-?shell|classic ?shell|explorerpatcher|windhawk|translucenttb|displayfusion|f\.lux|twinkle ?tray|eartrumpet|nvidia|advanced micro devices|amd|radeon|intel|realtek|synaptics|elan|elantech|alps|logitech|logi|lghub|razer|steelseries|corsair|icue|hyperx|kingston|roccat|asus|asustek|armoury|lenovo|hewlett|hp inc|omen|dell|alienware|acer|predator|micro-star|msi|gigabyte|giga-byte|asrock|huawei|honor device|samsung electronics|a4tech|bloody|redragon|glorious|wooting|nahimic|a-volute|dolby|dts|waves audio|maxxaudio|creative technology|sound blaster|focusrite|elgato|wacom|huion|xp-?pen|jabra|plantronics|sennheiser|epos|ds4windows|rewasd|x360ce|joytokey|equalizer ?apo|voicemeeter|vb-?audio|killer networking|rivet networks|qualcomm|mediatek|thrustmaster|fanatec|openrgb|signalrgb|fancontrol|fan control|afterburner|rivatuner|rtss|throttlestop|nzxt|cooler master|thermaltake|lian li|deepcool|touchpad|precision touchpad|punto|punto switcher");

    /// <summary>What the network goes through, who is connected to this computer, what would lose a machine in it or a disk.</summary>
    private static readonly Regex Nets = Words(@"\w*vpn\w*|wireguard|amnezia\w*|outline|v2ray\w*|xray|sing-?box|neko(?:ray|box)|hiddify\w*|clash\w*|mihomo|happd?|shadowsocks\w*|tailscale\w*|zerotier\w*|warp|cloudflare warp|mullvad|windscribe|radmin|hamachi\w*|adguard\w*|zapret|winws|goodbyedpi|byedpi|ciadpi|proxifier|proxycap|psiphon\w*|lantern|anydesk|teamviewer\w*|rustdesk|parsecd?|rudesktop|ammyy|\w*vnc\w*|virtualbox\w*|vboxsvc|vmware\w*|qemu\w*|docker\w*|com\.docker\w*|veracrypt|truecrypt|cryptomator|acronis\w*|veeam\w*");

    /// <summary>What works long and mustn't be broken off: packs, encodes, records, burns, copies, installs, runs somebody's script, builds a program. Open and idle it is a program like any other.</summary>
    private static readonly Regex Workers = Words(@"7z\w*|7-zip|nanazip\w*|winrar|rar|bandizip|peazip|winzip\w*|ffmpeg|handbrake\w*|obs(?:32|64)?|obs studio|streamlabs\w*|xsplit\w*|bandicam|adobe premiere\w*|adobe media encoder|after ?(?:fx|effects)|davinci resolve|resolve|vegas\w*|shotcut|kdenlive|capcut|movavi\w*|blender|rufus|\w*etcher|ventoy\w*|win32 ?disk ?imager|imgburn|ultraiso|teracopy|fastcopy|freefilesync|macrium\w*|aomei\w*|easeus\w*|setup\w*|\w*install\w*|unins\w*|msiexec|\w*update\w*|python\w*|node|javaw?|dotnet|msbuild|cargo|rustc|clang\w*|gradle\w*|matlab\w*|comfyui\w*");

    /// <summary>It has work in hand: writes a lot, or is made for long work and at it. (A browser is asked about apart: <see cref="Rules.Loading"/>; what its parts tell each other counts as written.)</summary>
    public static bool IsBusy(Program p) => p.Writes >= 1 << 20 && !IsBrowser(p) || (p.Load >= 0.3 || p.Writes >= 100 << 10) && Workers.IsMatch(Said(p));

    /// <summary>Next to nothing would come free, and it would be missed: a small helper by the clock, a folder's window.</summary>
    public static bool IsSmall(Program p) => p.Folders || p.Asked < SmallBytes && p.Load < 0.02;
    public const long SmallBytes = 40L << 20;

    /// <summary>Protection against viruses: it doesn't let itself be closed, and it needn't be.</summary>
    private static readonly Regex Guards = Words(@"kaspersky|dr\.? ?web|doctor web|eset|avast\w*|avg|avira|bitdefender|mcafee|norton|symantec|malwarebytes|360 (?:total )?security|comodo|f-secure|sophos|trend micro|windows defender|securityhealth\w*");

    /// <summary>Browsers: closed as Windows itself does it as the session ends, they keep all their windows and tabs for the next time.</summary>
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "chrome", "msedge", "browser", "opera", "opera_gx", "brave", "vivaldi", "chromium", "thorium", "firefox", "librewolf", "waterfox", "floorp", "zen" };

    public static bool IsBrowser(Program p) => Browsers.Contains(p.Exe);
    /// <summary>Of those, the ones that open their last windows again when told to in Chromium's own words.</summary>
    public static bool KeepsTabs(Program p) => IsBrowser(p) && p.Exe is not ("firefox" or "librewolf" or "waterfox" or "floorp" or "zen");

    private static string Said(Program p) => p.Exe + " | " + p.Name + " | " + p.Company;

    public static bool IsShop(Program p) => Shops.Contains(p.Exe) || ShopFolders.IsMatch(p.Path) && !p.Path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
    public static bool IsDevice(Program p) => Devices.IsMatch(Said(p)) || Devices.IsMatch(FolderWords(p.Path));
    public static bool IsNet(Program p) => Nets.IsMatch(Said(p));
    public static bool IsGuard(Program p) => Guards.IsMatch(Said(p));

    /// <summary>The folders a program lies in, without the user's name and Windows' own: "NVIDIA Corporation\NVIDIA App".</summary>
    private static string FolderWords(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        foreach (var mark in new[] { @"\Program Files\", @"\Program Files (x86)\", @"\WindowsApps\", @"\AppData\Local\", @"\AppData\Roaming\" })
            if (folder.IndexOf(mark, StringComparison.OrdinalIgnoreCase) is >= 0 and var i) folder = folder[(i + mark.Length)..];
        return folder.Contains(':') ? "" : folder.Replace('.', ' ').Replace('_', ' ');
    }

    private static readonly Regex WindowsParts = new(@"\\WindowsApps\\MicrosoftWindows\.", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static bool Listed(IReadOnlyCollection<string> list, Program p) => list.Count > 0
        && (AppList.Contains(list, p.Exe, p.Path) || list.Contains(p.Folders ? "explorer" : p.Exe, StringComparer.OrdinalIgnoreCase));

    /// <summary>Not to be touched whatever the rules say: known without the program's name, for which its file is read. Null: the rules decide.</summary>
    public static Stay? Untouched(Program p, Rules r)
    {
        if (p.Procs.Any(x => x.Id == r.Self) || p.Exe is "dynamicisland" or "atollstudy") return Stay.Own;   // this one, and the other edition of it
        if (p.Folders) return null;
        // (a console's host ended by itself would take along what runs in it)
        if (p.Exe is "openconsole" || Shell.Contains(p.Exe) && (InWindows(p.Path) || WindowsParts.IsMatch(p.Path)) || InWindows(p.Path) && !p.Open || WindowsParts.IsMatch(p.Path) || p.Procs.Any(x => x.Critical)) return Stay.Windows;
        return !p.Root.MayEnd || p.Procs.All(x => !x.MayEnd) ? Stay.Admin : null;
    }

    /// <summary>Does it stay, and why? What the user has said by a program's name comes before what is known of its kind.</summary>
    public static Stay WhyStays(Program p, Rules r)
    {
        if (Untouched(p, r) is { } always) return always;
        if (Listed(r.Never, p)) return Stay.Never;
        if (r.Mode == "only") return Listed(r.Only, p) ? Stay.Goes : Stay.NotChosen;
        if (p.Folders) return r.Mode == "back" || r.Quietly ? Stay.Open : r.KeepSmall ? Stay.Small : Stay.Goes;
        if (r.FullScreen != 0 && p.Procs.Any(x => x.Id == r.FullScreen) || p.Procs.Any(x => r.IsGame(x.Path))) return Stay.Game;
        if (IsGuard(p)) return Stay.Guard;
        if (p.Open && (r.Mode == "back" || r.Quietly && !IsBrowser(p))) return Stay.Open;
        if (r.KeepFront && r.Front != 0 && p.Procs.Any(x => x.Id == r.Front)) return Stay.Front;
        if (r.KeepHeard && p.Procs.Any(x => r.Heard.Contains(x.Id))) return Stay.Heard;
        if (r.Loading && IsBrowser(p)) return Stay.Loading;
        if (r.KeepBusy && IsBusy(p)) return Stay.Busy;
        if (r.KeepShops && IsShop(p)) return Stay.Shop;
        if (r.KeepNets && IsNet(p)) return Stay.Net;
        if (r.KeepDevices && IsDevice(p)) return Stay.Device;
        if (r.KeepSmall && IsSmall(p)) return Stay.Small;
        return Stay.Goes;
    }

    /// <summary>
    /// What the user is shown: what goes, and what stays by a rule he can change. Windows' own parts and this program aren't talked of,
    /// nor is a trifle that couldn't be closed anyway.
    /// </summary>
    public static bool Shown(Program p) => p.Why is not (Stay.Own or Stay.Windows) && (p.Why is not (Stay.Admin or Stay.Guard) || p.Open || p.Bytes >= 30L << 20);
}
