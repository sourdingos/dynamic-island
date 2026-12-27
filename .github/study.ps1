# Atoll Study on a real Windows (check.yml, "study"): its own checks and pictures; then installed with its own setup and used as a pupil would, with a real mouse and
# keyboard; asked whether it goes to the internet; installed over itself; and at last beside the island, which must not notice it come and go.
# -part "inside": only the first; "install": all but the first; a number: all but the first with the setup that run of Build has made, the very file people get.
param([string]$part)
. "$PSScriptRoot/check.ps1" -only $true
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Alive {   // somebody is at the computer: the mouse stirs
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  static int by = 3;
  public static void Stir() { by = -by; mouse_event(1, by, 0, 0, IntPtr.Zero); }
}
'@
$bad = 0
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; "study: $what -> $(if ($ok) { 'ok' } else { 'FAIL' })" }
$island = $exe
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$menu = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Atoll Study.lnk"
$roaming = "$env:APPDATA\AtollStudy"; $local = "$env:LOCALAPPDATA\AtollStudy"; $here = "$env:LOCALAPPDATA\Programs\AtollStudy"
$log = "$local\log.txt"
$pics = "$pwd\study-pictures"; New-Item -ItemType Directory -Force $pics | Out-Null
function Picture($name) { Desktop $name }

# a tree of its own: the two editions don't share what is made on the way
$tree = "$env:TEMP\study"
git worktree add -q $tree HEAD

