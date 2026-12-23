# Where the processor's time goes (check.yml, "profile"): Windows' own recording of the program's threads, ten seconds each, folded
# and left alone, behind a full-screen window, with a moving background. The parts of Windows and .NET it was spent in, with what called them.
param([string]$part = '')
$log = "$env:LOCALAPPDATA\DynamicIsland\log.txt"
New-Item -ItemType Directory -Force "$env:APPDATA\DynamicIsland" | Out-Null
dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o "$pwd\ahead" -v q -nologo
$tool = "$env:TEMP\profile-reader"
New-Item -ItemType Directory -Force $tool | Out-Null
@'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
<ItemGroup><PackageReference Include="Microsoft.Diagnostics.Tracing.TraceEvent" Version="3.1.*" /></ItemGroup></Project>
'@ | Set-Content "$tool\reader.csproj"
@'
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Kernel;
using var log = new TraceLog(TraceLog.CreateFromEventTraceLogFile(args[0]));
double wall = log.SessionDuration.TotalMilliseconds;
foreach (var name in new[] { "DynamicIsland", "dwm" })
{
    var p = log.Processes.Where(x => x.Name == name).OrderByDescending(x => x.CPUMSec).FirstOrDefault();
    if (p == null) { Console.WriteLine($"  {name}: not there"); continue; }
    Console.WriteLine($"  {name}: {p.CPUMSec / wall * 100:0.0} % of a core");
    var own = new Dictionary<string, int>(); var under = new Dictionary<string, int>(); var threads = new Dictionary<int, int>();
    int all = 0;
    foreach (var e in p.EventsInProcess)
    {
        if (e is not SampledProfileTraceData s) continue;
        all++;
        threads[s.ThreadID] = threads.GetValueOrDefault(s.ThreadID) + 1;
        var seen = new HashSet<string>();
        bool first = true;
        for (var f = s.CallStack(); f != null; f = f.Caller)
        {
            string m = f.CodeAddress.ModuleName;
            if (m.Length == 0) m = "(compiled as it ran)";
            if (first) { own[m] = own.GetValueOrDefault(m) + 1; first = false; }
            if (seen.Add(m)) under[m] = under.GetValueOrDefault(m) + 1;
        }
    }
    if (all == 0) continue;
    string Top(Dictionary<string, int> d, int n) => string.Join(", ", d.OrderByDescending(x => x.Value).Take(n).Select(x => $"{x.Key} {x.Value * 100.0 / all:0}%"));
    Console.WriteLine($"    spent in: {Top(own, 12)}");
    Console.WriteLine($"    called from: {Top(under, 18)}");
    Console.WriteLine($"    threads: {string.Join(", ", threads.OrderByDescending(x => x.Value).Take(7).Select(x => $"#{x.Key} {x.Value * 100.0 / all:0}%"))}");
}
'@ | Set-Content "$tool\Program.cs"
dotnet build $tool -c Release -o "$tool\out" -v q -nologo
function Record($what) {
  wpr -start CPU -filemode | Out-Null
  Start-Sleep 10
  wpr -stop "$tool\trace.etl" -skipPdbGen 2>&1 | Out-Null
  "profile, $($what):"
  & "$tool\out\reader.exe" "$tool\trace.etl"
  Remove-Item "$tool\trace.etl*" -ErrorAction SilentlyContinue
}
function Run($name, $more, $lite, [scriptblock]$then) {
  Set-Content "$env:APPDATA\DynamicIsland\settings.json" ('{"Language":"ru","Version":3,"NewYearMode":"off","Onboarded":true,"SeenVersion":"2.5.0","CaptureHidden":false,"LiteGraphics":' + $lite + $more + '}') -Encoding utf8
  $p = Start-Process "$pwd\ahead\DynamicIsland.exe" -PassThru
  Start-Sleep 45
  Record $name
  if ($then) { & $then }
  if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit() }
  Start-Sleep 4
}
# a window over the whole screen, in front
$full = @'
Add-Type -AssemblyName System.Windows.Forms
$f = New-Object System.Windows.Forms.Form; $f.FormBorderStyle = 'None'; $f.StartPosition = 'Manual'; $f.BackColor = 'SteelBlue'; $f.Bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$f.Add_Shown({ $f.Activate() })
[System.Windows.Forms.Application]::Run($f)
'@
Set-Content "$tool\full.ps1" $full
$behind = {
  $w = Start-Process pwsh -ArgumentList '-NoProfile', '-File', "$tool\full.ps1" -PassThru -WindowStyle Hidden
  Start-Sleep 12
  Record "behind a full-screen window"
  $w.Kill(); Start-Sleep 5
  Record "that window gone again"
}
Run 'folded, full graphics' '' 'false' $behind
Run 'folded, light graphics' '' 'true' $behind
Run 'a neon horizon behind it, full graphics' ',"Backdrop":"synth"' 'false' $null
Get-Content $log | Where-Object { $_ -match 'FAIL|failed|Exception' } | Select-Object -Last 10
