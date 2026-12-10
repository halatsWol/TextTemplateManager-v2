# Copies the signed versions of the bundled official paste profiles (the folders in Profiles/Official) from the branch
# profiles into the app. Run it before a release when one of them changed there, then the tests: they check the
# signatures against the keys the app trusts.
#
# Usage: pwsh -File build/Update-Profiles.ps1 [-NoFetch]
param([switch]$NoFetch)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$bundled = Join-Path $root 'src/TextTemplateManager.Engine/Profiles/Official'

if (-not $NoFetch) {
    git -C $root fetch origin profiles:refs/remotes/origin/profiles
    if ($LASTEXITCODE -ne 0) { throw 'git fetch failed.' }
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "ttm-profiles-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory $temp
try {
    # An archive keeps the bytes as committed: the branch turns off line-ending conversion.
    git -C $root archive --format=zip -o "$temp/signed.zip" origin/profiles signed
    if ($LASTEXITCODE -ne 0) { throw 'No signed profiles on origin/profiles.' }
    Expand-Archive "$temp/signed.zip" $temp

    $profiles = foreach ($folder in Get-ChildItem $bundled -Directory) {
        $id = $folder.Name
        $manifest = "$temp/signed/$id/manifest.json"
        if (-not (Test-Path $manifest)) { throw "$id has no signed version on origin/profiles." }
        $version = (Get-Content $manifest -Raw | ConvertFrom-Json).version
        if ($version -like '0.*') { throw "$id $version is a test version." }
        [pscustomobject]@{ Id = $id; Version = $version; Folder = $folder.FullName }
    }
    foreach ($p in $profiles) {
        Remove-Item $p.Folder -Recurse -Force
        Copy-Item "$temp/signed/$($p.Id)" $p.Folder -Recurse
        Write-Host "$($p.Id) $($p.Version)"
    }
}
finally { Remove-Item $temp -Recurse -Force }
