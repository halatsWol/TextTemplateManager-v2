#Requires -Version 7.4
# Builds the profiles named in the commit messages: copies profiles/ID to signed/ID with its new version and adds
# manifest.json (id, version, SHA-256 of every file) and signature.json (over the manifest's exact bytes). Profiles that
# aren't named stay as they are in signed/. Then it brings catalog/ up to date, the list the app checks for updates
# (served under /profiles/ of the website): a .ttmprofile of every version signed since, catalog.json and
# catalog.signature.json. One problem stops it before anything is written.
#
# Commit message: title, commands, comments, with an empty line between them. Without commands nothing is built.
# One command per line, each with one or more ids separated by commas:
#   test: ID            new -> 0.1.0, 0.x -> next 0.x
#   add: ID             new or 0.x -> 1.0.0
#   patch-update: ID    1.2.3 -> 1.2.4
#   minor-update: ID    1.2.3 -> 1.3.0
#   major-update: ID    1.2.3 -> 2.0.0
#   delete: ID          removes it from profiles/, signed/ and catalog/
#
# The comments become the release notes of the versions the commands make. Revocations still in force are in
# revoked.json: { "versions": [ { "id": ID, "version": V } ], "keys": [ KEYID ] }. A changed revoked.json, or a catalog
# that doesn't match signed/, is signed without commands too; revoking a key needs the backup key (-KeyFile).
#
#   -Since      the commands of the commits after this one count (default: what isn't pushed yet); if it doesn't exist,
#               those of the last commit
#   -Until      and up to this one (default: HEAD). The workflow signs on the branch's newest commit with the commands of
#               its own push; a named profile that a later push changed stops it, since its check saw the older files.
#   -ResignAll  no commands: every profile in signed/ as it is there, with the next minor version and a new signature
#   -Check      only lists what would be done (for the workflow: outputs "sign" and "build", and the run's summary)
#   -BuildTo    with -Check: writes the built profiles there, unsigned, to check them
#   -KeyFile    sign with this .pfx; without it the key comes from PROFILE_SIGNING_KEY (base64 PKCS#8)
#
# Usage: pwsh -File Sign-Profiles.ps1 -Check
param([string]$Since = '@{upstream}', [string]$Until = 'HEAD', [switch]$ResignAll, [switch]$Check, [string]$BuildTo, [string]$KeyFile, [securestring]$Password)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Import-Module "$PSScriptRoot/ProfileKeys.psm1" -Force

$utf8 = [Text.UTF8Encoding]::new($false)
$public = Get-Content "$PSScriptRoot/keys.json" -Raw | ConvertFrom-Json -AsHashtable
$verbs = 'add', 'test', 'patch-update', 'minor-update', 'major-update', 'delete'
$catalogDir = "$PSScriptRoot/catalog"
$catalogUrl = 'https://software.kmarflow.com/TextTemplateManager-v2/profiles/'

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
    $range = $LASTEXITCODE -eq 0 ? @("$Since..$Until") : @('-1', $Until)
    $log = git -C $PSScriptRoot log -z --format=%B @range
    if ($LASTEXITCODE -ne 0) { throw 'git log failed; the changes must be committed first.' }
    ($log -join "`n") -split "`0" | Where-Object { $_.Trim() }
}

