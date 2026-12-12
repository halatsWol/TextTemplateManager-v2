using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The signed catalog: read only with a good signature, never older than the last one, revocations as far as
/// the signing key may, the newest version an app can install, and downloads checked against it.</summary>
public sealed class ProfileCatalogTests
{
    private const string Id = ProfileIds.HtmlAtlassian;
    private static readonly TestSigner Main = new("main"), Backup = new("backup", mayRevokeKeys: true), Stranger = new("main");
    private static readonly ProfileTrust Trust = new([Main.Key, Backup.Key]);
    private static readonly DateTimeOffset Today = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);

    private static JsonObject Version(string version, string minApp = "2.10.0", int format = 1, byte[]? download = null) => new()
    {
        ["version"] = version,
        ["formatVersion"] = format,
        ["minAppVersion"] = minApp,
        ["size"] = download?.Length ?? 100,
        ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(download ?? [])),
        ["url"] = $"https://software.kmarflow.com/TextTemplateManager-v2/profiles/{Id}/{version}.ttmprofile",
        ["releaseNotes"] = "notes",
    };

    private static JsonObject Catalog(params JsonObject[] versions) => new()
    {
        ["formatVersion"] = 1,
        ["published"] = "2026-12-12T08:00:00Z",
        ["profiles"] = new JsonArray(new JsonObject
        {
            ["id"] = Id,
            ["name"] = "HTML (Atlassian)",
            ["description"] = "Confluence and Jira",
            ["targets"] = new JsonArray("Confluence", "Jira"),
            ["versions"] = new JsonArray([.. versions]),
        }),
    };

    private static CatalogReadResult Read(JsonObject catalog, TestSigner? signer = null, ProfileTrust? trust = null, DateTimeOffset? notBefore = null)
    {
        byte[] json = Encoding.UTF8.GetBytes(catalog.ToJsonString());
        return ProfileCatalog.Read(json, Signature(signer ?? Main, json), trust ?? Trust, notBefore);
    }

    private static byte[] Signature(TestSigner signer, byte[] json) =>
        JsonSerializer.SerializeToUtf8Bytes(new { keyId = signer.Key.Id, signature = signer.Sign(json) });

    private static byte[] Download(string version, string id = Id)
    {
        var package = Main.Package(Edit(OfficialProfiles.BundledJson(Id), j => { j["version"] = version; j["id"] = id; }));
        using var zip = new MemoryStream();
        package.WriteZip(zip);
        return zip.ToArray();
    }

    [Fact]
    public void A_signed_catalog_lists_its_profiles_and_versions_newest_first()
    {
        var result = Read(Catalog(Version("1.0.0"), Version("1.2.0"), Version("1.1.0")));

        Assert.Null(result.Error);
        var catalog = result.Catalog!;
        Assert.Equal("main", catalog.SignedBy);
        Assert.Equal(Today, catalog.Published);
        var entry = Assert.Single(catalog.Profiles);
        Assert.Equal((Id, "HTML (Atlassian)", "Confluence and Jira"), (entry.Id, entry.Name, entry.Description));
        Assert.Equal(["Confluence", "Jira"], entry.Targets);
        Assert.Equal(["1.2.0", "1.1.0", "1.0.0"], entry.Versions.Select(v => v.Version.ToString()));
        Assert.Equal("notes", entry.Versions[0].ReleaseNotes);
    }

    [Fact]
    public void Fields_it_does_not_know_are_skipped()
    {
        var catalog = Catalog(Version("1.0.0"));
        catalog["mirror"] = "later";
        catalog["profiles"]![0]!["icon"] = "x.svg";

        Assert.Null(Read(catalog).Error);
    }

    [Fact]
    public void A_changed_byte_or_an_untrusted_key_refuses_the_catalog()
    {
        byte[] json = Encoding.UTF8.GetBytes(Catalog(Version("1.0.0")).ToJsonString());
        byte[] signature = Signature(Main, json);
        byte[] changed = Encoding.UTF8.GetBytes(Catalog(Version("1.0.1")).ToJsonString());

        Assert.Equal(ProfileErrorCode.BadSignature, ProfileCatalog.Read(changed, signature, Trust).Error?.Code);
        Assert.Equal(ProfileErrorCode.BadSignature, Read(Catalog(Version("1.0.0")), Stranger).Error?.Code);
        Assert.Equal(ProfileErrorCode.UntrustedKey, Read(Catalog(Version("1.0.0")), new TestSigner("other")).Error?.Code);
        Assert.Equal(ProfileErrorCode.BadSignature, ProfileCatalog.Read(json, "{}"u8.ToArray(), Trust).Error?.Code);
    }

    [Fact]
    public void A_key_the_trust_revoked_signs_no_catalog()
    {
        var trust = Trust.Revoke("backup", ["main"], []);

        Assert.Equal(ProfileErrorCode.RevokedKey, Read(Catalog(Version("1.0.0")), trust: trust).Error?.Code);
        Assert.Null(Read(Catalog(Version("1.0.0")), Backup, trust).Error);
    }

    [Fact]
    public void An_older_catalog_than_the_last_one_is_refused()
    {
        Assert.Equal(ProfileErrorCode.OutdatedCatalog, Read(Catalog(Version("1.0.0")), notBefore: Today.AddSeconds(1)).Error?.Code);
        Assert.Null(Read(Catalog(Version("1.0.0")), notBefore: Today).Error);
    }

    [Fact]
    public void A_newer_catalog_format_is_refused_as_too_new()
    {
        var catalog = Catalog(Version("1.0.0"));
        catalog["formatVersion"] = 2;

        Assert.Equal(ProfileErrorCode.FormatTooNew, Read(catalog).Error?.Code);
    }

    public static TheoryData<string> Malformed => new()
    {
        "published", "profiles.id", "profiles.custom-id", "profiles.name", "profiles.no-versions", "versions.version",
        "versions.sha256", "versions.size", "versions.too-large", "versions.http", "versions.twice", "profiles.twice", "revoked.version",
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public void A_malformed_catalog_is_refused_as_a_whole(string what)
    {
        var catalog = Catalog(Version("1.0.0"));
        var entry = catalog["profiles"]![0]!.AsObject();
        var version = entry["versions"]![0]!.AsObject();
        switch (what)
        {
            case "published": catalog["published"] = "yesterday"; break;
            case "profiles.id": entry["id"] = "Marflow.X"; break;
            case "profiles.custom-id": entry["id"] = "my.html"; break;
            case "profiles.name": entry["name"] = ""; break;
            case "profiles.no-versions": entry["versions"] = new JsonArray(); break;
            case "versions.version": version["version"] = "1.0"; break;
            case "versions.sha256": version["sha256"] = new string('A', 64); break;
            case "versions.size": version["size"] = 0; break;
            case "versions.too-large": version["size"] = 17 * 1024 * 1024; break;
            case "versions.http": version["url"] = "http://software.kmarflow.com/x.ttmprofile"; break;
            case "versions.twice": entry["versions"]!.AsArray().Add(Version("1.0.0")); break;
            case "profiles.twice": catalog["profiles"]!.AsArray().Add(entry.DeepClone()); break;
            case "revoked.version": catalog["revoked"] = new JsonArray(new JsonObject { ["id"] = Id, ["version"] = "x" }); break;
        }

        var result = Read(catalog);
        Assert.Null(result.Catalog);
        Assert.Equal(ProfileErrorCode.InvalidCatalog, result.Error?.Code);
    }

    [Fact]
    public void The_newest_version_the_app_can_read_is_the_one_to_install()
    {
        var catalog = Read(Catalog(Version("1.0.0", "2.9.0"), Version("1.1.0", "2.10.0"), Version("1.2.0", "2.11.0"), Version("2.0.0", "2.10.0", format: 2))).Catalog!;
        SemVersion app = new(2, 10, 0);

        Assert.Equal("1.1.0", catalog.Installable(Id, app, Trust)?.Version.ToString());
        Assert.Equal("1.0.0", catalog.Installable(Id, new(2, 9, 5), Trust)?.Version.ToString());
        Assert.Null(catalog.Installable(Id, new(2, 8, 0), Trust));
        Assert.Equal("1.2.0", catalog.Installable(Id, null, Trust)?.Version.ToString());
        Assert.Equal("2.0.0", catalog.Newest(Id, Trust)?.Version.ToString());
        Assert.Null(catalog.Installable("marflow.other", app, Trust));
    }

    [Fact]
    public void Revoked_versions_are_skipped_and_only_the_backup_key_revokes_keys()
    {
        var json = Catalog(Version("1.0.0"), Version("1.1.0"));
        json["revoked"] = new JsonArray(new JsonObject { ["id"] = Id, ["version"] = "1.1.0" });
        json["keys"] = new JsonObject { ["revoked"] = new JsonArray("main", "backup") };

        var byMain = Read(json).Catalog!;
        var trust = byMain.Apply(Trust);
        Assert.Equal("1.0.0", byMain.Installable(Id, null, trust)?.Version.ToString());
        Assert.NotEqual(ProfileErrorCode.RevokedKey, trust.Verify("main", [], new byte[64]));

        var byBackup = Read(json, Backup).Catalog!;
        trust = byBackup.Apply(Trust);
        Assert.Equal(ProfileErrorCode.RevokedKey, trust.Verify("main", [], new byte[64]));
        Assert.NotEqual(ProfileErrorCode.RevokedKey, trust.Verify("backup", [], new byte[64]));
    }

    [Fact]
    public void A_download_is_checked_against_its_catalog_version()
    {
        byte[] download = Download("1.1.0");
        var version = Read(Catalog(Version("1.1.0", download: download))).Catalog!.Entry(Id)!.Versions[0];

        var ok = ProfileCatalog.CheckDownload(Id, version, download, Trust);
        Assert.Null(ok.Error);
        Assert.Equal("1.1.0", ok.Package!.LoadOfficial(Trust).Profile?.Version.ToString());

        byte[] changed = [.. download];
        changed[^1] ^= 1;
        Assert.Equal(ProfileErrorCode.DownloadMismatch, ProfileCatalog.CheckDownload(Id, version, changed, Trust).Error?.Code);
        Assert.Equal(ProfileErrorCode.DownloadMismatch, ProfileCatalog.CheckDownload(Id, version, [.. download, 0], Trust).Error?.Code);
        Assert.Equal(ProfileErrorCode.DownloadMismatch, ProfileCatalog.CheckDownload("marflow.other", version, download, Trust).Error?.Code);
    }

    [Fact]
    public void A_download_of_another_version_or_badly_signed_is_refused_even_when_the_hash_matches()
    {
        byte[] other = Download("1.0.0");
        var listedAsNewer = Read(Catalog(Version("1.1.0", download: other))).Catalog!.Entry(Id)!.Versions[0];
        Assert.Equal(ProfileErrorCode.DownloadMismatch, ProfileCatalog.CheckDownload(Id, listedAsNewer, other, Trust).Error?.Code);

        var package = new TestSigner("other").Package(Edit(OfficialProfiles.BundledJson(Id), j => j["version"] = "1.1.0"));
        using var zip = new MemoryStream();
        package.WriteZip(zip);
        byte[] untrusted = zip.ToArray();
        var version = Read(Catalog(Version("1.1.0", download: untrusted))).Catalog!.Entry(Id)!.Versions[0];
        Assert.Equal(ProfileErrorCode.UntrustedKey, ProfileCatalog.CheckDownload(Id, version, untrusted, Trust).Error?.Code);

        byte[] notZip = "not a zip"u8.ToArray();
        version = Read(Catalog(Version("1.1.0", download: notZip))).Catalog!.Entry(Id)!.Versions[0];
        Assert.Equal(ProfileErrorCode.InvalidPackage, ProfileCatalog.CheckDownload(Id, version, notZip, Trust).Error?.Code);
    }
}
