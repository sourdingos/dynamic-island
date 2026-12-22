# How the program does for speed on a real Windows (check.yml, "speed"): the measuring run of MainWindow.PerfTest.cs, on
# code built as for a release, compiled as it runs and compiled ahead (ReadyToRun).
$log = "$env:LOCALAPPDATA\DynamicIsland\log.txt"
New-Item -ItemType Directory -Force "$env:APPDATA\DynamicIsland" | Out-Null
dotnet publish DynamicIsland.csproj -c Debug -p:Optimize=true -r win-x64 --self-contained true -p:PublishReadyToRun=false -o "$pwd\jit" -v q -nologo
dotnet publish DynamicIsland.csproj -c Debug -p:Optimize=true -r win-x64 --self-contained true -p:PublishReadyToRun=true -o "$pwd\ahead" -v q -nologo
"sizes of DynamicIsland.dll: $((Get-Item jit\DynamicIsland.dll).Length) and $((Get-Item ahead\DynamicIsland.dll).Length)"

function Run($folder, $name, $more) {
  "=== $folder, $name"
  Set-Content "$env:APPDATA\DynamicIsland\settings.json" ('{"Language":"ru","Version":3,"Onboarded":true,"SeenVersion":"2.5.0","CaptureHidden":true' + $more + '}') -Encoding utf8
  Remove-Item $log -ErrorAction SilentlyContinue
  $p = Start-Process "$pwd\$folder\DynamicIsland.exe" -ArgumentList '--run', 'perf', $name -PassThru
  if (-not $p.WaitForExit(200000)) { 'did not finish'; $p.Kill() }
  Start-Sleep 3
  Get-Content $log | Where-Object { $_ -match "perf $name|FAIL|failed|Exception" }
}
$home1 = ',"HomeWidgets":{"notes":"M","todo":"M","calendar":"S","clock":"S","timer":"S","system":"M","weather":"S","usage":"M"}'
Run 'jit' 'lite' ',"NewYearMode":"off"'
Run 'ahead' 'lite' ',"NewYearMode":"off"'
Run 'ahead' 'lite' ',"NewYearMode":"off"'
Run 'jit' 'full' ($home1)
Run 'ahead' 'full' ($home1)
