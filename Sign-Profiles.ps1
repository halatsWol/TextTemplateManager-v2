#Requires -Version 7.4
# Builds the profiles named in the commit messages: copies profiles/ID to signed/ID with its new version and adds
# manifest.json (id, version, SHA-256 of every file) and signature.json (over the manifest's exact bytes). Profiles that
# aren't named stay as they are in signed/. One problem stops it before anything is written.
#
# Commit message: title, commands, comments, with an empty line between them. Without commands nothing is built.
# One command per line, each with one or more ids separated by commas:
#   test: ID            new -> 0.1.0, 0.x -> next 0.x
#   add: ID             new or 0.x -> 1.0.0
#   patch-update: ID    1.2.3 -> 1.2.4
#   minor-update: ID    1.2.3 -> 1.3.0
#   major-update: ID    1.2.3 -> 2.0.0
#   delete: ID          removes it from profiles/ and signed/
#
#   -Since      the commands of the commits after this one count (default: what isn't pushed yet); if it doesn't exist,
#               those of the last commit
#   -ResignAll  no commands: every profile in signed/ as it is there, with the next minor version and a new signature
#   -Check      only lists what would be done (for the workflow: outputs "sign" and "build", and the run's summary)
#   -BuildTo    with -Check: writes the built profiles there, unsigned, to check them
#   -KeyFile    sign with this .pfx; without it the key comes from PROFILE_SIGNING_KEY (base64 PKCS#8)
#
# Usage: pwsh -File Sign-Profiles.ps1 -Check
param([string]$Since = '@{upstream}', [switch]$ResignAll, [switch]$Check, [string]$BuildTo, [string]$KeyFile, [securestring]$Password)

$ErrorActionPreference = 'Stop'
Import-Module "$PSScriptRoot/ProfileKeys.psm1" -Force

$utf8 = [Text.UTF8Encoding]::new($false)
$public = Get-Content "$PSScriptRoot/keys.json" -Raw | ConvertFrom-Json -AsHashtable
$verbs = 'add', 'test', 'patch-update', 'minor-update', 'major-update', 'delete'

