#Requires -Version 7.4
# Writes the main key into the GitHub environment secret the signing workflow uses. The key goes straight to gh,
# never to the screen, the clipboard or a file. The environment must exist, with its reviewer and branch limit.
#
# Usage: pwsh -File Set-SigningSecret.ps1 -KeyFile D:\ProfileKeys\main-2026.pfx
param(
    [Parameter(Mandatory)][string]$KeyFile,
    [string]$Repo = 'halatsWol/TextTemplateManager-v2'
)

$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/ProfileKeys.psm1" -Force

$key = Read-KeyFile $KeyFile (Read-Host "Password of $(Split-Path $KeyFile -Leaf)" -AsSecureString)
$public = Get-PublicKey $key
$id = (Get-Content "$PSScriptRoot/keys.json" -Raw | ConvertFrom-Json -AsHashtable).GetEnumerator() | Where-Object Value -CEQ $public | ForEach-Object Key
if (-not $id) { throw "$KeyFile isn't one of the keys in keys.json." }
if ($id -like 'backup*') { throw "$id is the backup key; it must never be at GitHub." }

# Without these two, any push could sign with the key.
$environment = gh api "repos/$Repo/environments/profile-signing" | ConvertFrom-Json
if ($LASTEXITCODE -ne 0) { throw 'No environment profile-signing, or gh is not signed in.' }
if ($environment.protection_rules.type -notcontains 'required_reviewers') { throw 'The environment profile-signing has no required reviewer.' }
$branches = if ($environment.deployment_branch_policy.custom_branch_policies) { @((gh api "repos/$Repo/environments/profile-signing/deployment-branch-policies" | ConvertFrom-Json).branch_policies.name) }
if ("$branches" -cne 'profiles') { throw "The environment profile-signing must be limited to the branch profiles (now: '$branches')." }

[Convert]::ToBase64String($key.ExportPkcs8PrivateKey()) | gh secret set PROFILE_SIGNING_KEY --env profile-signing --repo $Repo
if ($LASTEXITCODE -ne 0) { throw 'gh could not write the secret.' }
Write-Host "PROFILE_SIGNING_KEY now holds $id."
