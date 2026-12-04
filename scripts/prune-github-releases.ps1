#Requires -Version 7.0
# Keep the newest N GitHub Releases for novolis-apps; delete older tags/releases.
param(
    [string]$Repo = 'Novolis-Platform/novolis-apps',
    [ValidateRange(1, 50)]
    [int]$Keep = 5,
    [switch]$WhatIf
)

$ErrorActionPreference = 'Stop'

$result = gh api "repos/$Repo/releases?per_page=100"
if ($LASTEXITCODE -ne 0) { throw "Cannot inspect published releases in $Repo." }
$releases = @(($result | ConvertFrom-Json) |
    Where-Object { !$_.draft -and !$_.prerelease } |
    Sort-Object { [datetime]$_.published_at } -Descending)

if ($releases.Count -eq 0) {
    Write-Host "No releases in $Repo"
    return
}
if ($releases[0].body -match '(?m)^Not included \(failed, skipped, or incomplete\):') {
    Write-Host 'Latest release is partial; keeping older platform downloads.'
    return
}

$keepList = @($releases | Select-Object -First $Keep)
$drop = @($releases | Select-Object -Skip $Keep)

Write-Host "Keeping $($keepList.Count): $($keepList.tag_name -join ', ')"
if ($drop.Count -eq 0) {
    Write-Host 'Nothing to prune.'
    return
}

foreach ($r in $drop) {
    if ($WhatIf) {
        Write-Host "WhatIf: would delete $($r.tag_name)"
        continue
    }
    Write-Host "Deleting $($r.tag_name)..."
    gh release delete $r.tag_name --repo $Repo --yes --cleanup-tag
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to delete release $($r.tag_name) (exit $LASTEXITCODE)."
    }
}

Write-Host "Pruned $($drop.Count) release(s)."
