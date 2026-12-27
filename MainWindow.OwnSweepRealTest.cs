#if DEBUG   // real programs closed by «Очистка фона»: not in the release build
using System.Diagnostics;
using System.IO;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; sweepreal": programs that stand in for others' (tests\StandIn, its folder in ATOLL_STANDIN) are started, closed and
/// started again: one with children, one that asks, one that hides, one that doesn't listen… "sweepbrowsers": the browsers that are there,
/// with pages of our own in two windows. Only these are ever closed: the list "only" holds their folders alone.
/// </summary>
public partial class MainWindow
{
    private async Task OwnSweepRealAsync(string folder, Action<string, bool> check)
    {
        var from = Environment.GetEnvironmentVariable("ATOLL_STANDIN") ?? "";
        if (!File.Exists(Path.Combine(from, "StandIn.exe"))) { check("the program that stands in is there: " + from, false); return; }
        _sweepReal = true;
        try { await CloseStandIns(folder, from, check); }
        finally
        {
            foreach (var p in ProcessList.Read().Where(p => ProcessList.FactsOf(p).Path.Contains(@"\Atoll stand-ins ", StringComparison.OrdinalIgnoreCase)))
                try { using var left = Process.GetProcessById(p.Id); left.Kill(); } catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { /* gone already */ }
        }
    }

