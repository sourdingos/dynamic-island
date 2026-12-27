using System.IO;
using DynamicIsland.Services;
using Xunit;
using static DynamicIsland.Services.Sweep;

namespace DynamicIsland.Tests;

/// <summary>«Очистка фона»: which processes make one program, what is closed, what stays and why.</summary>
public class OwnSweepTests
{
    private static readonly DateTime T0 = new(2026, 12, 26, 8, 0, 0, DateTimeKind.Utc);
    private static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) is { Length: > 0 } w ? w : @"C:\Windows";
    private const int Explorer = 10, Me = 11;

    private static Proc P(int id, int parent, string path, double mb = 100, int age = -1, bool may = true, bool critical = false, bool console = false) =>
        new(id, parent, Path.GetFileName(path.Replace('\\', '/')), path, (long)(mb * 1048576), T0.AddSeconds(age < 0 ? id : age), may, critical, console);

    private static ProcessList.Win W(int process, string title = "x", bool folder = false) => new(process * 100, process, title, folder);

    private static readonly Proc Shell = P(Explorer, 2, Win + @"\explorer.exe"), Island = P(Me, Explorer, @"C:\Programs of mine\Atoll\DynamicIsland.exe");

    private static List<Sweep.Program> All(IEnumerable<Proc> some, params ProcessList.Win[] windows) => Together([Shell, Island, .. some], windows, Me);
    private static Sweep.Program One(List<Sweep.Program> all, string exe) => all.Single(p => p.Exe == exe);
    private static Rules R(string mode = "all") => new() { Mode = mode, Self = Me };

    private const string Chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe", Telegram = @"C:\Users\me\AppData\Roaming\Telegram Desktop\Telegram.exe",
        Discord = @"C:\Users\me\AppData\Local\Discord\app-1.0.9\Discord.exe", Steam = @"C:\Program Files (x86)\Steam\steam.exe";

    [Fact]
    public void Browser_with_its_tabs_is_one_program()
    {
        var all = All([P(20, Explorer, Chrome, 200), P(21, 20, Chrome, 300), P(22, 20, Chrome, 50), P(23, 20, @"C:\Program Files\Google\Chrome\Application\131.0\crashpad_handler.exe", 5)], W(20, "Новости"), W(20, "Почта"));
        var b = One(all, "chrome");
        Assert.Equal(4, b.Procs.Count);
        Assert.Equal(2, b.Windows.Count);
        Assert.Equal(555L * 1048576, b.Bytes);
        Assert.True(b.Open);
        Assert.True(IsBrowser(b));
        Assert.True(KeepsTabs(b));
        Assert.Equal(Stay.Goes, WhyStays(b, R()));
        Assert.Equal(Stay.Open, WhyStays(b, R("back")));   // open windows and their tabs stay
    }

    [Fact]
    public void Terminal_keeps_what_runs_in_it()
    {
        const string term = @"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.21_x64__8wekyb3d8bbwe\WindowsTerminal.exe";
        var all = All([P(30, Explorer, term), P(31, 30, @"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.21_x64__8wekyb3d8bbwe\OpenConsole.exe"),
            P(32, 30, @"C:\Program Files\PowerShell\7\pwsh.exe", console: true), P(33, 32, @"C:\Program Files\nodejs\node.exe", console: true)], W(30));
        Assert.Equal(4, One(all, "windowsterminal").Procs.Count);
        Assert.DoesNotContain(all, p => p.Exe is "node" or "pwsh");
        Assert.Equal(Stay.Open, WhyStays(One(all, "windowsterminal"), R("back")));

        // a console started from the Start menu is shown by the terminal too, though it is no child of it: neither is its host
        all = All([P(30, Explorer, term), P(34, Explorer, Win + @"\System32\cmd.exe", console: true), P(35, 34, @"C:\Program Files\nodejs\node.exe", console: true),
            P(36, 3, @"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.21_x64__8wekyb3d8bbwe\OpenConsole.exe")], W(30));
        Assert.Equal(4, One(all, "windowsterminal").Procs.Count);
        Assert.DoesNotContain(all, p => p.Exe is "node" or "cmd" or "openconsole");
        // no terminal is open: a host alone isn't spoken of, its end would be the end of what runs in it
        all = All([P(36, 3, @"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.21_x64__8wekyb3d8bbwe\OpenConsole.exe")]);
        Assert.Equal(Stay.Windows, WhyStays(One(all, "openconsole"), R()));
    }

    [Fact]
    public void Program_started_by_another_is_not_its_part()
    {
        var all = All([P(40, Explorer, Telegram), P(41, 40, Chrome), P(42, 41, Chrome), P(43, Explorer, Steam), P(44, 43, @"C:\Program Files (x86)\Steam\bin\cef\cef.win7x64\steamwebhelper.exe"),
            P(45, 43, @"C:\Program Files (x86)\Steam\steamapps\common\Some Game\game.exe"), P(46, Me, Discord), P(47, 46, Discord)], W(40), W(41), W(45));
        Assert.Single(One(all, "telegram").Procs);
        Assert.Equal(2, One(all, "chrome").Procs.Count);
        Assert.Equal(2, One(all, "steam").Procs.Count);
        Assert.Single(One(all, "game").Procs);
        Assert.False(IsShop(One(all, "game")));
        Assert.Equal(Stay.Shop, WhyStays(One(all, "steam"), R()));
        Assert.Equal(Stay.Goes, WhyStays(One(all, "steam"), R() with { KeepShops = false }));
        // started from the island: a program by itself, and it may go
        Assert.Equal(Stay.Goes, WhyStays(One(all, "discord"), R()));
        Assert.Equal(Stay.Own, WhyStays(One(all, "dynamicisland"), R()));
    }

    [Fact]
    public void Web_views_belong_to_their_hosts()
    {
        const string view = @"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\131.0\msedgewebview2.exe";
        var all = All([P(50, Me, view), P(51, 50, view), P(52, 3, Win + @"\SystemApps\MicrosoftWindows.Client.CBS_x\SearchHost.exe"), P(53, 52, view), P(54, Explorer, @"C:\Program Files\Some Mail\mail.exe"), P(55, 54, view)]);
        Assert.Equal(3, One(all, "dynamicisland").Procs.Count);
        Assert.Equal(Stay.Windows, WhyStays(One(all, "searchhost"), R()));
        Assert.Equal(2, One(all, "searchhost").Procs.Count);
        Assert.Equal(2, One(all, "mail").Procs.Count);
        Assert.DoesNotContain(all, p => p.Exe == "msedgewebview2");
    }

    [Fact]
    public void Hidden_script_hides_nothing()
    {
        // a console nobody sees is Windows' own and stays; what it has started is a program that can be closed
        var all = All([P(60, Explorer, Win + @"\System32\cmd.exe", console: true), P(61, 60, Win + @"\System32\conhost.exe"), P(62, 60, @"C:\Tools\Server\server.exe", console: true)]);
        Assert.Equal(Stay.Windows, WhyStays(One(all, "cmd"), R()));
        Assert.Equal(Stay.Goes, WhyStays(One(all, "server"), R()));
        // the same with its window on the taskbar is one program that is open
        var seen = All([P(60, Explorer, Win + @"\System32\cmd.exe", console: true), P(62, 60, @"C:\Tools\Server\server.exe", console: true)], W(60));
        Assert.Equal(2, One(seen, "cmd").Procs.Count);
        Assert.Equal(Stay.Goes, WhyStays(One(seen, "cmd"), R()));
        Assert.Equal(Stay.Open, WhyStays(One(seen, "cmd"), R("back")));
    }

    [Fact]
    public void Number_given_again_makes_no_parent()
    {
        var all = All([P(70, Explorer, Telegram, age: 900), P(71, 70, @"C:\Users\me\AppData\Roaming\Telegram Desktop\Updater.exe", age: 20)]);
        Assert.Single(One(all, "telegram").Procs);
        Assert.Single(One(all, "updater").Procs);
    }

    [Fact]
    public void Windows_itself_is_left_alone()
    {
        var all = All([P(80, 3, Win + @"\System32\sihost.exe"), P(81, 3, Win + @"\ImmersiveControlPanel\SystemSettings.exe"), P(82, Explorer, Win + @"\System32\notepad.exe"), P(83, 3, ""),
            P(84, 3, @"C:\Program Files\WindowsApps\MicrosoftWindows.Client.WebExperience_1_x64__cw5n1h2txyewy\Widgets.exe"), P(85, Explorer, @"C:\Program Files\Common Files\microsoft shared\ink\TabTip.exe"),
            P(86, 3, @"C:\Vendor\important.exe", critical: true), P(87, Explorer, @"C:\Program Files\Admin Tool\tool.exe", may: false)], W(82));
        foreach (var exe in new[] { "explorer", "sihost", "systemsettings", "widgets", "important" }) Assert.Equal(Stay.Windows, WhyStays(One(all, exe), R()));
        Assert.Equal(Stay.Goes, WhyStays(One(all, "notepad"), R()));
        Assert.Equal(Stay.Admin, WhyStays(One(all, "tool"), R()));
        Assert.DoesNotContain(all, p => p.Path.Length == 0);
        Sweep.Program As(Stay why, double mb, bool open = false)
        {
            var p = new Sweep.Program { Key = "x", Root = P(1, 0, Telegram, mb), Why = why };
            p.Procs.Add(p.Root);
            if (open) p.Windows.Add(W(1));
            return p;
        }
        Assert.False(Shown(As(Stay.Windows, 500)));
        Assert.False(Shown(As(Stay.Own, 500)));
        Assert.True(Shown(As(Stay.Admin, 500)));
        Assert.True(Shown(As(Stay.Admin, 1, open: true)));
        Assert.False(Shown(As(Stay.Admin, 1)));   // a trifle that can't be closed: not worth a row
        Assert.True(Shown(As(Stay.Goes, 1)));
    }

    [Fact]
    public void Folders_close_and_the_Explorer_stays()
    {
        var all = All([], W(Explorer, "Документы", folder: true), W(Explorer, "Загрузки", folder: true));
        var folders = all.Single(p => p.Folders);
        Assert.Equal(2, folders.Windows.Count);
        Assert.Equal(0, folders.Bytes);
        Assert.Equal(Stay.Small, WhyStays(folders, R()));   // nothing comes free: why take them away
        Assert.Equal(Stay.Goes, WhyStays(folders, R() with { KeepSmall = false }));
        Assert.Equal(Stay.Open, WhyStays(folders, R("back")));
        Assert.Equal(Stay.Never, WhyStays(folders, R() with { Never = ["explorer"] }));
        Assert.Equal(Stay.Windows, WhyStays(One(all.Where(p => !p.Folders).ToList(), "explorer"), R()));
    }

    [Fact]
    public void Rules_one_after_another()
    {
        var all = All([P(90, Explorer, Telegram), P(91, Explorer, Discord), P(92, Explorer, Chrome), P(93, Explorer, @"D:\Games\Big Game\bin\biggame.exe")], W(92), W(93));
        var (telegram, discord, chrome, game) = (One(all, "telegram"), One(all, "discord"), One(all, "chrome"), One(all, "biggame"));
        Assert.Equal(Stay.Goes, WhyStays(telegram, R("back")));
        Assert.Equal(Stay.Heard, WhyStays(discord, R("back") with { Heard = new HashSet<int> { 91 } }));
        Assert.Equal(Stay.Goes, WhyStays(discord, R("back") with { Heard = new HashSet<int> { 91 }, KeepHeard = false }));
        Assert.Equal(Stay.Front, WhyStays(chrome, R() with { Front = 92, KeepFront = true }));
        Assert.Equal(Stay.Goes, WhyStays(chrome, R() with { Front = 92 }));
        Assert.Equal(Stay.Loading, WhyStays(chrome, R() with { Loading = true }));
        Assert.Equal(Stay.Goes, WhyStays(telegram, R() with { Loading = true }));
        Assert.Equal(Stay.Game, WhyStays(game, R() with { IsGame = p => p.Contains("Big Game") }));
        Assert.Equal(Stay.Game, WhyStays(game, R() with { FullScreen = 93 }));
        // by a name, a file, a folder
        Assert.Equal(Stay.Never, WhyStays(telegram, R() with { Never = ["Telegram"] }));
        Assert.Equal(Stay.Never, WhyStays(chrome, R() with { Never = [Chrome] }));
        Assert.Equal(Stay.Never, WhyStays(discord, R() with { Never = [@"C:\Users\me\AppData\Local\Discord"] }));
        // only these: whatever else is so
        var only = R("only") with { Only = ["discord"], Heard = new HashSet<int> { 91 } };
        Assert.Equal(Stay.Goes, WhyStays(discord, only));
        Assert.Equal(Stay.NotChosen, WhyStays(telegram, only));
        Assert.Equal(Stay.Never, WhyStays(discord, only with { Never = ["discord"] }));
    }

    [Fact]
    public void Who_has_work_in_hand_is_left_to_it()
    {
        Sweep.Program Doing(string path, double load, double kbytes, string name = "")
        {
            var p = P(94, Explorer, path) with { Load = load, Writes = kbytes * 1024 };
            var one = Assert.Single(Together([Shell, p], [], Me), x => x.Exe == Path.GetFileNameWithoutExtension(path.Replace('\\', '/')).ToLowerInvariant());
            one.Name = name;
            return one;
        }
        const string copier = @"C:\Program Files\Some Copier\copier.exe", archiver = @"C:\Program Files\7-Zip\7zG.exe";
        Assert.Equal(Stay.Busy, WhyStays(Doing(copier, 0.1, 3000), R()));            // writes megabytes: whoever it is
        Assert.Equal(Stay.Busy, WhyStays(Doing(copier, 0.1, 3000), R("back")));
        Assert.Equal(Stay.Goes, WhyStays(Doing(copier, 0.1, 3000), R() with { KeepBusy = false }));
        Assert.Equal(Stay.Goes, WhyStays(Doing(copier, 2, 20), R()));                // only busy with itself: that is what one wants to be rid of
        Assert.Equal(Stay.Busy, WhyStays(Doing(archiver, 1, 0), R()));               // made for long work, and at it
        Assert.Equal(Stay.Busy, WhyStays(Doing(archiver, 0, 200), R()));
        Assert.Equal(Stay.Goes, WhyStays(Doing(archiver, 0.05, 4), R()));            // open and idle
        Assert.Equal(Stay.Busy, WhyStays(Doing(@"C:\Users\me\Downloads\Some Setup 2.1.exe", 0.6, 0), R()));
        Assert.Equal(Stay.Busy, WhyStays(Doing(@"C:\Program Files\obs-studio\bin\64bit\obs64.exe", 0.1, 700, "OBS Studio"), R()));
        Assert.Equal(Stay.Busy, WhyStays(Doing(@"C:\AI\ComfyUI\python_embeded\python.exe", 0.9, 0, "Python"), R()));   // draws a picture…
        Assert.Equal(Stay.Goes, WhyStays(Doing(@"C:\AI\ComfyUI\python_embeded\python.exe", 0.01, 0, "Python"), R()));  // …and waits for the next one
        Assert.Equal(Stay.Goes, WhyStays(Doing(Chrome, 1, 5000), R()));              // a browser: only a download holds it
        Assert.Equal(Stay.Never, WhyStays(Doing(copier, 0, 3000), R() with { Never = ["copier"] }));
        Assert.Equal(Stay.Goes, WhyStays(Doing(copier, 0, 3000), R("only") with { Only = ["copier"] }));
    }

    /// <summary>A program told to end that still writes isn't ended: this one writes, and is seen at it.</summary>
    [Fact]
    public void One_that_writes_is_seen_at_it()
    {
        var me = ProcessList.Read().Find(p => p.Id == Environment.ProcessId);
        if (me.Written == 0) return;   // (Wine doesn't tell)
        var file = Path.GetTempFileName();
        using ManualResetEventSlim begun = new(), enough = new();
        var writing = new Thread(() =>   // (of its own: the pool's may all be taken by the other tests)
        {
            var piece = new byte[64 << 10];
            using var f = File.Create(file);
            for (; !enough.Wait(20); begun.Set()) { f.Position = 0; f.Write(piece); f.Flush(); }
        });
        writing.Start();
        Assert.True(begun.Wait(10_000));
        using (var held = new SweepCloser.Held([new Proc(me.Id, me.Parent, me.Name, "", me.Bytes, me.Started)]))
        {
            Assert.False(held.Gone);
            Assert.Contains(me.Id, held.Alive);
            Assert.True(held.Work(reckoning: false));
        }
        enough.Set();
        writing.Join();
        File.Delete(file);
    }

    [Fact]
    public void What_takes_next_to_nothing_stays()
    {
        Sweep.Program Of(double mb, double asked, double load)
        {
            var one = Together([Shell, P(95, Explorer, @"C:\Program Files\Helper\helper.exe", mb) with { Asked = (long)(asked * 1048576), Load = load }], [], Me);
            return One(one, "helper");
        }
        Assert.Equal(Stay.Small, WhyStays(Of(12, 25, 0), R()));
        Assert.Equal(Stay.Small, WhyStays(Of(12, 25, 0), R("back")));
        Assert.Equal(Stay.Goes, WhyStays(Of(12, 25, 0), R() with { KeepSmall = false }));
        Assert.Equal(Stay.Goes, WhyStays(Of(12, 25, 0.1), R()));    // small, but it keeps the processor busy
        Assert.Equal(Stay.Goes, WhyStays(Of(12, 300, 0), R()));     // most of it is put away by Windows this moment: it is large all the same
        Assert.Equal(Stay.Goes, WhyStays(Of(90, 0, 0), R()));
    }

    [Fact]
    public void With_a_game_only_what_asks_nothing_goes()
    {
        var all = All([P(96, Explorer, Telegram), P(97, Explorer, Chrome), P(98, Explorer, @"C:\Program Files\Office\writer.exe")], W(97), W(98), W(Explorer, "Документы", folder: true));
        var quietly = R() with { Quietly = true, KeepSmall = false };
        Assert.Equal(Stay.Goes, WhyStays(One(all, "telegram"), quietly));
        Assert.Equal(Stay.Goes, WhyStays(One(all, "chrome"), quietly));     // keeps its windows without a question
        Assert.Equal(Stay.Open, WhyStays(One(all, "writer"), quietly));
        Assert.Equal(Stay.Open, WhyStays(all.Single(p => p.Folders), quietly));
        Assert.Equal(Stay.Goes, WhyStays(One(all, "writer"), quietly with { Mode = "only", Only = ["writer"] }));   // chosen by the user himself
    }

    [Fact]
    public void Names_are_asked_only_of_what_is_spoken_of()
    {
        var all = All([P(80, 3, Win + @"\System32\sihost.exe"), P(87, Explorer, @"C:\Program Files\Admin Tool\tool.exe", may: false), P(90, Explorer, Telegram)]);
        Assert.Equal(Stay.Own, Untouched(One(all, "dynamicisland"), R()));
        Assert.Equal(Stay.Windows, Untouched(One(all, "sihost"), R()));
        Assert.Equal(Stay.Admin, Untouched(One(all, "tool"), R()));
        Assert.Null(Untouched(One(all, "telegram"), R()));
    }

    private static Sweep.Program Named(string path, string name, string company)
    {
        var root = P(200, Explorer, path);
        var p = new Sweep.Program { Key = path.ToLowerInvariant(), Root = root, Name = name, Company = company };
        p.Procs.Add(root);
        return p;
    }

    [Theory]
    [InlineData(@"C:\Program Files\LGHUB\lghub.exe", "LGHUB", "Logitech, Inc.", Stay.Device)]
    [InlineData(@"C:\Program Files\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA Overlay.exe", "NVIDIA Overlay", "NVIDIA Corporation", Stay.Device)]
    [InlineData(@"C:\Program Files (x86)\Razer\Synapse3\Razer Synapse 3.exe", "Razer Synapse", "Razer Inc.", Stay.Device)]
    [InlineData(@"C:\Users\me\AppData\Local\Yandex\Punto Switcher\punto.exe", "Punto Switcher", "Yandex LLC", Stay.Device)]
    [InlineData(@"C:\Program Files\AutoHotkey\v2\AutoHotkey64.exe", "AutoHotkey 64-bit", "AutoHotkey Foundation LLC", Stay.Device)]
    [InlineData(@"C:\Program Files\PowerToys\PowerToys.exe", "PowerToys Runner", "Microsoft Corporation", Stay.Device)]
    [InlineData(@"C:\Program Files\StartAllBack\StartAllBackCfg.exe", "StartAllBack", "www.startallback.com", Stay.Device)]
    [InlineData(@"C:\Users\me\AppData\Local\FluxSoftware\Flux\flux.exe", "f.lux", "f.lux Software LLC", Stay.Device)]
    [InlineData(@"C:\Program Files\Influx\influx.exe", "Influx", "Somebody", Stay.Goes)]
    [InlineData(@"C:\Program Files\AmneziaVPN\AmneziaVPN.exe", "AmneziaVPN", "AmneziaVPN", Stay.Net)]
    [InlineData(@"C:\Program Files\Hiddify\Hiddify.exe", "Hiddify", "hiddify", Stay.Net)]
    [InlineData(@"C:\Program Files\AnyDesk\AnyDesk.exe", "AnyDesk", "AnyDesk Software GmbH", Stay.Net)]
    [InlineData(@"C:\Program Files\Oracle\VirtualBox\VirtualBoxVM.exe", "VirtualBox Virtual Machine", "Oracle", Stay.Net)]
    [InlineData(@"C:\Program Files\Riot Vanguard\vgtray.exe", "Vanguard tray notification.", "Riot Games, Inc.", Stay.Shop)]
    [InlineData(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe", "EpicGamesLauncher", "Epic Games, Inc.", Stay.Shop)]
    [InlineData(@"C:\Program Files (x86)\Kaspersky Lab\Kaspersky 21\avpui.exe", "Kaspersky", "AO Kaspersky Lab", Stay.Guard)]
    [InlineData(@"C:\Program Files\Microsoft OneDrive\OneDrive.exe", "Microsoft OneDrive", "Microsoft Corporation", Stay.Goes)]
    [InlineData(@"C:\Program Files\Microsoft Office\root\Office16\OUTLOOK.EXE", "Microsoft Outlook", "Microsoft Corporation", Stay.Goes)]
    [InlineData(@"C:\Program Files\Intelligent Reader\reader.exe", "Intelligent Reader", "Racer Soft", Stay.Goes)]
    [InlineData(@"C:\Program Files\WindowsApps\5319275A.WhatsAppDesktop_2.2450_x64__cv1g\WhatsApp.exe", "WhatsApp", "WhatsApp Inc.", Stay.Goes)]
    [InlineData(@"C:\Users\Dell\AppData\Local\Programs\Notes\Notes.exe", "Notes", "Somebody", Stay.Goes)]   // the user's name is no device
    public void Kinds_by_their_names(string path, string name, string company, Stay expected) => Assert.Equal(expected, WhyStays(Named(path, name, company), R()));

    [Fact]
    public void Words_of_a_command_line()
    {
        Assert.Equal("-silent", ProcessList.ArgumentsOf(@"""C:\Program Files (x86)\Steam\steam.exe"" -silent"));
        Assert.Equal("--a \"b c\"", ProcessList.ArgumentsOf("C:\\x.exe --a \"b c\" "));
        Assert.Equal("", ProcessList.ArgumentsOf(@"""C:\Program Files\x.exe"""));
        Assert.Equal("", ProcessList.ArgumentsOf(@"C:\x.exe"));
        Assert.Equal("", ProcessList.ArgumentsOf(""));
        Assert.Equal("WhatsAppDesktop", SweepScan.PackageOf(@"C:\Program Files\WindowsApps\5319275A.WhatsAppDesktop_2.2450_x64__cv1g\WhatsApp.exe"));
        Assert.Equal("", SweepScan.PackageOf(Chrome));
    }

    [Fact]
    public void Console_programs_by_their_header()
    {
        string File(short subsystem)
        {
            var b = new byte[512];
            b[0] = (byte)'M'; b[1] = (byte)'Z';
            BitConverter.GetBytes(0x80).CopyTo(b, 0x3C);
            BitConverter.GetBytes(subsystem).CopyTo(b, 0x80 + 24 + 68);
            var f = Path.Combine(Path.GetTempPath(), "sweep-" + Guid.NewGuid().ToString("N") + ".exe");
            System.IO.File.WriteAllBytes(f, b);
            return f;
        }
        var (console, window) = (File(3), File(2));
        try
        {
            Assert.True(ProcessList.IsConsole(console));
            Assert.False(ProcessList.IsConsole(window));
            Assert.False(ProcessList.IsConsole(window + ".none"));
        }
        finally { System.IO.File.Delete(console); System.IO.File.Delete(window); }
    }

    [Fact]
    public void Settings_come_careful()
    {
        var s = new Settings();
        Assert.True(s.SweepAsk);           // the list is seen before anything is closed
        Assert.False(s.SweepForce);
        Assert.False(s.SweepWithGame);
        Assert.False(s.KeysOffInGames);
        s.SweepMode = "?"; s.SweepNever = null!; s.KeysOffIn = null!;
        s.BringOwn();
        Assert.Equal("all", s.SweepMode);
        Assert.NotNull(s.SweepNever);
        Assert.NotNull(s.KeysOffIn);
    }
}
