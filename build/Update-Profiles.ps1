# Copies the signed versions of the bundled paste profiles (the folders in Profiles/Core and Profiles/Official) from the
# branch profiles into the app. Run it before a release when one of them changed there, then the tests: they check the
# signatures against the keys the app trusts.
#
#   -Check    changes nothing and fails when a bundled profile is outdated; run by the release workflow
#   -Version  the app version being released: signed profiles that need a newer one are left out
#   -NoFetch  use origin/profiles as it is
#
# Usage: pwsh -File build/Update-Profiles.ps1 [-Check] [-Version 2.10.0] [-NoFetch]
param([switch]$Check, [string]$Version, [switch]$NoFetch)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$folders = Get-ChildItem (Join-Path $root 'src/TextTemplateManager.Engine/Profiles/Core'), (Join-Path $root 'src/TextTemplateManager.Engine/Profiles/Official') -Directory
if ($Version -and $Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version '$Version' is not X.Y.Z." }

if (-not $NoFetch) {
    git -C $root fetch origin profiles:refs/remotes/origin/profiles
    if ($LASTEXITCODE -ne 0) { throw 'git fetch failed.' }
}

function Read-Profile([string]$Folder) {
    $json = Get-Content "$Folder/profile.json" -Raw | ConvertFrom-Json
    [pscustomobject]@{ Version = [version]$json.version; MinApp = [version]$json.minAppVersion; Manifest = Get-Content "$Folder/manifest.json" -Raw }
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "ttm-profiles-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory $temp
try {
    # An archive keeps the bytes as committed: the branch turns off line-ending conversion.
    git -C $root archive --format=zip -o "$temp/signed.zip" origin/profiles signed
    if ($LASTEXITCODE -ne 0) { throw 'No signed profiles on origin/profiles.' }
    Expand-Archive "$temp/signed.zip" $temp

    $outdated = @()
    foreach ($folder in $folders) {
        $id = $folder.Name
        $bundled = Read-Profile $folder.FullName
        if ($Version -and $bundled.MinApp -gt [version]$Version) { throw "The bundled $id $($bundled.Version) needs app $($bundled.MinApp), but this is $Version." }
        if (-not (Test-Path "$temp/signed/$id")) { Write-Warning "$id isn't on the branch profiles any more; the app keeps $($bundled.Version)."; continue }

        $signed = Read-Profile "$temp/signed/$id"
        $why = if ($signed.Manifest -ceq $bundled.Manifest) { 'up to date' }
        elseif ($signed.Version.Major -eq 0) { "$($signed.Version) is a test version" }
        elseif ($Version -and $signed.MinApp -gt [version]$Version) { "$($signed.Version) needs app $($signed.MinApp)" }
        elseif ($signed.Version -lt $bundled.Version) { throw "The bundled $id $($bundled.Version) is newer than the signed $($signed.Version)." }
        if ($why) { Write-Host "$id $($bundled.Version) ($why)"; continue }

        $outdated += "$id $($signed.Version) is signed, the app has $($bundled.Version)"
        if ($Check) { continue }
        Remove-Item $folder.FullName -Recurse -Force
        Copy-Item "$temp/signed/$id" $folder.FullName -Recurse
        Write-Host "$id $($bundled.Version) -> $($signed.Version)"
    }
    if ($Check -and $outdated) { throw "Outdated paste profiles: $($outdated -join '; '). Run build/Update-Profiles.ps1, then the tests, commit and tag again." }
}
finally { Remove-Item $temp -Recurse -Force }
