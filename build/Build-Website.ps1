# Builds the documentation site (GitHub Pages, https://software.kmarflow.com/TextTemplateManager-v2/) with MkDocs.
# The pages in website/pages are the site's own; the manuals and the privacy policy are taken from where they live
# (docs/user, PRIVACY.md), so the site, the PDFs and the in-app manual come from one text. Image links that point
# into the app's Assets/ManualImages are rewritten to the site's images/ folder. -Profiles is the catalog/ folder of the
# branch profiles (the signed catalog and .ttmprofile files); it is served as is under profiles/, where the app's update
# check looks. The profile schema is served there too, at the address profile.json files name in $schema.
#
# Usage: pwsh -File build/Build-Website.ps1 -OutDir out/website     (needs mkdocs-material: pip install mkdocs-material)
param(
    [string]$OutDir = 'out/website',
    [string]$MkDocs = 'mkdocs',
    [string]$Profiles
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$stage = Join-Path $root $OutDir
$docs = Join-Path $stage 'docs'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $docs 'images') | Out-Null

Copy-Item (Join-Path $root 'website/mkdocs.yml') $stage
Copy-Item (Join-Path $root 'website/overrides') $stage -Recurse
Copy-Item (Join-Path $root 'website/pages/*') $docs -Recurse
Copy-Item (Join-Path $root 'src/TextTemplateManager/Assets/ManualImages/*') (Join-Path $docs 'images')
Copy-Item (Join-Path $root 'design/logo/logo.svg') (Join-Path $docs 'images/logo.svg')
# The Store's slate art: the home page's hero and gallery.
New-Item -ItemType Directory -Force -Path (Join-Path $docs 'images/store') | Out-Null
foreach ($art in '01-main', '02-quick-paste', '04-paste-modes', '06-sync', 'super-hero-art') {
    Copy-Item (Join-Path $root "design/store/slate/$art-slate.png") (Join-Path $docs 'images/store')
}

# Each source gets the page title the manuals leave to their PDF cover.
$sources = @(
    @{ From = 'docs/user/Manual.md'; To = 'manual.md'; Title = 'User manual' },
    @{ From = 'docs/user/AdminManual.md'; To = 'admin.md'; Title = 'Administrator & Deployment Guide' },
    @{ From = 'PRIVACY.md'; To = 'privacy.md'; Title = $null }
)
foreach ($s in $sources) {
    $text = Get-Content (Join-Path $root $s.From) -Raw -Encoding utf8
    # Both link forms: ](<path with (parentheses)>) and ](path).
    $text = $text -replace '\]\(<(?:\.\./)+src/TextTemplateManager/Assets/ManualImages/([^>]+)>\)', '](<images/$1>)'
    $text = $text -replace '\]\((?:\.\./)+src/TextTemplateManager/Assets/ManualImages/([^)\s]+)\)', '](images/$1)'
    $outside = [regex]::Match($text, '\]\([^)]*\.\./[^)]*\)')
    if ($outside.Success) { Write-Warning "$($s.From) still links outside the site: $($outside.Value)" }
    if ($s.Title) { $text = "# $($s.Title)`n`n$text" }
    Set-Content (Join-Path $docs $s.To) $text -Encoding utf8 -NoNewline
}

# The log collector also as a .cmd: a double-click runs it whatever opens .ps1 files (often Notepad), execution policies
# don't apply to code passed with -Command, and the window stays open at the end. The batch part is a PowerShell
# comment, and `<# :` is a label to cmd. No arguments: %* inside the quoted command splits paths with spaces, and
# parameters are what the .ps1 is for.
$collector = Get-Content (Join-Path $docs 'downloads/Collect-TTMLogs.ps1') -Raw
$launcher = @'
<# :
@echo off
set "TTM_COLLECTOR=%~f0"
powershell.exe -NoProfile -Command "& ([scriptblock]::Create([IO.File]::ReadAllText($env:TTM_COLLECTOR)))"
echo.
pause
exit /b
#>
'@
[IO.File]::WriteAllText((Join-Path $docs 'downloads/Collect-TTMLogs.cmd'), (($launcher + "`n" + $collector) -replace "`r?`n", "`r`n"),
    [Text.Encoding]::ASCII)

Push-Location $stage
try {
    & $MkDocs build --strict
    if ($LASTEXITCODE -ne 0) { throw 'mkdocs build failed' }
}
finally { Pop-Location }

# After MkDocs, so nothing in it is rewritten; a catalog without its signature would only be refused by the app.
if ($Profiles) {
    foreach ($file in 'catalog.json', 'catalog.signature.json') {
        if (-not (Test-Path (Join-Path $Profiles $file))) { throw "$Profiles has no $file" }
    }
    Copy-Item $Profiles (Join-Path $stage 'site/profiles') -Recurse
}
# After the catalog: copied into a site/profiles that already exists, it would land in a folder of its own.
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'site/profiles') | Out-Null
Copy-Item (Join-Path $root 'src/TextTemplateManager.Engine/Profiles/profile.schema.json') (Join-Path $stage 'site/profiles')
Write-Host "Site built: $(Join-Path $stage 'site')"
