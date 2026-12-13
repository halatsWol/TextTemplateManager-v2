using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>A public key official profiles may be signed with: ECDSA P-256, base64 SubjectPublicKeyInfo. Only the
/// offline backup key may revoke keys, so a stolen main key can't revoke it first.</summary>
public sealed record TrustedKey(string Id, string PublicKey, bool MayRevokeKeys = false);

/// <summary>One version of a profile that must not be installed any more.</summary>
public readonly record struct RevokedVersion(string Id, SemVersion Version);

/// <summary>Which signatures count: the trusted keys without the revoked ones, and the versions that must not be
/// installed. Immutable; <see cref="Revoke"/> gives a new one.</summary>
public sealed class ProfileTrust
{
    private readonly IReadOnlyDictionary<string, TrustedKey> keys;
    private readonly IReadOnlySet<string> revokedKeys;
    private readonly IReadOnlySet<RevokedVersion> revokedVersions;

    public ProfileTrust(IEnumerable<TrustedKey> keys)
        : this(keys.ToDictionary(k => k.Id, StringComparer.Ordinal), new HashSet<string>(), new HashSet<RevokedVersion>()) { }

    private ProfileTrust(IReadOnlyDictionary<string, TrustedKey> keys, IReadOnlySet<string> revokedKeys, IReadOnlySet<RevokedVersion> revokedVersions)
    {
        this.keys = keys;
        this.revokedKeys = revokedKeys;
        this.revokedVersions = revokedVersions;
    }

    /// <summary>The keys this app trusts, as in keys.json on the branch profiles.</summary>
    public static ProfileTrust App { get; } = new([
        new("main-2026", "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE6lg0HJzbJv8wCucV8lH7U0M/eBXCcSSPb6+abLnlMoFNNEsu2h2YWfmMDAYrw4ZZMxPevI/YPg0I5efADUWL8w=="),
        new("backup-2026", "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEAhtvDjBXems5B5DBTCHOtwjBHIrqX74G0gkUCON7fKjeqYsyXTVeMhnFeou7ME9eO0pDBVbXrm57qkETzYy+Ig==", MayRevokeKeys: true),
    ]);

    public bool IsRevoked(string id, SemVersion version) => revokedVersions.Contains(new(id, version));

    public bool IsRevokedKey(string keyId) => revokedKeys.Contains(keyId);

    public IReadOnlySet<string> RevokedKeys => revokedKeys;

    /// <summary>Adds key revocations the app kept from earlier catalogs: a later catalog signed by a key that may not
    /// revoke keys can't list them with effect, so they would otherwise be lost.</summary>
    public ProfileTrust KeepRevokedKeys(IEnumerable<string> keyIds) =>
        new(keys, revokedKeys.Concat(keyIds).ToHashSet(StringComparer.Ordinal), revokedVersions);

    /// <summary>Checks a signature (r and s, 64 bytes) over the exact bytes; null when it is good.</summary>
    public ProfileErrorCode? Verify(string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        if (!keys.TryGetValue(keyId, out var key)) return ProfileErrorCode.UntrustedKey;
        if (revokedKeys.Contains(keyId)) return ProfileErrorCode.RevokedKey;

        using var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key.PublicKey), out _);
        return ecdsa.KeySize == 256 && ecdsa.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            ? null : ProfileErrorCode.BadSignature;
    }

    /// <summary>Adds revocations from a list whose signature by <paramref name="signedBy"/> was already verified.
    /// Any trusted key can revoke versions, only the backup key other keys. An untrusted or revoked one revokes
    /// nothing.</summary>
    public ProfileTrust Revoke(string signedBy, IEnumerable<string> keyIds, IEnumerable<RevokedVersion> versions)
    {
        if (!keys.TryGetValue(signedBy, out var signer) || revokedKeys.Contains(signedBy)) return this;
        return new(keys,
            revokedKeys.Concat(keyIds.Where(k => signer.MayRevokeKeys && k != signedBy)).ToHashSet(StringComparer.Ordinal),
            revokedVersions.Concat(versions).ToHashSet());
    }
}
