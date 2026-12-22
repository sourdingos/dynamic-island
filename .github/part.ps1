# One part of our own checks on a real Windows, and all its pictures: check.yml, "part". (check.ps1 has everything else)
param([string]$part, [int]$width = 900)
. "$PSScriptRoot/check.ps1" -only $true
Settings ''
Selftest 'own' 330 @("$pwd\own", $part)
Get-ChildItem "$pwd\own" -Filter *.png | Sort-Object Name | ForEach-Object { Show $_.FullName $_.BaseName $width }
