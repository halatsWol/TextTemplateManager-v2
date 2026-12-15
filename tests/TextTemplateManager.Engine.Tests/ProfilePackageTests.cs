using System.Text;
using System.Text.Json;
using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>What counts as official: a trusted signature over the manifest, every file as the manifest lists it, and a
/// marflow id. Any changed byte, copied signature or revoked key is refused.</summary>
public class ProfilePackageTests
{
    private static readonly string Atlassian = OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian);
    private static readonly TestSigner Main = new("main"), Backup = new("backup", mayRevokeKeys: true), Stranger = new("stranger");
    private static readonly ProfileTrust Trust = new([Main.Key, Backup.Key]);

    private static readonly (string Id, ProfilePackage Package)[] Shipped =
        [.. ProfileIds.Core.Select(id => (id, CoreProfiles.Package(id))), .. OfficialProfiles.Bundled.Select(id => (id, OfficialProfiles.Package(id)))];

    private static ProfileErrorCode Refusal(Dictionary<string, byte[]> files, ProfileTrust? trust = null) =>
        Assert.Single(new ProfilePackage(files).LoadOfficial(trust ?? Trust).Errors).Code;

    private static string Manifest(Dictionary<string, byte[]> files) => Encoding.UTF8.GetString(files[ProfilePackage.ManifestFile]);

    [Fact]
    public void A_signed_package_loads_with_either_key()
    {
        foreach (var signer in new[] { Main, Backup })
        {
            var result = signer.Package(Atlassian, ("readme.md", "# Hi"), ("tests/one.html", "<p>x</p>")).LoadOfficial(Trust);
            Assert.True(result.Success, string.Join("; ", result.Errors));
            Assert.Equal(ProfileIds.HtmlAtlassian, result.Profile!.Id);
        }
    }

    [Theory]
    [InlineData(ProfilePackage.ManifestFile)]
    [InlineData(ProfilePackage.SignatureFile)]
    public void Without_manifest_or_signature_it_is_not_signed(string missing)
    {
        var files = Main.Files(Atlassian);
        files.Remove(missing);
        Assert.Equal(ProfileErrorCode.NotSigned, Refusal(files));
    }

    [Fact]
    public void Any_changed_byte_is_refused()
    {
        foreach (var (file, code) in new[]
        {
            (ProfilePackage.ProfileFile, ProfileErrorCode.FileMismatch),
            ("readme.md", ProfileErrorCode.FileMismatch),
            (ProfilePackage.ManifestFile, ProfileErrorCode.BadSignature),
        })
        {
            var files = Main.Files(Atlassian, ("readme.md", "# Hi"));
            files[file] = [.. files[file], (byte)' '];
            Assert.Equal(code, Refusal(files));
        }
    }

    [Fact]
    public void An_added_or_missing_file_is_refused()
    {
        var added = Main.Files(Atlassian);
        added["extra.txt"] = [1];
        Assert.Equal(ProfileErrorCode.FileMismatch, Refusal(added));

        var removed = Main.Files(Atlassian, ("readme.md", "# Hi"));
        removed.Remove("readme.md");
        Assert.Equal(ProfileErrorCode.FileMismatch, Refusal(removed));
    }

    [Fact]
    public void A_custom_profile_renamed_to_marflow_cant_borrow_a_signature()
    {
        var files = Main.Files(Atlassian);
        files[ProfilePackage.ProfileFile] = Encoding.UTF8.GetBytes(Edit(Xurrent, j => j["id"] = ProfileIds.HtmlAtlassian));
        Assert.Equal(ProfileErrorCode.FileMismatch, Refusal(files));
    }

    [Fact]
    public void A_good_signature_on_another_id_is_refused() =>
        Assert.Equal(ProfileErrorCode.InvalidId, Refusal(Main.Files(Xurrent)));

    [Fact]
    public void The_manifest_names_the_profiles_id_and_version()
    {
        var files = Main.Files(Atlassian);
        Assert.Equal(ProfileErrorCode.InvalidManifest, Refusal(Main.WithManifest(files, Manifest(files).Replace("\"1.0.0\"", "\"1.0.1\""))));
        Assert.Equal(ProfileErrorCode.InvalidManifest, Refusal(Main.WithManifest(files, Manifest(files).Replace("html-atlassian", "html-other"))));
    }

    [Theory]
    [InlineData("../evil.json")]
    [InlineData("a/../../evil.json")]
    [InlineData("/evil.json")]
    [InlineData("C:/evil.json")]
    [InlineData("a\\\\evil.json")]
    [InlineData("evil.")]
    [InlineData("a//b")]
    [InlineData("PROFILE.json")]
    [InlineData("manifest.json")]
    public void A_manifest_with_an_unsafe_or_repeated_path_is_refused(string path)
    {
        var files = Main.Files(Atlassian);
        Assert.Equal(ProfileErrorCode.InvalidManifest, Refusal(Main.WithManifest(files, Manifest(files).Replace("\"files\":{", $"\"files\":{{\"{path}\":\"00\","))));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"id":"marflow.x","version":"1.0.0","files":{}}""")]
    [InlineData("""{"id":"marflow.x","version":"1.0","files":{"profile.json":"00"}}""")]
    [InlineData("""{"id":null,"version":"1.0.0","files":{"profile.json":"00"}}""")]
    [InlineData("""{"id":"marflow.x","version":"1.0.0","files":{"profile.json":"00"},"more":1}""")]
    [InlineData("""{"id":"marflow.x","version":"1.0.0","files":{"profile.json":5}}""")]
    public void A_signed_but_malformed_manifest_is_refused(string manifest) =>
        Assert.Equal(ProfileErrorCode.InvalidManifest, Refusal(Main.WithManifest(Main.Files(Atlassian), manifest)));

    [Theory]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"keyId":"main"}""")]
    [InlineData("""{"keyId":null,"signature":"AAAA"}""")]
    [InlineData("""{"keyId":"main","signature":"?"}""")]
    [InlineData("""{"keyId":"main","signature":""}""")]
    [InlineData("""{"keyId":"main","signature":"AAAA"}""")]
    public void A_malformed_signature_is_refused(string signature)
    {
        var files = Main.Files(Atlassian);
        files[ProfilePackage.SignatureFile] = Encoding.UTF8.GetBytes(signature);
        Assert.Equal(ProfileErrorCode.BadSignature, Refusal(files));
    }

    [Fact]
    public void Only_trusted_keys_count_and_only_under_their_own_id()
    {
        Assert.Equal(ProfileErrorCode.UntrustedKey, Refusal(Stranger.Files(Atlassian)));
        Assert.Equal(ProfileErrorCode.BadSignature, Refusal(new TestSigner("main").Files(Atlassian)));
    }

    [Fact]
    public void A_signed_profile_still_has_to_be_valid_and_fit_the_app()
    {
        Assert.Equal(ProfileErrorCode.UnknownField, Refusal(Main.Files(Edit(Atlassian, j => j["nope"] = 1))));
        Assert.Equal(ProfileErrorCode.AppTooOld, Assert.Single(Main.Package(Atlassian).LoadOfficial(Trust, new SemVersion(2, 8, 1)).Errors).Code);
    }

    [Fact]
    public void A_byte_order_mark_in_the_profile_is_fine() =>
        Assert.True(Main.Package((char)0xFEFF + Atlassian).LoadOfficial(Trust).Success);

    [Fact]
    public void A_revoked_key_no_longer_counts()
    {
        var trust = Trust.Revoke("backup", ["main"], []);
        Assert.Equal(ProfileErrorCode.RevokedKey, Refusal(Main.Files(Atlassian), trust));
        Assert.True(Backup.Package(Atlassian).LoadOfficial(trust).Success);
    }

    [Fact]
    public void Only_the_backup_key_revokes_keys_so_a_stolen_main_key_cant_get_there_first()
    {
        var version = new RevokedVersion(ProfileIds.HtmlAtlassian, new SemVersion(1, 0, 0));
        var stolen = Trust.Revoke("main", ["backup"], [version]);
        Assert.True(Backup.Package(Atlassian).LoadOfficial(stolen).Success);
        Assert.True(stolen.IsRevoked(version.Id, version.Version));   // versions are the main key's job
        Assert.Equal(ProfileErrorCode.RevokedKey, Refusal(Main.Files(Atlassian), stolen.Revoke("backup", ["main"], [])));
    }

    [Fact]
    public void A_key_cant_revoke_itself_and_an_untrusted_or_revoked_one_revokes_nothing()
    {
        var version = new RevokedVersion(ProfileIds.HtmlAtlassian, new SemVersion(1, 0, 0));
        Assert.True(Backup.Package(Atlassian).LoadOfficial(Trust.Revoke("backup", ["backup"], [])).Success);
        Assert.Same(Trust, Trust.Revoke("stranger", ["main"], [version]));

        var mainRevoked = Trust.Revoke("backup", ["main"], []);
        Assert.Same(mainRevoked, mainRevoked.Revoke("main", ["backup"], [version]));
    }

    private static IReadOnlyList<string> Check(string id, string json, params (string Path, string Content)[] more) =>
        new ProfilePackage(more.Prepend((ProfilePackage.ProfileFile, json)).ToDictionary(f => f.Item1, f => Encoding.UTF8.GetBytes(f.Item2))).CheckContent(id);

    [Fact]
    public void Every_bundled_profile_is_signed_with_a_key_the_app_trusts_and_no_test_version()
    {
        Assert.All(Shipped, shipped =>
        {
            var (id, package) = shipped;
            var result = package.LoadOfficial(ProfileTrust.App);
            Assert.True(result.Success, string.Join("; ", result.Errors));
            Assert.True(result.Profile!.Version.Major > 0, $"{id} {result.Profile.Version}");
        });
    }

    [Fact]
    public void Of_the_apps_keys_only_the_backup_key_can_revoke_the_other()
    {
        var shipped = OfficialProfiles.Package(ProfileIds.HtmlAtlassian);
        Assert.True(shipped.LoadOfficial(ProfileTrust.App.Revoke("main-2026", ["backup-2026", "main-2026"], [])).Success);
        Assert.Equal(ProfileErrorCode.RevokedKey, Assert.Single(shipped.LoadOfficial(ProfileTrust.App.Revoke("backup-2026", ["main-2026"], [])).Errors).Code);
    }

    [Fact]
    public void Every_bundled_profile_passes_the_check_before_signing_and_its_own_tests()
    {
        foreach (var (id, package) in Shipped)
        {
            Assert.Contains(package.Files.Keys, p => p.StartsWith("tests/"));
            Assert.Empty(package.CheckContent(id));
        }
    }

    [Fact]
    public void The_check_before_signing_names_what_is_wrong()
    {
        Assert.Equal(["no profile.json"], new ProfilePackage(new Dictionary<string, byte[]>()).CheckContent("marflow.x"));
        Assert.Contains("InvalidJson", Assert.Single(Check(ProfileIds.HtmlAtlassian, "{")));
        Assert.Contains("expected marflow.other", Assert.Single(Check("marflow.other", Atlassian)));
        Assert.Contains("not an official id", Assert.Single(Check("acme.x", Edit(Atlassian, j => j["id"] = "acme.x"))));
        Assert.Contains("a b.txt", Assert.Single(Check(ProfileIds.HtmlAtlassian, Atlassian, ("a b.txt", ""))));
    }

    [Fact]
    public void A_package_test_compares_the_output_and_never_goes_unrun()
    {
        string markdown = CoreProfiles.BundledJson(ProfileIds.Markdown);
        Assert.Empty(Check(ProfileIds.Markdown, markdown, ("tests/a.html", "<p><strong>x</strong></p>\r\n"), ("tests/a.expected.txt", "**x**\r\n")));
        Assert.Contains("got\n**x**", Assert.Single(Check(ProfileIds.Markdown, markdown, ("tests/a.html", "<p><strong>x</strong></p>"), ("tests/a.expected.txt", "x"))));
        Assert.Contains("no tests/a.expected.txt", Assert.Single(Check(ProfileIds.Markdown, markdown, ("tests/a.html", "<p>x</p>"))));
        Assert.Contains("no input", Assert.Single(Check(ProfileIds.Markdown, markdown, ("tests/a.expected.txt", "x"))));
        Assert.NotEmpty(Check(ProfileIds.Markdown, markdown, ("tests/a.html", "<p>x</p>"), ("tests/a.expected.html", "<p>x</p>")));
    }

    private const string OfficialComposite = "marflow.composite.x";

    private static string CompositeWith(string textPart) => Edit(Composite, j =>
    {
        j["id"] = OfficialComposite;
        j["name"] = "X";
        j["compose"]![2]!["from"] = textPart;
        j["compose"]![2]!.AsObject().Remove("fallback");
    });

    [Fact]
    public void A_composites_tests_check_each_slot_they_name_with_the_bundled_parts()
    {
        const string input = "<p>Hi <strong>you</strong></p>";
        var expected = ProfileSet.Bundled.Render(ProfileIds.Auto, input, AutoTextFormat.Markdown);
        string json = CompositeWith(ProfileIds.Markdown);

        Assert.Empty(Check(OfficialComposite, json, ("tests/a.html", input), ("tests/a.expected.html", expected.Html!), ("tests/a.expected.txt", expected.Text)));
        Assert.Empty(Check(OfficialComposite, json, ("tests/a.html", input), ("tests/a.expected.rtf", expected.Rtf!)));
        Assert.Contains("expected", Assert.Single(Check(OfficialComposite, json, ("tests/a.html", input), ("tests/a.expected.txt", "wrong"))));
        Assert.Contains("no tests/a.expected.html or tests/a.expected.rtf or tests/a.expected.txt", Assert.Single(Check(OfficialComposite, json, ("tests/a.html", input))));
    }

    [Fact]
    public void A_composites_tests_need_every_part_bundled()
    {
        string json = CompositeWith("marflow.other");
        Assert.Empty(Check(OfficialComposite, json));
        Assert.Contains("marflow.other: not bundled", Assert.Single(Check(OfficialComposite, json, ("tests/a.html", "<p>x</p>"), ("tests/a.expected.txt", "x"))));
    }

    [Fact]
    public void A_custom_copy_changes_profile_json_in_place()
    {
        // basedOn replaced where it is, fallback added after the last value and before the closing comment.
        string json = """
            {
              "id": "marflow.x", // the id
              "basedOn": { "id": "marflow.old", "version": "0.1.0" },
              "output": { "slot": "text" }
              // trailing note
            }
            """;
        var copy = new ProfilePackage(new Dictionary<string, byte[]>
        {
            [ProfilePackage.ProfileFile] = Encoding.UTF8.GetBytes(json),
            [ProfilePackage.ManifestFile] = [1],
            [ProfilePackage.SignatureFile] = [2],
        }).AsCustomCopy("my.x", new ProfileBasis("marflow.x", new SemVersion(1, 2, 3)), "marflow.plaintext");

        Assert.Equal([ProfilePackage.ProfileFile], copy.Files.Keys);
        Assert.Equal("""
            {
              "id": "my.x", // the id
              "basedOn": { "id": "marflow.x", "version": "1.2.3" },
              "output": { "slot": "text" },
              "fallback": "marflow.plaintext"
              // trailing note
            }
            """.ReplaceLineEndings("\n"), Encoding.UTF8.GetString(copy.Files[ProfilePackage.ProfileFile]).ReplaceLineEndings("\n"));
    }
}
