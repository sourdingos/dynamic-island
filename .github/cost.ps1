# What the things that move cost while the island is folded and left alone (check.yml, "cost"): the processor time of the
# program and of Windows' own composition (dwm), each in its turn. A machine without a graphics card: there dwm draws by the processor.
# -part rest: what the island at rest costs without this or that of its own.
# -part games: each of the five whole looks in the mood of games.
# -part capsule: how often the folded island draws what moves on it (Settings -> Appearance -> Animation).
param([string]$part = '')
$log = "$env:LOCALAPPDATA\DynamicIsland\log.txt"
New-Item -ItemType Directory -Force "$env:APPDATA\DynamicIsland" | Out-Null
dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o "$pwd\ahead" -v q -nologo
function Cost($name, $more, $lite = 'false') {
  Set-Content "$env:APPDATA\DynamicIsland\settings.json" ('{"Language":"ru","Version":3,"NewYearMode":"off","Onboarded":true,"SeenVersion":"2.5.0","CaptureHidden":false,"LiteGraphics":' + $lite + $more + '}') -Encoding utf8
  $p = Start-Process "$pwd\ahead\DynamicIsland.exe" -PassThru
  Start-Sleep 45   # its start is over: the tabs made ahead, the programs listed
  $d = Get-Process dwm | Sort-Object WorkingSet64 -Descending | Select-Object -First 1
  $p.Refresh(); $d.Refresh(); $a = $p.TotalProcessorTime.TotalSeconds; $b = $d.TotalProcessorTime.TotalSeconds
  Start-Sleep 20
  $p.Refresh(); $d.Refresh()
  "cost, {0}: the program {1:0.0} % of a core, dwm {2:0.0} %, memory {3:0} MB" -f $name, (($p.TotalProcessorTime.TotalSeconds - $a) / 20 * 100), (($d.TotalProcessorTime.TotalSeconds - $b) / 20 * 100), ($p.WorkingSet64 / 1MB)
  if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit() }
  Start-Sleep 4
}
$circles = ',"Parts":{"Left":[{"Id":"cpu","Look":"ring"},{"Id":"ram"},{"Id":"net","Look":"graph"},{"Id":"dial"},{"Id":"mic"}],"Right":[{"Id":"volume"},{"Id":"wifi"},{"Id":"date"},{"Id":"timer"},{"Id":"sound"}],"InLeft":[],"InRight":[{"Id":"cputemp"}]}'
if ($part -eq 'rest') {
  Cost 'nothing' ''
  Cost 'no shimmer' ',"Aura":"none"'
  Cost 'no glass' ',"Glass":false'
  Cost 'no shimmer, no glass' ',"Aura":"none","Glass":false'
  Cost 'synth' ',"Backdrop":"synth"'
  Cost 'flow' ',"Backdrop":"flow"'
  Cost 'the New Year: a garland, snow, flakes over the screen' ',"NewYearMode":"on"'
  exit
}
if ($part -eq 'games') {
  Cost 'nothing' ''
  foreach ($l in @('arena', 'runes'), @('dungeon', 'chains'), @('tabletop', 'dice'), @('cellar', 'rats'), @('fairywood', 'mushrooms')) { Cost "the look: $($l[0]), $($l[1])" ",`"Backdrop`":`"$($l[0])`",`"Decor`":`"$($l[1])`"" }
  Cost 'nothing, once more' ''
  exit
}
if ($part -eq 'capsule') {
  foreach ($b in 'none', 'flow') { foreach ($f in 0, 30, 60) { Cost "inside: $b, $f frames" ",`"Backdrop`":`"$b`",`"CapsuleFps`":$f" } }
  Cost 'inside: flow, as the screen' ',"Backdrop":"flow","CapsuleFps":1000'
  Get-Content $log | Where-Object { $_ -match 'FAIL|failed|Exception' } | Select-Object -Last 10
  exit
}
Cost 'nothing, light graphics' '' 'true'
Cost 'nothing' ''
Cost 'ten circles' $circles
Cost 'ten circles, light graphics' $circles 'true'
foreach ($d in 'sakura') { Cost "round it: $d" ",`"Decor`":`"$d`"" }
foreach ($b in 'flow', 'aurora', 'rain', 'synth', 'winter') { Cost "inside: $b" ",`"Backdrop`":`"$b`"" }
Cost 'inside: aurora, light graphics' ',"Backdrop":"aurora"' 'true'
Cost 'nothing, once more' ''
Get-Content $log | Where-Object { $_ -match 'FAIL|failed|Exception' } | Select-Object -Last 10
