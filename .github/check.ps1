param([bool]$only = $false)   # true: only what the other scripts use is made ready
# The program on a real Windows: see check.yml. Pictures go into the log as text (PIC-BEGIN … PIC-END, base64 of a JPEG).
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Threading;
public static class Hand {
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
  static int X, Y;
  public static void Move(int x, int y, int steps = 12) {
    // (an extra event only while something is dragged: input under a still cursor counts as typing for the island)
    for (int i = 1; i <= steps; i++) { SetCursorPos(X + (x - X) * i / steps, Y + (y - Y) * i / steps); if (Held) mouse_event(1, 0, 0, 0, IntPtr.Zero); Thread.Sleep(16); }
    X = x; Y = y;
  }
  static bool Held;
  public static void Down() { Held = true; mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(40); }
  public static void Up() { Held = false; mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(40); }
  public static void Click() { Down(); Up(); }
  public static void Key(byte vk) { keybd_event(vk, 0, 0, IntPtr.Zero); Thread.Sleep(40); keybd_event(vk, 0, 2, IntPtr.Zero); }
}
'@
$exe = (Resolve-Path "bin/Debug/net10.0-windows10.0.19041.0/win-x64/DynamicIsland.exe").Path
$log = "$env:LOCALAPPDATA\DynamicIsland\log.txt"
New-Item -ItemType Directory -Force "$env:APPDATA\DynamicIsland" | Out-Null

function Settings($more) {
  $s = '{"Language":"ru","Version":3,"NewYearMode":"off","Onboarded":true,"SeenVersion":"2.5.0","CaptureHidden":false' + $more + '}'
  Set-Content "$env:APPDATA\DynamicIsland\settings.json" $s -Encoding utf8
}
function Show($path, $name, $width) {
  if (-not (Test-Path $path)) { "PIC-MISSING $name"; return }
  $img = [System.Drawing.Image]::FromFile($path)
  $w = [Math]::Min($width, $img.Width); $h = [int]($img.Height * $w / $img.Width)
  $small = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($small)
  $g.Clear([System.Drawing.Color]::FromArgb(17, 18, 22)); $g.InterpolationMode = 'HighQualityBicubic'
  $g.DrawImage($img, 0, 0, $w, $h)
  $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
  $p = New-Object System.Drawing.Imaging.EncoderParameters 1
  $p.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 72L
  $ms = New-Object System.IO.MemoryStream; $small.Save($ms, $codec, $p)
  $img.Dispose()   # otherwise the file stays taken, and the next run can't write its picture there
  $b = [Convert]::ToBase64String($ms.ToArray())
  "PIC-BEGIN $name $($b.Length)"
  for ($i = 0; $i -lt $b.Length; $i += 3000) { "PIC " + $b.Substring($i, [Math]::Min(3000, $b.Length - $i)) }
  "PIC-END $name"
}
function Desktop($name) {
  $s = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $s.Width, $s.Height
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen(0, 0, 0, 0, $bmp.Size)
  $bmp.Save("$pwd\$name.png"); Show "$pwd\$name.png" $name 1024
}
function Stop($p) { if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit() }; Start-Sleep 4 }   # one at a time: the next one waits for its place
function Cpu($p, $what) {   # how much of one core it takes, folded and left alone
  $p.Refresh(); $was = $p.TotalProcessorTime.TotalSeconds; Start-Sleep 20; $p.Refresh()
  "cpu, $($what): {0:0.0} % of a core, memory {1:0} MB" -f (($p.TotalProcessorTime.TotalSeconds - $was) / 20 * 100), ($p.WorkingSet64 / 1MB)
}
function Log($what) { Get-Content $log -ErrorAction SilentlyContinue | Where-Object { $_ -match $what } }
function Selftest($name, $seconds, $rest) {
  "=== --run $name"
  Remove-Item $log -ErrorAction SilentlyContinue
  $p = Start-Process $exe -ArgumentList (@('--run', $name) + $rest) -PassThru
  if (-not $p.WaitForExit($seconds * 1000)) { "$name did not finish: FAIL" }
  Stop $p
  Log "$($name): "
}

if ($only) { return }
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$cx = [int]($screen.Width / 2)
"screen: $screen"

"=== an ordinary start: nothing happens under the cursor, a click opens it"
Settings ''
$p = Start-Process $exe -PassThru
Start-Sleep 20
"running: $(-not $p.HasExited)"
[Hand]::Move($cx, 400); [Hand]::Move($cx, 24, 60); Start-Sleep 2
Desktop 'under-the-cursor'
[Hand]::Click(); Start-Sleep 2
Desktop 'home'
# another window has the keyboard: Tab turns the island's pages while the cursor is on it
[Hand]::Key(0x09); Start-Sleep 1; [Hand]::Key(0x09); Start-Sleep 1; [Hand]::Key(0x09); Start-Sleep 1; [Hand]::Key(0x09); Start-Sleep 2
Desktop 'four-tabs-on'
[Hand]::Move($cx, 740); Start-Sleep 4
Cpu $p 'folded, Home as it comes'
Stop $p
Get-Content $log | Select-Object -Last 25

