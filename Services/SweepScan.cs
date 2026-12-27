using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;

namespace DynamicIsland.Services;

/// <summary>
/// Own: what runs on this computer now, put together into programs with their names (<see cref="Sweep"/>). Not on the UI thread: files
/// are read for the names, a few milliseconds for each new one, and only of what will be spoken of: on a computer that is out of breath
/// even that is felt.
/// </summary>
public static class SweepScan
{
    private static readonly ConcurrentDictionary<string, (string Name, string Company)> Names = new(StringComparer.OrdinalIgnoreCase);

    // the look before this one: what each process had done by then
    private static readonly object Looking = new();
    private static Dictionary<(int, DateTime), ProcessList.Proc> _before = [];
    private static long _beforeAt;

    /// <summary>There was a look a while ago: the next one can tell what each program does now.</summary>
    public static bool CanCompare => Since is > 0.4 and < 60;
    private static double Since => _beforeAt == 0 ? double.MaxValue : Stopwatch.GetElapsedTime(_beforeAt).TotalSeconds;

    public static List<Sweep.Program> Look(Sweep.Rules rules)
    {
        lock (Looking)
        {
            var read = ProcessList.Read();
            ProcessList.Forget(read);
            double since = CanCompare ? Since : 0;
            var procs = read.ConvertAll(p =>
            {
                var f = ProcessList.FactsOf(p);
                bool known = _before.TryGetValue((p.Id, p.Started), out var was) && since > 0;
                return new Sweep.Proc(p.Id, p.Parent, p.Name, f.Path, p.Bytes, p.Started, f.MayEnd, f.Critical, f.Console)
                {
                    Asked = p.Asked, Load = known ? Math.Max(0, (p.Cpu - was.Cpu).TotalSeconds / since) : 0, Writes = known ? Math.Max(0, (p.Written - was.Written) / since) : 0,
                };
            });
            if (Since > 0.4) (_before, _beforeAt) = (read.ToDictionary(p => (p.Id, p.Started)), Stopwatch.GetTimestamp());
            var shown = new List<Sweep.Program>();
            foreach (var p in Sweep.Together(procs, ProcessList.OnTaskbar(), rules.Self))
            {
                if (Sweep.Untouched(p, rules) is { } always) { p.Why = always; if (!Sweep.Shown(p)) continue; }
                (p.Name, p.Company) = p.Folders ? (L.T("Папки в Проводнике"), "") : Names.GetOrAdd(p.Path, NameOf);
                p.Why = Sweep.WhyStays(p, rules);
                if (Sweep.Shown(p)) shown.Add(p);
            }
            return shown;
        }
    }

    /// <summary>For tests: how many files have been read for their names.</summary>
    internal static int FilesRead => Names.Count;

    private static (string, string) NameOf(string path)
    {
        string name = "", company = "";
        try { var v = FileVersionInfo.GetVersionInfo(path); (name, company) = (v.FileDescription ?? "", v.CompanyName ?? ""); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { /* a protected or missing file: its name will do */ }
        if (name.Trim().Length == 0 && PackageOf(path) is { Length: > 0 } package) name = package;
        return (ForegroundApp.Tidy(name, path), company.Trim());
    }

    /// <summary>"…\WindowsApps\5319275A.WhatsAppDesktop_2.2450_x64__cv1g\WhatsApp.exe" → "WhatsAppDesktop".</summary>
    internal static string PackageOf(string path)
    {
        const string mark = @"\WindowsApps\";
        int at = path.IndexOf(mark, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return "";
        var package = path[(at + mark.Length)..].Split('\\')[0].Split('_')[0];
        return package[(package.LastIndexOf('.') + 1)..];
    }
}