if ($part -in '', 'inside') {
  "=== the checks from within"
  dotnet build "$tree\DynamicIsland.csproj" -c Debug -r win-x64 --self-contained false -v q -nologo -p:Edition=Study
  $exe = "$tree\bin\Debug\net10.0-windows10.0.19041.0\win-x64\AtollStudy.exe"
  foreach ($one in 'base:edition', 'base:study') {
    Remove-Item $log -ErrorAction SilentlyContinue
    $out = "$pics\$($one -replace 'base:')"; New-Item -ItemType Directory -Force $out | Out-Null
    $p = Start-Process $exe -ArgumentList '--run', 'own', "`"$out`"", $one -PassThru
    if (-not $p.WaitForExit(400000)) { "$one did not finish: FAIL"; $bad++; Stuck $p }
    Stop $p
    Log 'own: '
    $bad += @(Log 'own: .*FAIL').Count
    Get-ChildItem $out -Filter *.png | Where-Object Name -notmatch $(if ($part -eq 'inside') { 'nothing' } else { 'settings-|base-' }) | ForEach-Object { Show $_.FullName $_.BaseName 2000 90 }
  }
  Remove-Item $roaming, $local -Recurse -Force -ErrorAction SilentlyContinue
}
if ($part -eq 'inside') { "study: done, $bad failed"; if ($bad) { exit 1 }; return }

"=== the setup"
if ($part -match '^\d+$') { gh run download $part -R $env:GITHUB_REPOSITORY -n Atoll-Study-1.0-setup -D "$tree\dist" }
else {
  dotnet publish "$tree\DynamicIsland.csproj" -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:Edition=Study -o "$tree\publish\AtollStudy" -v q -nologo
  $iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
  if (-not (Test-Path $iscc)) { choco install innosetup -y --no-progress | Select-Object -Last 1 }
  & $iscc /Q /DStudy /DAppVer=1.0 "$tree\installer\DynamicIsland.iss"
}
$setup = "$tree\dist\Atoll-Study-1.0-setup.exe"
Check "made: $([math]::Round((Get-Item $setup).Length / 1MB, 1)) MB, sha256 $((Get-FileHash $setup).Hash)" (Test-Path $setup)
$p = Start-Process $setup -ArgumentList '/LANG=ru' -PassThru; Start-Sleep 6; Picture 'setup'
Get-Process | Where-Object { $_.ProcessName -like 'Atoll-Study*' } | Stop-Process -Force; Start-Sleep 2

function Install([string[]]$more) { (Start-Process $setup -ArgumentList (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/LANG=ru') + $more) -PassThru -Wait).ExitCode }
function Mine { Get-Process AtollStudy -ErrorAction SilentlyContinue }
# asked to end, as the setup asks it; by force if it stays
function Leave {
  if (-not (Mine)) { return }
  $c = [Diagnostics.Stopwatch]::StartNew(); $e = [Threading.EventWaitHandle]::OpenExisting('AtollStudy.Quit'); $e.Set() | Out-Null; $e.Dispose()
  while ((Mine) -and $c.Elapsed.TotalSeconds -lt 15) { Start-Sleep -Milliseconds 50 }
  Check ('asked to end, it is gone after {0:0.0} s' -f $c.Elapsed.TotalSeconds) (-not (Mine))
  Mine | Stop-Process -Force; Start-Sleep 1
}
# a click where there is nothing but the desktop: whatever is open folds
function Aside { [Hand]::Move(20, 700); Start-Sleep 1; [Hand]::Click(); Start-Sleep 3 }
function Json($file) { Get-Content $file -Raw -Encoding utf8 | ConvertFrom-Json }
function Until($what, $seconds) {   # seconds it took, -1: it never came
  $c = [Diagnostics.Stopwatch]::StartNew(); $next = 15
  while ($c.Elapsed.TotalSeconds -lt $seconds) {
    if (& $what) { return [math]::Round($c.Elapsed.TotalSeconds, 1) }
    if ($c.Elapsed.TotalSeconds -gt $next) { [Alive]::Stir(); $next += 15 }
    Start-Sleep -Milliseconds 250
  }
  -1
}
# a button by its words, wherever it stands
function Find-Button($name) {
  $of = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ProcessIdProperty), ([int]@(Mine)[0].Id)
  $called = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), ([string]$name)
  foreach ($w in [System.Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $of)) {
    foreach ($b in $w.FindAll('Descendants', $called)) {
      $r = $b.Current.BoundingRectangle
      if (-not $b.Current.IsOffscreen -and -not $r.IsEmpty -and $r.Width -gt 0) { return [int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2) }
    }
  }
}
function Press($name) { $at = Find-Button $name; if (-not $at) { Check "a button «$name»" $false; return }; [Hand]::Move($at[0], $at[1]); Start-Sleep -Milliseconds 200; [Hand]::Click(); Start-Sleep 1 }
function Kept { (Json "$roaming\study.json")[0] }
function Answers { $n = 0; if (Test-Path "$roaming\study.json") { foreach ($d in (Kept).Days.PSObject.Properties.Value) { $n += $d.Right + $d.Wrong } }; $n }
$cx = [int]([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width / 2)

"=== installed, and begun as a pupil would"
$code = Install '/TASKS=autostart'
Check "the setup says $code" ($code -eq 0 -and (Test-Path "$here\AtollStudy.exe"))
$entry = Get-ChildItem 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall' | Get-ItemProperty | Where-Object DisplayName -eq 'Atoll Study'
Check "Windows lists it: $($entry.DisplayName) $($entry.DisplayVersion), $([math]::Round($entry.EstimatedSize / 1024)) MB" ($entry.DisplayVersion -eq '1.0')
Check 'it starts with Windows' ((Get-ItemProperty $run -Name AtollStudy).AtollStudy -eq "`"$here\AtollStudy.exe`"")
Check 'it is among the programs of the Start menu' (Test-Path $menu)
$p = Start-Process "$here\AtollStudy.exe" -PassThru
# whatever it asks of the net from now on, looked at several times a second
$net = Start-ThreadJob { param($id) $seen = @{}; while (Get-Process -Id $id -ErrorAction SilentlyContinue) { Get-NetTCPConnection -OwningProcess $id -ErrorAction SilentlyContinue | ForEach-Object { $seen["tcp $($_.RemoteAddress):$($_.RemotePort) $($_.State)"] = 1 }; Get-NetUDPEndpoint -OwningProcess $id -ErrorAction SilentlyContinue | ForEach-Object { $seen["udp $($_.LocalAddress):$($_.LocalPort)"] = 1 }; Start-Sleep -Milliseconds 100 }; $seen.Keys } -ArgumentList $p.Id
Start-Sleep 14
Picture 'welcome'
Press 'Далее'; Picture 'welcome-2'
Press 'Начать'; Start-Sleep 1
Picture 'study'
Press 'Начать'; Start-Sleep 1
Picture 'first-word'
1..3 | ForEach-Object { [Hand]::Key(0x0D); Start-Sleep -Milliseconds 700 }   # Enter: three new words
Picture 'question'
[Hand]::Key(0x31); Start-Sleep 1                                             # 1: the first answer
Picture 'answered'
$n = Until { (Answers) -ge 1 } 20
Check "an answer from the keyboard is kept $n s later" ($n -ge 0)
[Hand]::Key(0x1B); Start-Sleep 1
Aside
Picture 'folded'
Cpu $p 'folded, left alone'

"=== a list from the teacher, dropped as a file"
Set-Content "$pwd\Урок 3.txt" "# Урок 3. Погода`nrain - дождь`nsnow - снег`nwind - ветер" -Encoding utf8
@'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$f = New-Object System.Windows.Forms.Form
$f.Text = 'A folder'; $f.FormBorderStyle = 'None'; $f.StartPosition = 'Manual'; $f.BackColor = 'SteelBlue'; $f.Bounds = New-Object System.Drawing.Rectangle 0, 440, 320, 260
$d = New-Object System.Windows.Forms.Label; $d.Text = 'a file'; $d.BackColor = 'White'; $d.TextAlign = 'MiddleCenter'; $d.Size = '120,60'; $d.Location = '40,120'
$d.Add_MouseDown({ $o = New-Object System.Windows.Forms.DataObject; $c = New-Object System.Collections.Specialized.StringCollection; [void]$c.Add("$pwd\Урок 3.txt"); $o.SetFileDropList($c); [void]$d.DoDragDrop($o, 'Copy') })
$f.Controls.Add($d)
[System.Windows.Forms.Application]::Run($f)
'@ | Set-Content "$pwd\window.ps1"
$window = Start-Process pwsh -ArgumentList '-NoProfile', '-File', "$pwd\window.ps1" -PassThru -WindowStyle Hidden
Start-Sleep 5
[Hand]::Move(100, 590); [Hand]::Down(); [Hand]::Move(300, 300); [Hand]::Move($cx, 60, 30); [Hand]::Move($cx, 26); Start-Sleep 1; Picture 'file-over'
[Hand]::Move($cx + 3, 30); [Hand]::Up(); Start-Sleep 3
Picture 'file-dropped'
Press 'Добавить 3 слова'; Start-Sleep 1
Picture 'file-added'
$window.Kill()
$n = Until { @((Kept).Sets).Count -eq 2 } 15
Check "the list is there: $(@((Kept).Sets) | ForEach-Object { "$($_.Name), $(@($_.Lessons.Words).Count)" } | Join-String -Separator '; ')" ($n -ge 0)
Aside
Leave
$asked = @(Receive-Job $net -Wait)
Check "all that while it asked nobody on the internet$(if ($asked) { ': ' + ($asked -join ', ') })" ($asked.Count -eq 0)

"=== a word by itself"
$s = Json "$roaming\settings.json"
Check "how it comes: $($s.StudyTimes) times, from $($s.StudyFrom / 60) to $($s.StudyTo / 60); nothing is followed" ($s.StudyPops -and -not $s.MirrorNotifications -and -not $s.TrackUsage -and -not $s.TrackGames -and $s.CommandHotkey -eq '')
$s.StudyEvery = 1; $s.StudyFrom = 0; $s.StudyTo = 1439
$s | ConvertTo-Json -Depth 20 | Set-Content "$roaming\settings.json" -Encoding utf8
$before = Answers
$p = Start-Process "$here\AtollStudy.exe" -PassThru
$n = Until { Log 'a word came by itself' } 240
Start-Sleep 2
Picture 'word'
Check "it came $n s after the start, not in the first two minutes" ($n -ge 118)
[Hand]::Move($cx - 88, 156); Start-Sleep -Milliseconds 300; [Hand]::Click(); Start-Sleep 1
Picture 'word-answered'
$n = Until { (Answers) -gt $before } 15
Check 'and takes an answer with the mouse' ($n -ge 0)
[Hand]::Move(20, 700); Start-Sleep 12
$n = Until { @(Log 'a word came by itself').Count -ge 2 } 90
Start-Sleep 1
Picture 'word-2'
Press 'Сегодня хватит'
Picture 'enough'
$n = Until { @(Log 'a word came by itself').Count -ge 3 } 100
Check "enough for today: $(@(Log 'a word came by itself').Count) words, no third one" ($n -lt 0 -and @(Log 'a word came by itself').Count -eq 2)

"=== installed over itself while it runs"
$had = Answers
$ends = @(Log 'asked to end').Count
$c = [Diagnostics.Stopwatch]::StartNew(); $code = Install
Check "the setup says $code after $([math]::Round($c.Elapsed.TotalSeconds)) s" ($code -eq 0)
Check 'it was asked to end for that, and did' (-not (Get-Process -Id $p.Id -ErrorAction SilentlyContinue) -and @(Log 'asked to end').Count -eq $ends + 1)
Check "the words are as they were: $(Answers) answers" (@((Kept).Sets).Count -eq 2 -and @(((Kept).Sets | Where-Object Name -eq 'Поездка').Lessons.Words).Count -eq 41 -and (Answers) -eq $had)
Get-Content $log | Where-Object { $_ -match 'Exception|FAIL|not answering' } | Select-Object -Last 12
Leave

"=== beside the island"
Settings ''
Set-ItemProperty $run -Name DynamicIsland -Value 'the island' -Type String
$other = Start-Process $island -PassThru; Start-Sleep 18
Remove-Item $roaming -Recurse -Force
$p = Start-Process "$here\AtollStudy.exe" -PassThru; Start-Sleep 16
Picture 'side-by-side'
Leave
Check "it stands beside the other one: $((Json "$roaming\settings.json").CenterX) of $($cx * 2)" ((Json "$roaming\settings.json").CenterX -gt $cx + 100)
$p = Start-Process "$here\AtollStudy.exe" -PassThru; Start-Sleep 8
$notes = Get-ChildItem "$env:APPDATA\DynamicIsland" -Recurse -File | ForEach-Object Name
Start-Process "$here\unins000.exe" -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES' -Wait
Start-Sleep 5
Check 'taken away: the program, its place in the menu and with Windows' (-not (Test-Path "$here\AtollStudy.exe") -and -not (Mine) -and -not (Test-Path $menu) -and -not (Get-ItemProperty $run -Name AtollStudy -ErrorAction SilentlyContinue))
Check 'the words stay for another time' (Test-Path "$roaming\study.json")
Check 'the island hasn''t noticed: it runs on, starts with Windows and has its files' (-not $other.HasExited -and (Get-ItemProperty $run -Name DynamicIsland).DynamicIsland -eq 'the island' -and -not (Compare-Object $notes (Get-ChildItem "$env:APPDATA\DynamicIsland" -Recurse -File | ForEach-Object Name)))
Stop $other
"study: done, $bad failed"
if ($bad) { exit 1 }
