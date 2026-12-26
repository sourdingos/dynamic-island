using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;

namespace DynamicIsland.Services;

/// <summary>
/// Own: what runs on this computer now, put together into programs with their names (<see cref="Sweep"/>). Not on the UI thread: files
/// are read for the names, a few milliseconds for each new one.
/// </summary>
public static class SweepScan
{
    private static readonly ConcurrentDictionary<string, (string Name, string Company)> Names = new(StringComparer.OrdinalIgnoreCase);

    public static List<Sweep.Program> Look(Sweep.Rules rules)
    {
        var read = ProcessList.Read();
        ProcessList.Forget(read);
        var procs = read.ConvertAll(p =>
        {
            var f = ProcessList.FactsOf(p);
            return new Sweep.Proc(p.Id, p.Parent, p.Name, f.Path, p.Bytes, p.Cpu, p.Started, f.MayEnd, f.Critical, f.Console);
        });
        var programs = Sweep.Together(procs, ProcessList.OnTaskbar(), rules.Self);
        foreach (var p in programs)
        {
            (p.Name, p.Company) = p.Folders ? (L.T("Папки в Проводнике"), "") : Names.GetOrAdd(p.Path, NameOf);
            p.Why = Sweep.WhyStays(p, rules);
        }
        return programs.FindAll(p => Sweep.Shown(p.Why));
    }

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