function Test-Signature([byte[]]$Data, [string]$KeyId, [byte[]]$Signature) {
    if (-not $public.ContainsKey($KeyId)) { return $false }
    $key = [System.Security.Cryptography.ECDsa]::Create()
    $read = 0
    $key.ImportSubjectPublicKeyInfo([Convert]::FromBase64String($public[$KeyId]), [ref]$read)
    $key.VerifyData($Data, $Signature, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
}

# The messages of the commits that count, newest first.
function Get-Messages {
    $null = git -C $PSScriptRoot rev-parse --verify --quiet "$Since^{commit}" 2>$null
    $range = $LASTEXITCODE -eq 0 ? @("$Since..HEAD") : @('-1', 'HEAD')
    $log = git -C $PSScriptRoot log -z --format=%B @range
    if ($LASTEXITCODE -ne 0) { throw 'git log failed; the changes must be committed first.' }
    ($log -join "`n") -split "`0" | Where-Object { $_.Trim() }
}

# The commands of one message: its second paragraph, if that has any.
function Get-Commands([string]$Message) {
    $paragraphs = @($Message.Trim() -split '\n\s*\n')
    for ($i = 0; $i -lt $paragraphs.Count; $i++) {
        $lines = @($paragraphs[$i] -split '\n' | ForEach-Object Trim)
        if ($i -ne 1) {
            $stray = $lines -match "^($($verbs -join '|'))\s*:\s*marflow\." | Select-Object -First 1
            if ($stray) { throw "Commit message: '$stray' isn't where commands go: all together after the title, with an empty line before and after." }
            continue
        }
        # Comments, when no line is a command; a word before a marflow id is meant as one.
        if (-not ($lines -match "^($($verbs -join '|'))\s*:|^[\w-]+\s*:\s*marflow\.")) { continue }
        $commands = foreach ($line in $lines) {
            $verb, $ids = $line -split '\s*:\s*', 2
            $verb = $verb.ToLowerInvariant()
            if ($null -eq $ids -or $verb -cnotin $verbs) { throw "Commit message: '$line' is not a command. Use $($verbs -join ', '), and an empty line before comments." }
            foreach ($id in $ids -split '[,\s]+' | Where-Object { $_ }) {
                if ($id -cnotmatch '\Amarflow(\.[a-z0-9-]+)+\z') { throw "Commit message: '$id' is not a marflow id." }
                [pscustomobject]@{ Verb = $verb; Id = $id }
            }
        }
        $twice = $commands | Group-Object Id | Where-Object Count -GT 1 | Select-Object -First 1
        if ($twice) { throw "Commit message: $($twice.Name) is named more than once." }
        $commands
    }
}

# The version signed last, also of a deleted profile: its numbers are never used again.
function Get-LastVersion([string]$Id) {
    $path = "signed/$Id/manifest.json"
    $json = if (Test-Path "$PSScriptRoot/$path") { [IO.File]::ReadAllText("$PSScriptRoot/$path") }
    else {
        $removed = git -C $PSScriptRoot log -1 --format=%H -- $path
        if ($removed) { (git -C $PSScriptRoot show "${removed}^:$path") -join "`n" }
    }
    if ($json) { ($json | ConvertFrom-Json -AsHashtable)['version'] }
}

function Get-NextVersion([string]$Verb, [string]$Last, [bool]$Deleted) {
    $v = $Last ? [version]$Last : $null
    if ($Verb -ceq 'test') {
        if (-not $v) { return '0.1.0' }
        if ($v.Major -eq 0) { return "0.$($v.Minor + 1).0" }
        throw "test is for new and 0.x profiles, this one $($Deleted ? 'was deleted' : 'is') at $Last"
    }
    if ($Verb -ceq 'add') {
        if (-not $v -or $v.Major -eq 0) { return '1.0.0' }
        # Apps may still have the deleted one; only a higher version replaces it.
        if ($Deleted) { return "$($v.Major + 1).0.0" }
        throw "already added, it is at $Last"
    }
    if (-not $v -or $Deleted) { throw "$Verb needs an existing profile, this one $($Deleted ? "was deleted at $Last (use add)" : 'is new (use add or test)')" }
    if ($v.Major -eq 0) { throw "$Verb needs a released profile, this one is at $Last (use test, or add for 1.0.0)" }
    switch ($Verb) {
        'patch-update' { "$($v.Major).$($v.Minor).$($v.Build + 1)" }
        'minor-update' { "$($v.Major).$($v.Minor + 1).0" }
        'major-update' { "$($v.Major + 1).0.0" }
    }
}

# The files of profiles/ID, or those already in signed/ID, as they get signed: the version set, every other byte as it is.
function Get-Files([string]$Id, [string]$Version, [switch]$Signed) {
    $folder = "$PSScriptRoot/$($Signed ? 'signed' : 'profiles')/$Id"
    $files = [Collections.Generic.SortedDictionary[string, byte[]]]::new([StringComparer]::Ordinal)
    foreach ($file in [IO.Directory]::GetFiles($folder, '*', 'AllDirectories')) {
        $path = [IO.Path]::GetRelativePath($folder, $file).Replace('\', '/')
        if ($Signed -and $path -cin 'manifest.json', 'signature.json') { continue }
        if ($path -cin 'manifest.json', 'signature.json') { throw "${Id}: $path belongs in signed/ only." }
        if ($path -cnotmatch '\A[A-Za-z0-9_-][A-Za-z0-9._-]*(?<!\.)(?:/[A-Za-z0-9_-][A-Za-z0-9._-]*(?<!\.))*\z') { throw "${Id}: file name not allowed: $path" }
        $files[$path] = [IO.File]::ReadAllBytes($file)
    }
    if (-not $files.ContainsKey('profile.json')) { throw "${Id}: no profile.json." }

    $json = [regex]::new('(?<="version"\s*:\s*")[^"]*(?=")').Replace($utf8.GetString($files['profile.json']), $Version, 1)
    $fields = $json.TrimStart([char]0xFEFF) | ConvertFrom-Json -AsHashtable
    if ($fields['id'] -cne $Id) { throw "${Id}: the id in profile.json is '$($fields['id'])'." }
    if ($fields['version'] -cne $Version) { throw "${Id}: profile.json needs the line ""version"": ""0.0.0"" (the real one is set here)." }
    $files['profile.json'] = $utf8.GetBytes($json)
    , $files
}

# Always the same bytes for the same files.
function Get-Manifest([string]$Id, [string]$Version, $Files) {
    $lines = foreach ($path in $Files.Keys) { "    ""$path"": ""$([Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($Files[$path])).ToLowerInvariant())""" }
    "{`n  ""id"": ""$Id"",`n  ""version"": ""$Version"",`n  ""files"": {`n$($lines -join ",`n")`n  }`n}`n"
}

# Whether signed/ID is what these files give, with a signature by a key in keys.json.
function Test-Current([string]$Id, [string]$Version, $Files) {
    $folder = "$PSScriptRoot/signed/$Id"
    $manifest = Get-Manifest $Id $Version $Files
    if ([IO.File]::ReadAllText("$folder/manifest.json") -cne $manifest) { return $false }
    $signature = [IO.File]::ReadAllText("$folder/signature.json") | ConvertFrom-Json -AsHashtable
    Test-Signature $utf8.GetBytes($manifest) $signature['keyId'] ([Convert]::FromBase64String($signature['signature']))
}

function Write-Files([string]$Folder, $Files) {
    foreach ($path in $Files.Keys) {
        $null = New-Item -ItemType Directory -Force (Split-Path "$Folder/$path")
        [IO.File]::WriteAllBytes("$Folder/$path", $Files[$path])
    }
}

# Over several commits the newest command for a profile wins.
$commands = [ordered]@{}
if (-not $ResignAll) { foreach ($message in Get-Messages) { foreach ($c in Get-Commands $message) { if (-not $commands.Contains($c.Id)) { $commands[$c.Id] = $c.Verb } } } }

$work = @(if ($ResignAll) {
    foreach ($id in Get-ChildItem "$PSScriptRoot/signed" -Directory -ErrorAction Ignore | ForEach-Object Name | Sort-Object) {
        $last = Get-LastVersion $id
        # Nothing gets a new signature that didn't have a good one.
        if (-not (Test-Current $id $last (Get-Files $id $last -Signed))) { throw "${id}: signed/$id was changed, or its key isn't in keys.json. The old key has to stay there until everything is signed again." }
        $version = Get-NextVersion ($last -clike '0.*' ? 'test' : 'minor-update') $last $false
        [pscustomobject]@{ Id = $id; Verb = 'sign again'; Version = $version; Was = $last; Files = Get-Files $id $version -Signed }
    }
}
else { foreach ($id in $commands.Keys | Sort-Object) {
    $verb = $commands[$id]
    $source = Test-Path "$PSScriptRoot/profiles/$id"
    $built = Test-Path "$PSScriptRoot/signed/$id"
    $last = Get-LastVersion $id
    if ($verb -ceq 'delete') {
        if (-not $source -and -not $built) { throw "${id}: delete, but there is no such profile." }
        [pscustomobject]@{ Id = $id; Verb = $verb; Version = $null; Was = $last ?? 'never signed'; Files = $null }
        continue
    }
    if (-not $source) { throw "${id}: $verb, but there is no folder profiles/$id." }
    try { $version = Get-NextVersion $verb $last (-not $built -and $last) } catch { throw "${id}: $_." }
    if ($built -and $verb -cne 'add' -and (Test-Current $id $last (Get-Files $id $last))) { throw "${id}: $verb, but nothing changed since $last." }
    [pscustomobject]@{ Id = $id; Verb = $verb; Version = $version; Was = $last ?? 'new'; Files = Get-Files $id $version }
} })
$nothing = $ResignAll ? 'signed/ is empty: nothing to sign again.' : 'No commands in the commit messages: nothing to build.'
$builds = @($work | Where-Object Files)

if ($Check) {
    $text = $work ? (($work | ForEach-Object { "- $($_.Verb): $($_.Id) $($_.Version ? "$($_.Version) (was: $($_.Was))" : "(was: $($_.Was))")" }) -join "`n") : $nothing
    Write-Host $text
    if ($BuildTo) { foreach ($w in $builds) { Write-Files "$BuildTo/$($w.Id)" $w.Files } }
    if ($env:GITHUB_OUTPUT) { "sign=$($work ? 'true' : 'false')", "build=$($builds ? 'true' : 'false')" >> $env:GITHUB_OUTPUT }
    if ($env:GITHUB_STEP_SUMMARY) { ($env:COMPARE_URL ? "$text`n`n[What this push changed]($env:COMPARE_URL)" : $text) >> $env:GITHUB_STEP_SUMMARY }
    return
}
if (-not $work) { Write-Host $nothing; return }

if ($builds) {
    if ($KeyFile) { $key = Read-KeyFile $KeyFile ($Password ? $Password : (Read-Host "Password of $(Split-Path $KeyFile -Leaf)" -AsSecureString)) }
    else {
        if (-not $env:PROFILE_SIGNING_KEY) { throw 'PROFILE_SIGNING_KEY is empty.' }
        $key = [System.Security.Cryptography.ECDsa]::Create()
        $read = 0
        $key.ImportPkcs8PrivateKey([Convert]::FromBase64String($env:PROFILE_SIGNING_KEY), [ref]$read)
    }
    $own = Get-PublicKey $key
    $keyId = $public.GetEnumerator() | Where-Object Value -CEQ $own | ForEach-Object Key
    if (-not $keyId) { throw "The key isn't one of those in keys.json." }
}
foreach ($w in $builds) {
    $manifest = $utf8.GetBytes((Get-Manifest $w.Id $w.Version $w.Files))
    $signature = $key.SignData($manifest, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
    if (-not (Test-Signature $manifest $keyId $signature)) { throw "$($w.Id): the new signature doesn't verify." }
    $w.Files['manifest.json'] = $manifest
    $w.Files['signature.json'] = $utf8.GetBytes("{`n  ""keyId"": ""$keyId"",`n  ""signature"": ""$([Convert]::ToBase64String($signature))""`n}`n")
}

foreach ($w in $work) {
    $old = @("$PSScriptRoot/signed/$($w.Id)") + ($w.Files ? @() : "$PSScriptRoot/profiles/$($w.Id)")
    $old | Where-Object { Test-Path $_ } | Remove-Item -Recurse -Force
    if ($w.Files) { Write-Files "$PSScriptRoot/signed/$($w.Id)" $w.Files; Write-Host "Signed $($w.Id) $($w.Version) with $keyId." }
    else { Write-Host "Deleted $($w.Id)." }
}
