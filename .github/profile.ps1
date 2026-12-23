# Where the processor's time goes (check.yml, "profile"): Windows' own recording of the program's threads, ten seconds each, folded
# and left alone, after it was opened, behind a full-screen window, with a moving background. The parts of Windows and .NET it was
# spent in, with what called them.
param([string]$part = '')
$ErrorActionPreference = 'Continue'
. "$PSScriptRoot/check.ps1" -only $true 2>$null   # the hand (its program isn't built here)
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
double wall = log.SessionDuration.TotalMilliseconds;   // (a sample each millisecond)
foreach (var name in new[] { "DynamicIsland", "dwm" })
{
    var p = log.Processes.Where(x => x.Name == name).OrderByDescending(x => x.CPUMSec).FirstOrDefault();
    if (p == null) { Console.WriteLine($"  {name}: not there"); continue; }
    Console.WriteLine($"  {name}: {p.CPUMSec / wall * 100:0.0} % of a core");
    var own = new Dictionary<string, int>(); var under = new Dictionary<string, int>(); var threads = new Dictionary<int, (int N, Dictionary<string, int> In)>();
    int all = 0;
    foreach (var e in p.EventsInProcess)
    {
        if (e is not SampledProfileTraceData s) continue;
        all++;
        string at = s.IntructionPointerCodeAddress()?.ModuleName ?? "";
        if (at.Length == 0) at = "(compiled as it ran)";
        own[at] = own.GetValueOrDefault(at) + 1;
        (int N, Dictionary<string, int> In) t = threads.TryGetValue(s.ThreadID, out var had) ? had : (0, []);
        t.In[at] = t.In.GetValueOrDefault(at) + 1;
        threads[s.ThreadID] = (t.N + 1, t.In);
        var seen = new HashSet<string>();
        for (var f = s.CallStack(); f != null; f = f.Caller)
            if (f.CodeAddress.ModuleName is { Length: > 0 } m && seen.Add(m)) under[m] = under.GetValueOrDefault(m) + 1;
    }
    if (all == 0) continue;
    string Top(Dictionary<string, int> d, int n, double of) => string.Join(", ", d.OrderByDescending(x => x.Value).Take(n).Select(x => $"{x.Key} {x.Value * 100.0 / of:0}%"));
    Console.WriteLine($"    spent in: {Top(own, 12, all)}");
    Console.WriteLine($"    called from: {Top(under, 14, all)}");
    foreach (var (id, t) in threads.OrderByDescending(x => x.Value.N).Take(6))
    {
        var th = p.Threads.FirstOrDefault(x => x.ThreadID == id);
        Console.WriteLine($"    thread {id} {th?.ThreadInfo} {t.N / wall * 100:0.0} % of a core: {Top(t.In, 5, t.N)}");
    }
}
'@ | Set-Content "$tool\Program.cs"
dotnet build $tool -c Release -o "$tool\out" -v q -nologo
if (-not (Test-Path "$tool\out\reader.exe")) { exit 1 }
$cx = [int]([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width / 2)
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
  if ($then) {
    # opened under the cursor, left again
    [Hand]::Move($cx, 400); [Hand]::Move($cx, 24, 30); Start-Sleep 4; [Hand]::Move($cx, 740); Start-Sleep 3
    Record 'opened and folded, three seconds later'
    Start-Sleep 15
    Record '…and half a minute later'
    & $then
  }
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