    private async Task CloseStandIns(string folder, string from, Action<string, bool> check)
    {
        var home = Path.Combine(Path.GetTempPath(), "Atoll stand-ins " + Environment.ProcessId, "Programs of nobody");
        var log = Path.Combine(home, "log.txt");
        string Said() => File.Exists(log) ? File.ReadAllText(log) : "";
        var kinds = new[] { ("Plain", "plain", 2), ("Asks", "asks", 0), ("Slow", "slow", 0), ("Tray", "tray", 0), ("Hidden", "hidden", 1), ("Deaf", "deaf", 0), ("Refuses", "refuses", 0), ("Nothing", "none", 0), ("Works", "works", 0), ("Big", "big", 0), ("Saves", "saves", 0) };
        foreach (var (name, how, children) in kinds)
        {
            var at = Path.Combine(home, name);
            Directory.CreateDirectory(at);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(at, Path.GetFileName(f) == "StandIn.exe" ? name + ".exe" : Path.GetFileName(f)));
            Process.Start(new ProcessStartInfo(Path.Combine(at, name + ".exe"), $"{how} \"{log}\" {children} \"some words\"") { UseShellExecute = false })!.Dispose();
        }
        var clock = Stopwatch.StartNew();
        while (Said().Split('\n').Count(l => l.Contains(": ready")) < kinds.Length - 1 && clock.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(200);
        await Task.Delay(1500);
        check($"they run, after {clock.ElapsedMilliseconds} ms: {Said().Split('\n').Count(l => l.Contains(": ready some words"))} of {kinds.Length - 1} are ready", Said().Split('\n').Count(l => l.Contains(": ready some words")) == kinds.Length - 1);

        // ---- the whole computer looked at, nothing touched
        var rules = SweepRules() with { Mode = "back", KeepHeard = false };
        static TimeSpan Spent() { using var me = Process.GetCurrentProcess(); return me.TotalProcessorTime; }
        var look = Stopwatch.StartNew();
        var spent = Spent();
        await Task.Run(() => SweepScan.Look(rules));
        Log.Write($"own: the first look: {look.ElapsedMilliseconds} ms, {(Spent() - spent).TotalMilliseconds:0} ms of the processor; {SweepScan.FilesRead} files read for their names, {ProcessList.FilesRead} for their kind, {ProcessList.Read().Count} processes");
        await Task.Delay(700);
        look.Restart(); spent = Spent();
        var all = await Task.Run(() => SweepScan.Look(rules));   // the second tells who is doing something
        for (int i = 0; i < 49; i++) await Task.Run(() => SweepScan.Look(rules));
        Log.Write($"own: {all.Count} programs seen, the next looks {look.ElapsedMilliseconds / 50.0:0.0} ms each, {(Spent() - spent).TotalMilliseconds / 50:0.0} ms of the processor");
        foreach (var p in all.OrderByDescending(p => p.Bytes).Take(40)) Log.Write($"own:    {p.Name} | {p.Exe} | {p.Company} | {p.Procs.Count} processes, {p.Bytes >> 20} MB of {p.Asked >> 20}, {p.Load:0.00} processors, writes {p.Writes / 1024:0} KB/s, {p.Windows.Count} windows | {p.Why}");
        int same = 0, other = 0, untold = 0;
        foreach (var p in ProcessList.Read())
        {
            var path = Native.ProcessPath((uint)p.Id);
            if (path.Length == 0) continue;
            if (ProcessList.MadeForConsole(p.Id) is not { } told) untold++; else if (told == ProcessList.IsConsole(path)) same++; else other++;
        }
        check($"for a console or not: Windows says the same as the files ({same}; otherwise {other}, not told {untold})", other == 0 && same > untold);
        Sweep.Program? Of(string name) => all.Find(p => p.Exe == name.ToLowerInvariant());
        check("each is a program by itself", kinds.All(k => Of(k.Item1) != null));
        check($"its children are its own: {Of("Plain")?.Procs.Count}, {Of("Hidden")?.Procs.Count}", Of("Plain")?.Procs.Count == 3 && Of("Hidden")?.Procs.Count == 2);
        check("who has a window and who hasn't: " + string.Join(", ", all.Where(p => p.Path.StartsWith(home, StringComparison.OrdinalIgnoreCase) && p.Open).Select(p => p.Exe).Order()),
            all.Where(p => p.Path.StartsWith(home, StringComparison.OrdinalIgnoreCase) && p.Open).Select(p => p.Exe).Order().SequenceEqual(["asks", "plain", "slow", "tray"]));
        check("«Только фон» leaves what is open, what is at work and what takes next to nothing", Of("Plain")?.Why == Sweep.Stay.Open && Of("Tray")?.Why == Sweep.Stay.Open && Of("Works")?.Why == Sweep.Stay.Busy && Of("Nothing")?.Why == Sweep.Stay.Small && Of("Big")?.Why == Sweep.Stay.Goes);
        var strict = await Task.Run(() => SweepScan.Look(rules with { KeepBusy = false, KeepSmall = false }));
        check("…unless they may go", strict.Find(p => p.Exe == "works")?.Why == Sweep.Stay.Goes && strict.Find(p => p.Exe == "nothing")?.Why == Sweep.Stay.Goes);
        check("this program, the Explorer and Windows' own aren't on the list", all.All(p => p.Procs.All(x => x.Id != Environment.ProcessId)) && Of("explorer") == null && Of("svchost") == null);

        // ---- closed: only these
        _settings.SweepMode = "only"; _settings.SweepOnly = [home]; _settings.SweepNever.Clear(); _settings.SweepForce = false; _settings.SweepUnload = false;
        TabHome.IsChecked = true;
        Expand();
        await Task.Delay(500);
        _settings.SweepAsk = true;
        PressSweep();
        for (int i = 0; i < 50 && _sweepNow.Count == 0; i++) await Task.Delay(200);
        await Task.Delay(1200);
        Snap(folder, "sweepreal-list");
        var chosen = _sweepNow.FindAll(SweepTicked);
        check($"{chosen.Count} to close, no other", chosen.Count == kinds.Length && chosen.All(p => p.Path.StartsWith(home, StringComparison.OrdinalIgnoreCase)));
        if (chosen.Any(p => !p.Path.StartsWith(home, StringComparison.OrdinalIgnoreCase))) return;
        clock.Restart();
        await SweepGo(chosen, force: false);
        long took = clock.ElapsedMilliseconds;
        Snap(folder, "sweepreal-done");
        string Ends(string name) => _sweepEnds.FirstOrDefault(e => e.Key.EndsWith("\\" + name.ToLowerInvariant() + ".exe")).Value?.ToString() ?? "gone";
        bool Lives(string name) => Process.GetProcessesByName(name) is { Length: > 0 };
        check($"done in {took} ms: " + string.Join(", ", kinds.Select(k => k.Item1 + " " + Ends(k.Item1) + (Lives(k.Item1) ? ", lives" : ""))), _sweepDone is { } said && said.Closed == kinds.Length - 2 && said.Of == kinds.Length);
        check("the one that asks stays, and says so", Ends("Asks") == "Asks" && Lives("Asks"));
        check("the one that refuses stays, and hears that the session goes on", Ends("Refuses") == "Refuses" && Lives("Refuses") && Said().Contains("Refuses: session goes on"));
        check("with a window: closed by its cross, its children too", !Lives("Plain") && Said().Contains("Plain: bye") && !Said().Contains("Plain: asked to end"));
        check("has something to do yet as its window has gone, which was hidden first: let to finish", !Lives("Slow") && Said().Contains("Slow: written"));
        check("writes long after it was told that the session ends: let to finish", !Lives("Saves") && Said().Contains("Saves: session ends") && Said().Contains("Saves: written"));
        check("hides on its cross: told that the session ends, goes by itself", !Lives("Tray") && Said().Contains("Tray: hides") && Said().Contains("Tray: session ends") && Said().Contains("Tray: bye"));
        check("without a window: told the same", !Lives("Hidden") && Said().Contains("Hidden: session ends") && Said().Contains("Hidden: bye"));
        check("doesn't listen, has nothing to listen with: ended", !Lives("Deaf") && Said().Contains("Deaf: session ends") && !Said().Contains("Deaf: bye") && !Lives("Nothing"));

        // ---- and back
        bool words = ProcessList.CommandLine(Environment.ProcessId).Length > 0;   // Wine doesn't tell them
        int Ready() => Said().Split('\n').Count(l => l.Contains(words ? ": ready some words" : ": ready"));
        int had = Ready();
        await SweepBack();
        clock.Restart();
        int speak = kinds.Length - (words ? 3 : 2);   // the one without a window says nothing, unless it has lost its words; two never went
        while (Ready() < had + speak && clock.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(200);
        check($"started again{(words ? " with the words they had" : "")}: {Ready() - had} of {speak}", Ready() == had + speak && _sweepGone.Count == 0);

        // ---- by force
        _sweepAt = 0;
        await Task.Delay(1500);
        await LookAtPrograms();
        chosen = _sweepNow.FindAll(SweepTicked);
        if (chosen.Any(p => !p.Path.StartsWith(home, StringComparison.OrdinalIgnoreCase))) return;
        await SweepGo(chosen, force: true);
        check("by force all of them go: " + _sweepDone, _sweepDone is { } d && d.Closed == d.Of && d.Of == kinds.Length && kinds.All(k => !Lives(k.Item1)));
        _settings.SweepMode = "all"; _settings.SweepOnly.Clear();
        _sweepGone.Clear(); _sweepNow = []; _sweepEnds.Clear(); _sweepDone = null; _sweepAt = 0;
        CloseHomeWidget();
        try { Directory.Delete(Path.GetDirectoryName(home)!, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* one of them is still on its way out */ }
    }

    private async Task OwnSweepBrowsersAsync(string folder, Action<string, bool> check)
    {
        var pages = Path.Combine(Path.GetTempPath(), "Atoll pages " + Environment.ProcessId);
        Directory.CreateDirectory(pages);
        string Page(string name) { var f = Path.Combine(pages, name + ".html"); File.WriteAllText(f, $"<!doctype html><title>{name}</title><h1>{name}</h1>"); return new Uri(f).AbsoluteUri; }
        string[] one = [Page("First page"), Page("Second page")], two = [Page("Third page")];
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        foreach (var (name, exe, chromium) in new[] { ("Chrome", pf + @"\Google\Chrome\Application\chrome.exe", true), ("Edge", pf86 + @"\Microsoft\Edge\Application\msedge.exe", true), ("Firefox", pf + @"\Mozilla Firefox\firefox.exe", false) })
        {
            if (!File.Exists(exe)) { Log.Write("own: no " + name); continue; }
            var profile = Path.Combine(pages, name);
            Directory.CreateDirectory(profile);
            string own = chromium ? $"--user-data-dir=\"{profile}\" --no-first-run --no-default-browser-check --disable-component-update --disable-background-networking --disable-sync" : $"-no-remote -profile \"{profile}\"";
            if (!chromium) File.WriteAllText(Path.Combine(profile, "user.js"), "user_pref(\"browser.aboutwelcome.enabled\", false);\nuser_pref(\"datareporting.policy.dataSubmissionEnabled\", false);\nuser_pref(\"app.update.enabled\", false);\nuser_pref(\"browser.shell.checkDefaultBrowser\", false);\n");
            void Open(string words) => Process.Start(new ProcessStartInfo(exe, own + " " + words) { UseShellExecute = false })?.Dispose();
            Open(string.Join(' ', one));
            await Task.Delay(9000);
            if (chromium) { Open("--new-window " + two[0]); await Task.Delay(4000); }
            var rules = SweepRules() with { Mode = "only", Only = [exe], KeepHeard = false };
            var found = (await Task.Run(() => SweepScan.Look(rules))).FindAll(p => p.Why == Sweep.Stay.Goes);
            check($"{name}: one program, {found.Sum(p => p.Procs.Count)} processes, windows: {string.Join(" / ", found.SelectMany(p => p.Windows).Select(w => w.Title))}", found.Count == 1 && found[0].Procs.Count > 2 && found[0].Windows.Count == (chromium ? 2 : 1) && Sweep.IsBrowser(found[0]));
            if (found.Count != 1) continue;
            var how = SweepCloser.Remember(found[0]);
            var clock = Stopwatch.StartNew();
            var end = await Task.Run(() => SweepCloser.Close(found[0]));
            check($"{name}: {end} in {clock.ElapsedMilliseconds} ms, none of it is left", end == SweepCloser.End.Closed && Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Length == 0);
            if (chromium)
            {
                var kept = Path.Combine(profile, "Default", "Preferences");
                var said = File.Exists(kept) ? System.Text.RegularExpressions.Regex.Match(File.ReadAllText(kept), "\"exit_type\":\"(\\w*)\"").Groups[1].Value : "?";
                check($"{name}: it takes that for the session's end, not for a crash: {said}", said == "SessionEnded");
                check($"{name}: it is told to open its last windows again: {how.Arguments}", how.Arguments == "--restore-last-session" && how.WasOpen);
                Open(how.Arguments);
                await Task.Delay(9000);
                var again = (await Task.Run(() => SweepScan.Look(rules))).FindAll(p => p.Why == Sweep.Stay.Goes);
                check($"{name}: both windows are back: {string.Join(" / ", again.SelectMany(p => p.Windows).Select(w => w.Title))}", again.Count == 1 && again[0].Windows.Count == 2);
                SweepShot(folder, "sweep-" + name.ToLowerInvariant());
                foreach (var p in again) await Task.Run(() => SweepCloser.Close(p, force: true));
            }
            else check($"{name}: its windows and tabs are written down", File.Exists(Path.Combine(profile, "sessionstore.jsonlz4")) || Directory.Exists(Path.Combine(profile, "sessionstore-backups")));
        }
        try { Directory.Delete(pages, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The whole screen as it is.</summary>
    private static void SweepShot(string folder, string name)
    {
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var b = new System.Drawing.Bitmap(s.Width, s.Height);
        using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.X, s.Y, 0, 0, b.Size);
        b.Save(Path.Combine(folder, name + ".png"));
    }
}
#endif
