# One part of our own checks on a real Windows, or a few of them ("covers,share"), and all their pictures: check.yml, "part". (check.ps1 has everything else)
# "ahead:moves": the same on code optimised and compiled ahead, as in the installer.
# "before:load", "before:moves", "before:screen": the same measurement of the build before, own.10, on the same machine: to compare.
param([string]$part, [int]$width = 1300)
. "$PSScriptRoot/check.ps1" -only $true
Settings ''
if ($part -eq 'likepage') {
  # a program made as Yandex Music's own is (Electron), with our made-up page in it
  $e = "$env:TEMP\electron"; $app = "$env:TEMP\atoll-like-program"
  New-Item -ItemType Directory -Force $e | Out-Null
  npm install electron --prefix $e --no-fund --no-audit 2>&1 | Select-Object -Last 2
  if (-not (Test-Path "$e\node_modules\electron\dist")) { node "$e\node_modules\electron\install.js" 2>&1 | Select-Object -Last 5 }   # npm doesn't run a package's own script by itself any more
  Copy-Item "$e\node_modules\electron\dist" $app -Recurse
  Rename-Item "$app\electron.exe" 'Яндекс Музыка.exe'
  New-Item -ItemType Directory -Force "$app\resources\app" | Out-Null
  '{"name":"player","main":"main.js"}' | Set-Content "$app\resources\app\package.json"
  @'
const { app, BrowserWindow } = require('electron');
app.whenReady().then(() => new BrowserWindow({ x: 20, y: 40, width: 1000, height: 700, autoHideMenuBar: true }).loadFile(process.env.LIKE_PAGE));
'@ | Set-Content "$app\resources\app\main.js"
  Get-ChildItem $app -Filter *.exe | ForEach-Object Name
}
if ($part -match 'sweepreal') {   # programs that stand in for others', to be closed: tests\StandIn
  dotnet build tests/StandIn/StandIn.csproj -c Release -r win-x64 --self-contained false -v q -nologo
  $env:ATOLL_STANDIN = "$pwd\tests\StandIn\bin\Release\net10.0-windows\win-x64"
}
if ($part -eq 'launch') {   # the program as the installer has it, started a few times: what its log says of the way to the capsule on the screen
  dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o "$pwd\release" -v q -nologo
  foreach ($look in '', ',"LiteGraphics":false,"Backdrop":"aurora","Atelier":{"tiles.blur":"40"}') {
    "=== $look"
    Settings $look
    foreach ($time in 1..4) { Remove-Item $log -ErrorAction SilentlyContinue; $p = Start-Process "$pwd\release\DynamicIsland.exe" -PassThru; Start-Sleep 9; Stop $p; Log 'start:|Exception' }
  }
  return
}
$plain = $exe
if ($part -match 'ahead:') { dotnet publish DynamicIsland.csproj -c Debug -p:Optimize=true -r win-x64 --self-contained true -p:PublishReadyToRun=true -o "$pwd\ahead" -v q -nologo }
if ($part -match 'before:') {
  $then = 'c2b92ef4d2f8070794502a5a87c8c7f8bff18678'; $old = "$env:TEMP\before"
  git fetch -q --depth 1 origin $then
  git worktree add -q $old $then
  dotnet publish "$old\DynamicIsland.csproj" -c Debug -p:Optimize=true -r win-x64 --self-contained true -p:PublishReadyToRun=true -o "$pwd\before" -v q -nologo
}
foreach ($one in $part -split ',') {
  $exe = $plain
  if ($one -match '^before:') { $exe = "$pwd\before\DynamicIsland.exe"; $one = $one -replace '^before:'; '=== the build before' }
  if ($one -match '^ahead:') { $exe = "$pwd\ahead\DynamicIsland.exe"; $one = $one -replace '^ahead:'; '=== compiled ahead' }
  Remove-Item "$pwd\own\*.png" -ErrorAction SilentlyContinue
  Selftest 'own' 900 @("$pwd\own", $one.Trim())
  Get-ChildItem "$pwd\own" -Filter *.png | Sort-Object Name | ForEach-Object { Show $_.FullName $_.BaseName $width }
}
