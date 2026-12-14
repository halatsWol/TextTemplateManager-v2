using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>One downloadable version of an official profile: a .ttmprofile of <see cref="Size"/> bytes with that
/// SHA-256 (lowercase hex).</summary>
public sealed record CatalogVersion(
    SemVersion Version, int FormatVersion, SemVersion MinAppVersion, long Size, string Sha256, Uri Url, string? ReleaseNotes);

/// <summary>An official profile in the catalog, its versions newest first.</summary>
public sealed record CatalogEntry(string Id, string Name, string? Description, IReadOnlyList<string> Targets, IReadOnlyList<CatalogVersion> Versions);

public sealed record CatalogReadResult(ProfileCatalog? Catalog, ProfileError? Error);

public sealed record CatalogDownload(ProfilePackage? Package, ProfileError? Error);

/// <summary>The signed list of official profiles: catalog.json, signed like a manifest by catalog.signature.json
/// ({ keyId, signature }). It carries every version an app may still need, the revoked versions and keys, and the time
/// it was published, so an older catalog served again can't hide updates or bring revoked versions back.</summary>
public sealed class ProfileCatalog
{
    public const string FileName = "catalog.json";
    public const string SignatureFileName = "catalog.signature.json";
    public const int SupportedFormatVersion = 1;

    private const long MaxDownloadSize = 16 * 1024 * 1024;

    private ProfileCatalog(string signedBy, DateTimeOffset published, IReadOnlyList<CatalogEntry> profiles,
        IReadOnlyList<RevokedVersion> revoked, IReadOnlyList<string> revokedKeys)
    {
        SignedBy = signedBy;
        Published = published;
        Profiles = profiles;
        Revoked = revoked;
        RevokedKeys = revokedKeys;
    }

    public string SignedBy { get; }
    public DateTimeOffset Published { get; }
    public IReadOnlyList<CatalogEntry> Profiles { get; }
    public IReadOnlyList<RevokedVersion> Revoked { get; }
    public IReadOnlyList<string> RevokedKeys { get; }

    public CatalogEntry? Entry(string id) => Profiles.FirstOrDefault(p => p.Id == id);

    /// <summary>Reads a catalog whose signature is good for <paramref name="trust"/>. One published before
    /// <paramref name="notBefore"/> (the last one accepted) is refused. Nothing is read before the signature is
    /// checked, and anything malformed refuses the whole catalog; fields it doesn't know are skipped.</summary>
    public static CatalogReadResult Read(byte[] json, byte[] signature, ProfileTrust trust, DateTimeOffset? notBefore = null)
    {
        if (ProfilePackage.ReadSignature(signature) is not { } sig) return Refused(ProfileErrorCode.BadSignature, SignatureFileName);
        if (trust.Verify(sig.KeyId, json, sig.Bytes) is { } code) return Refused(code, SignatureFileName, sig.KeyId);

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            int format = root.GetProperty("formatVersion").GetInt32();
            if (format > SupportedFormatVersion) return Refused(ProfileErrorCode.FormatTooNew, "formatVersion", format.ToString(CultureInfo.InvariantCulture));
            if (format < 1) return Invalid("formatVersion");

            if (!DateTimeOffset.TryParse(root.GetProperty("published").GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published))
                return Invalid("published");
            if (published < notBefore) return Refused(ProfileErrorCode.OutdatedCatalog, "published", published.ToString("o", CultureInfo.InvariantCulture));

            var profiles = new List<CatalogEntry>();
            foreach (var p in root.GetProperty("profiles").EnumerateArray())
            {
                if (ReadEntry(p) is not { } entry) return Invalid("profiles");
                if (profiles.Any(e => e.Id == entry.Id)) return Invalid("profiles", entry.Id);
                profiles.Add(entry);
            }

            var revoked = new List<RevokedVersion>();
            if (root.TryGetProperty("revoked", out var r))
                foreach (var v in r.EnumerateArray())
                {
                    if (v.GetProperty("id").GetString() is not { } id || !SemVersion.TryParse(v.GetProperty("version").GetString(), out var version))
                        return Invalid("revoked");
                    revoked.Add(new(id, version));
                }

            var revokedKeys = new List<string>();
            if (root.TryGetProperty("keys", out var k) && k.TryGetProperty("revoked", out var rk))
                foreach (var key in rk.EnumerateArray())
                    revokedKeys.Add(key.GetString() ?? throw new InvalidOperationException());

            return new(new ProfileCatalog(sig.KeyId, published, profiles, revoked, revokedKeys), null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Invalid("");
        }
    }

