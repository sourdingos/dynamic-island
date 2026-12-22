# What the island sounds like on a real Windows (check.yml, "sound"). A build machine has no sound card, so it is given a
# virtual one first: Scream (https://github.com/duncanthrax/scream). Only this machine gets it, and it is thrown away after.
$ErrorActionPreference = 'Stop'
$to = "$env:RUNNER_TEMP\scream"
Invoke-WebRequest 'https://github.com/duncanthrax/scream/releases/download/4.0/Scream4.0.zip' -OutFile "$to.zip"
Expand-Archive "$to.zip" $to -Force
Get-ChildItem $to -Recurse -File | ForEach-Object { $_.FullName.Substring($to.Length) }
$inf = Get-ChildItem $to -Recurse -Filter 'Scream.inf' | Sort-Object { $_.FullName -notmatch 'x64' } | Select-Object -First 1
# Its own signature has run out, and Windows would ask about it in a window nobody is there to answer. The build machines run in
# test mode, where a driver signed by a certificate made on the spot is taken.
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=Island sound check' -CertStoreLocation 'Cert:\LocalMachine\My'
foreach ($where in 'Root', 'TrustedPublisher') {
  $store = New-Object System.Security.Cryptography.X509Certificates.X509Store $where, 'LocalMachine'
  $store.Open('ReadWrite'); $store.Add($cert); $store.Close()
}
$cat = Get-ChildItem $inf.Directory -Filter 'Scream.cat'
"signature: $((Set-AuthenticodeSignature $cat.FullName $cert -HashAlgorithm SHA256).Status)"
"test mode: $((bcdedit /enum '{current}') -match 'testsigning')"
$devcon = Get-ChildItem $to -Recurse -Filter 'devcon*.exe' | Sort-Object { $_.Name -notmatch 'x64' } | Select-Object -First 1
$d = Start-Process $devcon.FullName -ArgumentList 'install', $inf.FullName, '*Scream' -PassThru -RedirectStandardOutput "$to.txt"
if (-not $d.WaitForExit(120000)) { $d.Kill(); Get-Content "$to.txt"; 'the sound card was not installed: FAIL'; exit 1 }
Get-Content "$to.txt"
foreach ($s in 'AudioEndpointBuilder', 'Audiosrv') { Set-Service $s -StartupType Automatic; Start-Service $s }
Start-Sleep 5
Get-CimInstance Win32_SoundDevice | Select-Object Name, Status | Format-Table | Out-String
$ErrorActionPreference = 'Continue'

$exe = (Resolve-Path 'bin/Debug/net10.0-windows10.0.19041.0/win-x64/DynamicIsland.exe').Path
$log = "$env:LOCALAPPDATA\DynamicIsland\log.txt"
New-Item -ItemType Directory -Force "$env:APPDATA\DynamicIsland" | Out-Null
Set-Content "$env:APPDATA\DynamicIsland\settings.json" '{"Language":"ru","Version":3,"NewYearMode":"off","Onboarded":true,"SeenVersion":"2.5.0"}' -Encoding utf8
$p = Start-Process $exe -ArgumentList '--run', 'own', "$pwd\own", 'hear' -PassThru
if (-not $p.WaitForExit(180000)) { 'it did not finish: FAIL'; $p.Kill() }
Start-Sleep 2
Get-Content $log | Where-Object { $_ -match 'own: |signal|Exception' }
