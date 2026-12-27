# Which of the builds kept on GitHub stay: of each of the two programs (Atoll, Atoll Study) the last installer of its two newest versions. The others are
# deleted with -Delete, else only told. (The version is in the artifact's name; up to own.10 all of them were called DynamicIsland-setup, so the last of these counts as one version.)
param([switch]$Delete)

$repo = $env:GITHUB_REPOSITORY
$lines = gh api --paginate "repos/$repo/actions/artifacts?per_page=100" -q '.artifacts[] | select(.expired | not) | [.id, .name, .created_at] | @tsv'
if ($LASTEXITCODE -ne 0) { throw "the list of builds couldn't be had" }
$all = $lines | ForEach-Object { $id, $name, $made = $_ -split "`t"; [pscustomobject]@{ Id = $id; Name = $name; Made = $made } } | Sort-Object Made -Descending

$kept = @{ island = @(); study = @() }
foreach ($a in $all) {
  $of = if ($a.Name -like 'Atoll-Study-*') { 'study' } else { 'island' }
  if ($a.Name -like '*-setup' -and $kept[$of].Count -lt 2 -and $kept[$of] -notcontains $a.Name) {
    $kept[$of] += $a.Name
    "stays: $($a.Name), $($a.Made)"
    continue
  }
  "goes:  $($a.Name), $($a.Made)"
  if ($Delete) { gh api -X DELETE "repos/$repo/actions/artifacts/$($a.Id)" }
}