    /// <summary>The trust with this catalog's revocations added, as far as its signing key may revoke.</summary>
    public ProfileTrust Apply(ProfileTrust trust) => trust.Revoke(SignedBy, RevokedKeys, Revoked);

    /// <summary>The newest version this app can install: a format it reads, its minAppVersion met (unchecked for a
    /// dev build without a plain version) and not revoked.</summary>
    public CatalogVersion? Installable(string id, SemVersion? appVersion, ProfileTrust trust) =>
        Entry(id)?.Versions.FirstOrDefault(v => v.FormatVersion <= ProfileLoader.SupportedFormatVersion
            && (appVersion is null || v.MinAppVersion <= appVersion) && !trust.IsRevoked(id, v.Version));

    /// <summary>The newest version that isn't revoked, readable or not, for "requires TTM x.y".</summary>
    public CatalogVersion? Newest(string id, ProfileTrust trust) => Entry(id)?.Versions.FirstOrDefault(v => !trust.IsRevoked(id, v.Version));

    /// <summary>Checks a downloaded .ttmprofile against its catalog version: size and SHA-256 as listed, a signed
    /// package that loads, and the id and version the catalog names.</summary>
    public static CatalogDownload CheckDownload(string id, CatalogVersion version, byte[] download, ProfileTrust trust, SemVersion? appVersion = null)
    {
        if (download.LongLength != version.Size || !Convert.ToHexStringLower(SHA256.HashData(download)).Equals(version.Sha256, StringComparison.Ordinal))
            return new(null, new(ProfileErrorCode.DownloadMismatch, "", version.Url.ToString()));

        ProfilePackage package;
        try { package = ProfilePackage.ReadZip(new MemoryStream(download)); }
        catch (InvalidDataException e) { return new(null, new(ProfileErrorCode.InvalidPackage, "", e.Message)); }

        var result = package.LoadOfficial(trust, appVersion);
        if (result.Profile is not { } profile) return new(null, result.Errors[0]);
        if (profile.Id != id || profile.Version != version.Version)
            return new(null, new(ProfileErrorCode.DownloadMismatch, "", $"{profile.Id} {profile.Version}"));
        return new(package, null);
    }

    private static CatalogEntry? ReadEntry(JsonElement p)
    {
        if (p.GetProperty("id").GetString() is not { } id || !ProfileIds.IsWellFormed(id)
            || !id.StartsWith(ProfileIds.OfficialPrefix + ".", StringComparison.Ordinal)) return null;
        if (p.GetProperty("name").GetString() is not { Length: > 0 } name) return null;
        string? description = p.TryGetProperty("description", out var d) ? d.GetString() : null;
        var targets = p.TryGetProperty("targets", out var t) ? t.EnumerateArray().Select(e => e.GetString() ?? throw new InvalidOperationException()).ToList() : [];

        var versions = new List<CatalogVersion>();
        foreach (var v in p.GetProperty("versions").EnumerateArray())
        {
            if (!SemVersion.TryParse(v.GetProperty("version").GetString(), out var version)
                || !SemVersion.TryParse(v.GetProperty("minAppVersion").GetString(), out var minApp)) return null;
            int format = v.GetProperty("formatVersion").GetInt32();
            long size = v.GetProperty("size").GetInt64();
            string sha = v.GetProperty("sha256").GetString() ?? "";
            if (format < 1 || size <= 0 || size > MaxDownloadSize || sha.Length != 64 || !sha.All(char.IsAsciiHexDigitLower)) return null;

            // Only https: the hash protects the content, not who learns which profile is fetched.
            if (!Uri.TryCreate(v.GetProperty("url").GetString(), UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps) return null;
            if (versions.Any(x => x.Version == version)) return null;
            string? notes = v.TryGetProperty("releaseNotes", out var n) ? n.GetString() : null;
            versions.Add(new(version, format, minApp, size, sha, url, notes));
        }
        return versions.Count > 0 ? new(id, name, description, targets, [.. versions.OrderByDescending(x => x.Version)]) : null;
    }

    private static CatalogReadResult Invalid(string path, string? detail = null) => Refused(ProfileErrorCode.InvalidCatalog, path, detail);

    private static CatalogReadResult Refused(ProfileErrorCode code, string path, string? detail = null) => new(null, new(code, path, detail));
}
