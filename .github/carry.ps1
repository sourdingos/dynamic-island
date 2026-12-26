# The profile of another computer loaded for real (check.yml, "carry"): the program saves its last, starts anew, waits till the copy before is
# gone, puts the profile in place and tells of it; then back again. Before that: our unit tests of it, on a real Windows.
. "$PSScriptRoot/check.ps1" -only $true
dotnet test tests/DynamicIsland.Tests -c Release --nologo -v q --filter "FullyQualifiedName~OwnProfile|FullyQualifiedName~OwnStart|FullyQualifiedName~OwnSweep|FullyQualifiedName~RichText" 2>&1 | Select-Object -Last 25
$roaming = "$env:APPDATA\DynamicIsland"; $local = "$env:LOCALAPPDATA\DynamicIsland"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$bad = 0
function Check($what, $ok) { if (-not $ok) { $script:bad++ }; "carry: $what -> $(if ($ok) { 'ok' } else { 'FAIL' })" }
function Autostart { [bool](Get-ItemProperty $run -Name DynamicIsland -ErrorAction SilentlyContinue) }
function Running { @(Get-Process DynamicIsland -ErrorAction SilentlyContinue) }
function Json($file) { Get-Content $file -Raw -Encoding utf8 | ConvertFrom-Json }
function Until($what, $seconds) { $c = [Diagnostics.Stopwatch]::StartNew(); while ($c.Elapsed.TotalSeconds -lt $seconds) { if (& $what) { return [math]::Round($c.Elapsed.TotalSeconds, 1) }; Start-Sleep -Milliseconds 200 }; return -1 }
New-Item -ItemType Directory -Force "$pwd\own" | Out-Null

foreach ($password in '', 'три слова подряд') {
  "=== " + $(if ($password) { 'with a password' } else { 'without a password' })
  $env:ATOLL_PASSWORD = $password
  Remove-Item $roaming, $local -Recurse -Force -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force $roaming, "$local\covers" | Out-Null
  Remove-ItemProperty $run -Name DynamicIsland -ErrorAction SilentlyContinue
  Settings ',"NightDim":true'
  '[{"Text":"Была здесь"}]' | Set-Content "$roaming\notes.json" -Encoding utf8
  'x' | Set-Content "$local\covers\here.jpg"
  $p = Start-Process $exe -ArgumentList '--run', 'own', "$pwd\own", 'profilepack' -PassThru
  if (-not $p.WaitForExit(60000)) { Stop $p }
  Start-Sleep 1
  $file = "$pwd\own\other.atollprofile"
  Check "packed: $((Get-Item $file).Length) bytes" (Test-Path $file)

  $first = Start-Process $exe -ArgumentList '--profile-now', "`"$file`"" -PassThru
  $took = Until { (Test-Path "$local\swapped.json") } 60
  Check "put in place $took s after the start" ($took -gt 0)
  $told = Until { (Json "$local\swapped.json").Told } 30
  Start-Sleep 1
  Desktop $(if ($password) { 'carried-sealed' } else { 'carried' })
  $now = Running
  Check "one copy, a new one: $($now.Id -join ' ') after $($first.Id)" ($first.HasExited -and $now.Count -eq 1 -and $now[0].Id -ne $first.Id)
  Check "told $told s later" ($told -ge 0)
  Check "the notes of the other computer: $((Json "$roaming\notes.json").Text)" ((Json "$roaming\notes.json").Text -eq 'С другого компьютера')
  $s = Json "$roaming\settings.json"
  Check "its settings: place $($s.CenterX) (640 of 2560), $($s.DockApps)" ([math]::Abs($s.CenterX - [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width / 4) -lt 2 -and $s.DockApps[0] -like "$env:USERPROFILE\*" -and -not $s.NightDim)
  Check "the key: $(if ($s.GeminiVoiceApiKeySealed) { 'sealed for this Windows user' } else { 'none' })" ([bool]$s.GeminiVoiceApiKeySealed -eq [bool]$password -and -not ((Get-Content "$roaming\settings.json" -Raw) -match 'made-up-key'))
  Check "«after switching on» isn't now: $(@($s.StartReminders).Count) waiting, $(@($s.Reminders).Count) begun" (@($s.StartReminders).Count -eq 1 -and @($s.Reminders).Count -eq 0)
  Check 'covers in place of those that were here' ((Test-Path "$local\covers\1.jpg") -and -not (Test-Path "$local\covers\here.jpg"))
  Check 'what was here is kept' ((Json "$local\before\roaming\notes.json").Text -eq 'Была здесь' -and (Test-Path "$local\before\covers\here.jpg"))
  Check 'starts with Windows, as there' (Autostart)
  Check 'nothing left over' (-not (Test-Path "$local\incoming") -and -not (Get-ChildItem $local -Filter 'profile-*.tmp'))
  Start-Sleep 5
  $now[0].Refresh(); Check "it runs: $([math]::Round($now[0].WorkingSet64 / 1MB)) MB" (-not $now[0].HasExited)
  Stop $now[0]

  $first = Start-Process $exe -ArgumentList '--profile-now', 'back' -PassThru
  $took = Until { (Test-Path "$roaming\notes.json") -and (Json "$roaming\notes.json").Text -eq 'Была здесь' } 60
  Check "back $took s after the start" ($took -gt 0)
  Start-Sleep 5
  $now = Running
  Check 'one copy, a new one' ($first.HasExited -and $now.Count -eq 1 -and $now[0].Id -ne $first.Id)
  Check 'the settings that were here' ((Json "$roaming\settings.json").NightDim)
  Check 'not started with Windows, as before' (-not (Autostart))
  Check 'the loaded one is kept now' ((Json "$local\before\roaming\notes.json").Text -eq 'С другого компьютера')
  Desktop $(if ($password) { 'back-sealed' } else { 'back' })
  $now | ForEach-Object { Stop $_ }
  Log 'profile|Exception|own: '
}
"carry: done, $bad failed"
