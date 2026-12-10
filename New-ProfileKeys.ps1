#Requires -Version 7.4
# Makes the main and the backup signing key, or with -Only a new one of them. Each private key goes into its own password-protected .pfx in
# -OutDir, the public ones into keys.json. Prints the lines for the app's ProfileTrust.cs; never a private key.
#
# Usage: pwsh -File New-ProfileKeys.ps1 -OutDir D:\ProfileKeys
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutDir,
    [ValidateSet('main', 'backup')][string[]]$Only = @('main', 'backup'),
    [string]$Year = (Get-Date -Format 'yyyy'),   # part of the key id; '2026b' for a second one in a year
    [securestring]$MainPassword,
    [securestring]$BackupPassword
)

$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/ProfileKeys.psm1" -Force

function Read-NewPassword([string]$For) {
    while ($true) {
        $first = Read-Host "Password for the $For key" -AsSecureString
        $second = Read-Host 'Again' -AsSecureString
        if ((ConvertFrom-SecureString $first -AsPlainText) -cne (ConvertFrom-SecureString $second -AsPlainText)) { Write-Host 'Not the same, once more.'; continue }
        if ($first.Length -lt 12) { Write-Host 'At least 12 characters.'; continue }
        return $first
    }
}

$keysFile = "$PSScriptRoot/keys.json"
$public = Get-Content $keysFile -Raw | ConvertFrom-Json -AsHashtable
$ids = @($Only | ForEach-Object { "$_-$Year" })
foreach ($id in $ids) { if ($public.ContainsKey($id)) { throw "$id is already in keys.json; choose another -Year." } }

$out = $PSCmdlet.GetUnresolvedProviderPathFromPSPath($OutDir)
for ($dir = $out; $dir; $dir = Split-Path $dir) { if (Test-Path -LiteralPath (Join-Path $dir '.git')) { throw "$out is inside a git repository; choose another folder." } }
foreach ($id in $ids) { if (Test-Path -LiteralPath (Join-Path $out "$id.pfx")) { throw "$id.pfx already exists in $out." } }
$null = New-Item -ItemType Directory -Force $out

$given = @{ main = $MainPassword; backup = $BackupPassword }
$passwords = @{}
foreach ($name in $Only) { $passwords["$name-$Year"] = $given[$name] ? $given[$name] : (Read-NewPassword $name) }
foreach ($id in $ids) {
    $path = Join-Path $out "$id.pfx"
    $key = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve]::CreateFromFriendlyName('nistP256'))
    Write-KeyFile $key $path $passwords[$id]
    if ((Get-PublicKey (Read-KeyFile $path $passwords[$id])) -ne (Get-PublicKey $key)) { throw "$path can't be read back." }
    $public[$id] = Get-PublicKey $key
    Write-Host "Wrote $path"
}
[IO.File]::WriteAllText($keysFile, (($public | ConvertTo-Json) -replace "`r", '') + "`n")

Write-Host "`nPublic keys, in keys.json and for ProfileTrust.App:"
foreach ($id in $ids) { Write-Host "new(""$id"", ""$($public[$id])""$($id -like 'backup*' ? ', MayRevokeKeys: true' : '')),"}
