# What only a real Windows shows (check.yml, "glass"): the blur under the plates over glass and over a see-through island, with a
# window full of stripes and words under it; and the five whole looks on the folded island.
# -part frost: only the glass that is frosted.
param([string]$part = '')
. "$PSScriptRoot/check.ps1" -only $true
function Part($name, $x, $y, $w, $h, $times) {   # a piece of the screen, larger
  $bmp = New-Object System.Drawing.Bitmap $w, $h
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($x, $y, 0, 0, $bmp.Size)
  $big = New-Object System.Drawing.Bitmap ($w * $times), ($h * $times)
  $g = [System.Drawing.Graphics]::FromImage($big); $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'
  $g.DrawImage($bmp, 0, 0, $w * $times, $h * $times)
  $big.Save("$pwd\$name.png"); Show "$pwd\$name.png" $name 1300
}
@'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$f = New-Object System.Windows.Forms.Form
$f.Text = 'Stripes'; $f.FormBorderStyle = 'None'; $f.StartPosition = 'Manual'; $f.BackColor = 'SteelBlue'
$f.Bounds = New-Object System.Drawing.Rectangle 0, 0, ([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width), 720
$light = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), 9
$dark = New-Object System.Drawing.Pen ([System.Drawing.Color]::DarkRed), 5
$font = New-Object System.Drawing.Font 'Segoe UI', 18
$f.Add_Paint({
  for ($i = -800; $i -lt 1100; $i += 46) { $_.Graphics.DrawLine($light, $i, 0, $i + 720, 720); $_.Graphics.DrawLine($dark, $i + 20, 0, $i + 740, 720) }
  for ($y = 60; $y -lt 700; $y += 60) { $_.Graphics.DrawString('words that lie under the island, words that lie under the island', $font, [System.Drawing.Brushes]::Black, 60, $y) }
})
[System.Windows.Forms.Application]::Run($f)
'@ | Set-Content "$pwd\stripes.ps1"
$window = Start-Process pwsh -ArgumentList '-NoProfile', '-File', "$pwd\stripes.ps1" -PassThru -WindowStyle Hidden
Start-Sleep 6
$cx = [int]([System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width / 2)
foreach ($t in @('clear', '#7DD3FC'), @('matte', '#D1D1D6'), @('liquid', '#B9A4FF')) {
  if ($part -eq 'frost' -and $t[0] -eq 'clear') { continue }
  foreach ($blur in 0, 85) {
    # each run here is ended by force: without this the next one takes it for a death inside Windows' magnifier and does without glass
    Remove-Item "$env:LOCALAPPDATA\DynamicIsland\magnifier.*" -ErrorAction SilentlyContinue
    Settings (',"LiteGraphics":false,"Glass":true,"OpenHotkey":"F8","ThemeId":"' + $t[0] + '","Scene":"' + $t[0] + '","IslandColor":"#0B0B14","AccentColor":"' + $t[1] + '","Aura":"none","Atelier":{"tiles.blur":"' + $blur + '","tiles.clear":"30"}')
    $p = Start-Process $exe -PassThru
    Start-Sleep 16
    [Hand]::Move(200, 660); [Hand]::Key(0x77); Start-Sleep 4; Part "glass-$($t[0])-$blur" ($cx - 340) 0 680 420 2
    Stop $p
    Log 'blur|glass|FAIL|Exception' | Select-Object -Last 6
  }
}
$looks = @('arena', 'runes', '#081426', '#E8BE62'), @('dungeon', 'chains', '#120C0A', '#FF8A3D'), @('tabletop', 'dice', '#1C120B', '#F0586E'), @('cellar', 'rats', '#17120E', '#FFC94D'), @('fairywood', 'mushrooms', '#07160F', '#6AF0B8')
foreach ($l in $looks) {
  if ($part -eq 'frost') { break }
  Settings (',"LiteGraphics":false,"Backdrop":"' + $l[0] + '","Decor":"' + $l[1] + '","IslandColor":"' + $l[2] + '","AccentColor":"' + $l[3] + '","Aura":"none"')
  $p = Start-Process $exe -PassThru
  Start-Sleep 16
  Part "folded-$($l[0])" ($cx - 200) 0 400 130 3
  Stop $p
}
$window.Kill()