"=== see-through, over another program's window; a file dragged onto it; Home with widgets"
Settings ',"Ghost":true,"GhostOpen":"double","OpenHotkey":"F8","HomeWidgets":{"notes":"M","calendar":"S","clock":"S","water":"S","weather":"S","music":"M","system":"M","usage":"M"}'
Set-Content "$pwd\file.txt" 'hello'
@'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$f = New-Object System.Windows.Forms.Form
$f.Text = 'Another program'; $f.FormBorderStyle = 'None'; $f.StartPosition = 'Manual'; $f.BackColor = 'SteelBlue'
$f.Bounds = New-Object System.Drawing.Rectangle 0, 0, ([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width), 720
$script:n = 0
$t = New-Object System.Windows.Forms.Label; $t.Text = 'clicks: 0'; $t.ForeColor = 'White'; $t.Font = New-Object System.Drawing.Font 'Segoe UI', 20; $t.AutoSize = $true; $t.Location = '40,640'
$d = New-Object System.Windows.Forms.Label; $d.Text = 'a file'; $d.BackColor = 'White'; $d.TextAlign = 'MiddleCenter'; $d.Size = '120,60'; $d.Location = '40,560'
$d.Add_MouseDown({ $o = New-Object System.Windows.Forms.DataObject; $c = New-Object System.Collections.Specialized.StringCollection; [void]$c.Add("$pwd\file.txt"); $o.SetFileDropList($c); [void]$d.DoDragDrop($o, 'Copy') })
$f.Add_MouseDown({ $script:n++; $t.Text = "clicks: $script:n"; Add-Content "$pwd\clicks.txt" "$($_.Button)" })
$f.Controls.Add($t); $f.Controls.Add($d)
[System.Windows.Forms.Application]::Run($f)
'@ | Set-Content "$pwd\window.ps1"
$window = Start-Process pwsh -ArgumentList '-NoProfile', '-File', "$pwd\window.ps1" -PassThru -WindowStyle Hidden
Start-Sleep 5
$p = Start-Process $exe -PassThru
Start-Sleep 18
function Clicks { @(Get-Content "$pwd\clicks.txt" -ErrorAction SilentlyContinue).Count }
[Hand]::Move($cx, 500); Start-Sleep 1; Desktop 'through-away'
[Hand]::Move($cx, 24); Start-Sleep 1; Desktop 'through-over'
[Hand]::Click(); Start-Sleep 1; "one click over the island: the window got $(Clicks) of 1"
[Hand]::Click(); [Hand]::Click(); Start-Sleep 2; "a double one: the window got $(Clicks) of 2 (the first of the pair)"
Desktop 'through-open'
[Hand]::Move($cx, 740); Start-Sleep 2
[Hand]::Move(100, 590); [Hand]::Down(); [Hand]::Move(300, 300); [Hand]::Move($cx, 60, 30); [Hand]::Move($cx, 26); Start-Sleep 1; Desktop 'file-over'
[Hand]::Move($cx + 3, 30); [Hand]::Up(); Start-Sleep 2; Desktop 'file-dropped'
[Hand]::Move($cx, 740); Start-Sleep 3
[Hand]::Key(0x77); Start-Sleep 2; Desktop 'key-open'
[Hand]::Key(0x77); Start-Sleep 2; Desktop 'key-folded'
[Hand]::Move($cx, 740); Start-Sleep 4
Cpu $p 'folded, eight widgets on Home'
"running: $(-not $p.HasExited)"
Stop $p
Get-Content $log | Select-Object -Last 25

"=== the plates' blur over glass and over a see-through island, with that window under it"
foreach ($t in @('clear', '#7DD3FC'), @('liquid', '#B9A4FF')) {
  foreach ($blur in 0, 85) {
    Settings (',"LiteGraphics":false,"Glass":true,"OpenHotkey":"F8","ThemeId":"' + $t[0] + '","Scene":"' + $t[0] + '","IslandColor":"#0B0B14","AccentColor":"' + $t[1] + '","Aura":"none","Atelier":{"tiles.blur":"' + $blur + '","tiles.clear":"45"}')
    $p = Start-Process $exe -PassThru
    Start-Sleep 16
    [Hand]::Move(200, 660); [Hand]::Key(0x77); Start-Sleep 4; Desktop "glass-$($t[0])-$blur"
    Stop $p
  }
}
$window.Kill()
Settings ''

Selftest 'ghost' 120 @()
Selftest 'own' 900 @("$pwd\own")
foreach ($n in 'reminder-picked', 'reminder-list', 'timer', 'settings-sounds', 'todo-home', 'todo-history', 'home-add-pc', 'home-split-done', 'opening-keys', 'ghost-on') { Show "$pwd\own\$n.png" $n 760 }
foreach ($n in 'timer-rings', 'reminder-rings', 'cards', 'cards-open', 'cards-two') { Show "$pwd\own\$n.png" $n 1024 }
foreach ($n in 'characters', 'circles', 'circles-editor', 'notes-list', 'notes-writing', 'notes-when', 'tones-liquid', 'tones-midnight', 'blur-space', 'plates-tile', 'colour-chooser', 'gamelooks-tile', 'gamelook-arena-home', 'gamelook-dungeon-home', 'gamelook-wood-pill', 'game-decors', 'fun-games', 'fun-game-card', 'fun-manga', 'fun-manga-card', 'fun-manga-find', 'fun-home', 'fun-widgets') { Show "$pwd\own\$n.png" $n 1000 }
foreach ($n in 'sides-all', 'sides-notice', 'files-several', 'like-lit', 'plates-settings', 'looks-backdrops', 'looks-decors', 'looks-open-aurora', 'looks-open-synth', 'decors', 'decor-moves') { Show "$pwd\own\$n.png" $n 1024 }
Selftest 'own' 330 @("$pwd\homes", 'homes')
foreach ($n in 'sheet-S2', 'sheet-M3', 'sheet-M4', 'sheet-L3') { Show "$pwd\homes\$n.png" $n 760 }
