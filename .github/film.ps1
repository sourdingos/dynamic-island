# The scenes of a film about the program: film.yml
param([string]$scenes)
. "$PSScriptRoot/check.ps1" -only $true
Settings ''
pip install --quiet imageio-ffmpeg
$env:FILM_FFMPEG = python -c "import imageio_ffmpeg; print(imageio_ffmpeg.get_ffmpeg_exe())"
"ffmpeg: $env:FILM_FFMPEG"
if (-not $scenes) { $scenes = 'fun stats share manga menu notice board power themes noted colour pace capture finish' }   # (the first film: home tabs sides like files timer reminder looks ghost end)
$env:FILM_COVERS = "$PSScriptRoot\film\covers"
foreach ($s in $scenes -split '[ ,]+') {
  $took = Measure-Command { Selftest 'own' 1500 @("$pwd\film", "film-$s") | Out-Host }
  Log 'film: '
  "$($s): {0:0} s" -f $took.TotalSeconds
  Get-ChildItem "$pwd\film" -File | Where-Object { $_.Name -like "film-$s.mp4" -or $_.Extension -eq '.f32' } | ForEach-Object {
    # {"content": …, "encoding": "base64"} from a file: too long for a command line
    '{"encoding":"base64","content":"' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($_.FullName)) + '"}' | Set-Content "$env:TEMP\blob.json" -NoNewline
    $sha = gh api "repos/$env:GITHUB_REPOSITORY/git/blobs" --input "$env:TEMP\blob.json" --jq .sha
    "BLOB $($_.Name) $($_.Length) $sha"
    Remove-Item $_.FullName
  }
}