# The commands of one message: its second paragraph, if that has any.
function Get-Commands([string]$Message) {
    $paragraphs = @($Message.Trim() -split '\n\s*\n')
    $notes = ($paragraphs | Select-Object -Skip 2) -join "`n`n"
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
                [pscustomobject]@{ Verb = $verb; Id = $id; Notes = $notes ? $notes : $null }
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

function Read-Folder([string]$Folder) {
    $files = [Collections.Generic.SortedDictionary[string, byte[]]]::new([StringComparer]::Ordinal)
    foreach ($file in [IO.Directory]::GetFiles($Folder, '*', 'AllDirectories')) { $files[[IO.Path]::GetRelativePath($Folder, $file).Replace('\', '/')] = [IO.File]::ReadAllBytes($file) }
    , $files
}

# The .ttmprofile of a signed folder, files in path order with a fixed time.
function Get-Package($Files) {
    $stream = [IO.MemoryStream]::new()
    $zip = [IO.Compression.ZipArchive]::new($stream, 'Create', $true)
    foreach ($path in $Files.Keys) {
        $entry = $zip.CreateEntry($path, 'Optimal')
        $entry.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
        $output = $entry.Open()
        try { $output.Write($Files[$path], 0, $Files[$path].Length) } finally { $output.Dispose() }
    }
    $zip.Dispose()
    , $stream.ToArray()
}

function Read-Package([byte[]]$Zip) {
    $archive = [IO.Compression.ZipArchive]::new([IO.MemoryStream]::new($Zip), 'Read')
    try {
        $text = foreach ($name in 'profile.json', 'signature.json') {
            $reader = [IO.StreamReader]::new($archive.GetEntry($name).Open(), $utf8)
            try { $reader.ReadToEnd().TrimStart([char]0xFEFF) } finally { $reader.Dispose() }
        }
        @{ Profile = $text[0] | ConvertFrom-Json -AsHashtable; KeyId = ($text[1] | ConvertFrom-Json -AsHashtable)['keyId'] }
    }
    finally { $archive.Dispose() }
}

function Read-Catalog {
    $path = "$catalogDir/catalog.json"
    if (-not (Test-Path $path)) { return $null }
    $text = [IO.File]::ReadAllText($path)
    @{ Text = $text; Fields = $text | ConvertFrom-Json -AsHashtable; Published = [regex]::Match($text, '(?<="published"\s*:\s*")[^"]*').Value }
}

function Get-Revocations {
    $file = "$PSScriptRoot/revoked.json"
    $fields = (Test-Path $file) ? ([IO.File]::ReadAllText($file) | ConvertFrom-Json -AsHashtable) : @{}
    $versions = @($fields['versions'] | Where-Object { $_ } | ForEach-Object { [ordered]@{ id = $_['id']; version = $_['version'] } })
    foreach ($v in $versions) { if ($v.id -cnotmatch '\Amarflow(\.[a-z0-9-]+)+\z' -or $v.version -cnotmatch '\A\d+\.\d+\.\d+\z') { throw "revoked.json: '$($v.id) $($v.version)' is not an id and a version." } }
    $keys = @($fields['keys'] | Where-Object { $_ })
    $catalog = Read-Catalog
    $old = $catalog ? $catalog.Fields : $null
    @{ Versions = $versions; Keys = $keys; NewKeys = @($keys | Where-Object { $_ -cnotin @($old ? $old['keys']['revoked'] : @()) }) }
}

# catalog/ as signed/ and revoked.json make it: every version signed so far that isn't revoked, newest first. A
# .ttmprofile is made once, for the version in signed/, and never again: apps check it by the SHA-256 listed.
function Get-Catalog {
    $revocations = Get-Revocations
    $old = Read-Catalog
    $oldNotes = @{}
    foreach ($p in @($old ? $old.Fields['profiles'] : @())) { foreach ($v in $p['versions']) { $oldNotes["$($p['id'])/$($v['version'])"] = $v['releaseNotes'] } }

    $write = [ordered]@{}
    $remove = [Collections.Generic.List[string]]::new()
    $ids = @(Get-ChildItem "$PSScriptRoot/signed" -Directory -ErrorAction Ignore | ForEach-Object Name | Sort-Object)
    Get-ChildItem $catalogDir -Directory -ErrorAction Ignore | Where-Object Name -CNotIn $ids | ForEach-Object { $remove.Add($_.Name) }

    $profiles = foreach ($id in $ids) {
        $files = Read-Folder "$PSScriptRoot/signed/$id"
        $current = ($utf8.GetString($files['manifest.json']) | ConvertFrom-Json -AsHashtable)['version']
        $packages = @{}
        # ID_VERSION.ttmprofile, so a download says what it is; any other file there goes.
        foreach ($file in Get-ChildItem "$catalogDir/$id" -File -ErrorAction Ignore) {
            if ($file.Name -clike "${id}_*.ttmprofile") { $packages[$file.BaseName.Substring($id.Length + 1)] = [IO.File]::ReadAllBytes($file.FullName) }
            else { $remove.Add("$id/$($file.Name)") }
        }
        if (-not $packages.ContainsKey($current)) { $packages[$current] = $write["$id/${id}_$current.ttmprofile"] = Get-Package $files }

        $newest = $null
        $versions = @(foreach ($version in $packages.Keys | Sort-Object { [version]$_ } -Descending) {
            $package = Read-Package $packages[$version]
            if ("$id $version" -cin @($revocations.Versions | ForEach-Object { "$($_.id) $($_.version)" }) -or $package.KeyId -cin $revocations.Keys) {
                if (-not $write.Contains("$id/${id}_$version.ttmprofile")) { $remove.Add("$id/${id}_$version.ttmprofile") }
                $write.Remove("$id/${id}_$version.ttmprofile")
                continue
            }
            $newest ??= $package.Profile
            # A version made again under its new file name keeps its notes.
            $notes = ($write.Contains("$id/${id}_$version.ttmprofile") -and $releaseNotes[$id]) ? $releaseNotes[$id] : $oldNotes["$id/$version"]
            $entry = [ordered]@{
                version = $version
                formatVersion = $package.Profile['formatVersion']
                minAppVersion = $package.Profile['minAppVersion']
                size = $packages[$version].Length
                sha256 = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($packages[$version])).ToLowerInvariant()
                url = "$catalogUrl$id/${id}_$version.ttmprofile"
            }
            if ($notes) { $entry.releaseNotes = $notes }
            $entry
        })
        # The app refuses a catalog with an entry without versions.
        if (-not $versions) { continue }
        $entry = [ordered]@{ id = $id; name = $newest['name'] }
        if ($newest['description']) { $entry.description = $newest['description'] }
        $entry.targets = @($newest['targets'] | Where-Object { $_ })
        $entry.versions = $versions
        $entry
    }

    $fields = [ordered]@{
        formatVersion = 1
        published = $null
        profiles = @($profiles)
        revoked = $revocations.Versions
        keys = [ordered]@{ revoked = $revocations.Keys }
    }
    $format = { param($published) $fields.published = $published; ($fields | ConvertTo-Json -Depth 8).Replace("`r`n", "`n") + "`n" }.GetNewClosure()
    $upToDate = $old -and $old.Text -ceq (& $format $old.Published) -and (Test-Path "$catalogDir/catalog.signature.json") -and $(
        $signature = [IO.File]::ReadAllText("$catalogDir/catalog.signature.json") | ConvertFrom-Json -AsHashtable
        Test-Signature $utf8.GetBytes($old.Text) $signature['keyId'] ([Convert]::FromBase64String($signature['signature'])))
    @{ Format = $format; Write = $write; Remove = $remove; Changed = -not $upToDate -or $write.Count -or $remove.Count; Revocations = $revocations }
}

# Over several commits the newest command for a profile wins.
$commands = [ordered]@{}
$releaseNotes = @{}
if (-not $ResignAll) {
    foreach ($message in Get-Messages) {
        foreach ($c in Get-Commands $message) { if (-not $commands.Contains($c.Id)) { $commands[$c.Id] = $c.Verb; $releaseNotes[$c.Id] = $c.Notes } }
    }
    # Only what the commands' own push checked gets signed.
    foreach ($id in $commands.Keys) {
        git -C $PSScriptRoot diff --quiet $Until HEAD -- "profiles/$id"
        if ($LASTEXITCODE -ne 0) { throw "${id}: profiles/$id was changed by a later push. Push the command again, so the new files are checked before they are signed." }
    }
}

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

$catalog = $work ? $null : (Get-Catalog)
$revocations = $catalog ? $catalog.Revocations : (Get-Revocations)
$newKeys = $revocations.NewKeys ? "Revoking $($revocations.NewKeys -join ', ') needs the backup key: sign on this PC with -KeyFile." : $null

if ($Check) {
    $lines = @($work | ForEach-Object { "- $($_.Verb): $($_.Id) $($_.Version ? "$($_.Version) (was: $($_.Was))" : "(was: $($_.Was))")" })
    if ($catalog.Changed) { $lines += '- catalog: signed again, it doesn''t match signed/ and revoked.json' }
    if ($newKeys) { $lines += "- $newKeys" }
    $text = $lines ? ($lines -join "`n") : $nothing
    Write-Host $text
    if ($BuildTo) { foreach ($w in $builds) { Write-Files "$BuildTo/$($w.Id)" $w.Files } }
    if ($env:GITHUB_OUTPUT) { "sign=$($work -or $catalog.Changed ? 'true' : 'false')", "build=$($builds ? 'true' : 'false')" >> $env:GITHUB_OUTPUT }
    if ($env:GITHUB_STEP_SUMMARY) { ($env:COMPARE_URL ? "$text`n`n[What this push changed]($env:COMPARE_URL)" : $text) >> $env:GITHUB_STEP_SUMMARY }
    if ($newKeys -and $env:GITHUB_ACTIONS) { throw $newKeys }
    return
}
if (-not $work -and -not $catalog.Changed) { Write-Host $nothing; return }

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
# The app trusts only the backup key to revoke keys, and no catalog signed by a revoked one.
if ($newKeys -and $keyId -cnotlike 'backup-*') { throw $newKeys }
if ($keyId -cin $revocations.Keys) { throw "revoked.json revokes $keyId, the key this would be signed with." }

function New-Signature([byte[]]$Data) {
    $signature = $key.SignData($Data, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
    if (-not (Test-Signature $Data $keyId $signature)) { throw "The new signature doesn't verify." }
    $utf8.GetBytes("{`n  ""keyId"": ""$keyId"",`n  ""signature"": ""$([Convert]::ToBase64String($signature))""`n}`n")
}

foreach ($w in $builds) {
    $manifest = $utf8.GetBytes((Get-Manifest $w.Id $w.Version $w.Files))
    $w.Files['signature.json'] = New-Signature $manifest
    $w.Files['manifest.json'] = $manifest
}

foreach ($w in $work) {
    $old = @("$PSScriptRoot/signed/$($w.Id)") + ($w.Files ? @() : "$PSScriptRoot/profiles/$($w.Id)")
    $old | Where-Object { Test-Path $_ } | Remove-Item -Recurse -Force
    if ($w.Files) { Write-Files "$PSScriptRoot/signed/$($w.Id)" $w.Files; Write-Host "Signed $($w.Id) $($w.Version) with $keyId." }
    else { Write-Host "Deleted $($w.Id)." }
}

$catalog = Get-Catalog
if (-not $catalog.Changed) { return }
foreach ($path in $catalog.Remove) { Remove-Item "$catalogDir/$path" -Recurse -Force }
foreach ($path in $catalog.Write.Keys) {
    $null = New-Item -ItemType Directory -Force (Split-Path "$catalogDir/$path")
    [IO.File]::WriteAllBytes("$catalogDir/$path", $catalog.Write[$path])
}
$json = $utf8.GetBytes((& $catalog.Format ([DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ'))))
$signature = New-Signature $json
$null = New-Item -ItemType Directory -Force $catalogDir
[IO.File]::WriteAllBytes("$catalogDir/catalog.json", $json)
[IO.File]::WriteAllBytes("$catalogDir/catalog.signature.json", $signature)
Write-Host "Catalog signed with $keyId$($catalog.Write.Count ? ", new: $($catalog.Write.Keys -join ', ')" : '')."
