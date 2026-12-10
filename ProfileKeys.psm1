# Key files: a .pfx that holds only the private key (ECDSA P-256), encrypted with a password. No certificate.
Add-Type -AssemblyName System.Security.Cryptography.Pkcs

function Write-KeyFile([System.Security.Cryptography.ECDsa]$Key, [string]$Path, [securestring]$Password) {
    $text = ConvertFrom-SecureString $Password -AsPlainText
    $pbe = [System.Security.Cryptography.PbeParameters]::new('Aes256Cbc', 'SHA256', 600000)
    $contents = [System.Security.Cryptography.Pkcs.Pkcs12SafeContents]::new()
    $null = $contents.AddShroudedKey($Key, $text, $pbe)
    $builder = [System.Security.Cryptography.Pkcs.Pkcs12Builder]::new()
    $builder.AddSafeContentsUnencrypted($contents)
    $builder.SealWithMac($text, 'SHA256', 600000)

    # CreateNew: a key file is never overwritten.
    $bytes = $builder.Encode()
    $file = [IO.File]::Open($Path, 'CreateNew')
    try { $file.Write($bytes, 0, $bytes.Length) } finally { $file.Dispose() }
}

function Read-KeyFile([string]$Path, [securestring]$Password) {
    $text = ConvertFrom-SecureString $Password -AsPlainText
    $read = 0
    $pfx = [System.Security.Cryptography.Pkcs.Pkcs12Info]::Decode([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).ProviderPath), [ref]$read)
    if (-not $pfx.VerifyMac($text)) { throw "Wrong password for $Path, or the file is damaged." }
    $bag = $pfx.AuthenticatedSafe.GetBags() | Where-Object { $_ -is [System.Security.Cryptography.Pkcs.Pkcs12ShroudedKeyBag] } | Select-Object -First 1
    if (-not $bag) { throw "$Path holds no key." }
    $key = [System.Security.Cryptography.ECDsa]::Create()
    $key.ImportEncryptedPkcs8PrivateKey($text, $bag.EncryptedPkcs8PrivateKey.ToArray(), [ref]$read)
    $key
}

function Get-PublicKey([System.Security.Cryptography.ECDsa]$Key) { [Convert]::ToBase64String($Key.ExportSubjectPublicKeyInfo()) }

Export-ModuleMember -Function Write-KeyFile, Read-KeyFile, Get-PublicKey
