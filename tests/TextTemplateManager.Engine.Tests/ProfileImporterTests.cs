using System.IO.Compression;
using System.Text;
using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>Custom profiles on disk and the one way in for every profile: a .ttmprofile, sent to the official or the
/// custom store by its signature, checked before anything is written, and what its version means against the
/// installed one.</summary>
public sealed class ProfileImporterTests : IDisposable
{
    private static readonly TestSigner Main = new("main"), Stranger = new("stranger");
    private static readonly ProfileTrust Trust = new([Main.Key]);

    private readonly string root = Path.Combine(Path.GetTempPath(), "ttm-import-" + Guid.NewGuid().ToString("N"));
    private readonly OfficialProfileStore official;
    private readonly CustomProfileStore custom;
    private readonly ProfileImporter importer;

    public ProfileImporterTests()
    {
        official = new(Path.Combine(root, "Official"), Trust);
        custom = new(Path.Combine(root, "Custom"));
        importer = new(official, custom, Trust);
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private ProfileSet Installed => ProfileSet.From(official.LoadAll(), custom.LoadAll());

    private static ProfilePackage Custom(string json, params (string Path, string Content)[] more) =>
        new(more.Prepend((ProfilePackage.ProfileFile, json)).ToDictionary(f => f.Item1, f => Encoding.UTF8.GetBytes(f.Item2)));

    private static string XurrentAt(string version) => Edit(Xurrent, j => j["version"] = version);

    private static MemoryStream Zip(ProfilePackage package)
    {
        var stream = new MemoryStream();
        package.WriteZip(stream);
        stream.Position = 0;
        return stream;
    }

    private ImportPlan Check(ProfilePackage package) => importer.Check(Zip(package), Installed);

    private ProfileLoadResult Import(ProfilePackage package, string? newId = null) => importer.Apply(Check(package), Installed, newId);

    private static ProfileErrorCode Refusal(ImportPlan plan) => Assert.Single(plan.Result.Errors).Code;

    [Fact]
    public void A_ttmprofile_is_a_zip_of_the_package_files()
    {
        var package = Custom(Xurrent, ("readme.md", "# Hi"), ("tests/a.html", "<p>x</p>"));
        var back = ProfilePackage.ReadZip(Zip(package));
        Assert.True(back.SameContent(package));
        Assert.False(back.SameContent(Custom(Xurrent)));
    }

    [Theory]
    [InlineData("../evil.json")]
    [InlineData("/abs.json")]
    [InlineData("a\\b.json")]
    [InlineData("tests/.hidden")]
    public void A_ttmprofile_with_an_unsafe_path_is_refused(string path)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var w = new StreamWriter(zip.CreateEntry(ProfilePackage.ProfileFile).Open())) w.Write(Xurrent);
            using (var w = new StreamWriter(zip.CreateEntry(path).Open())) w.Write("x");
        }
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() => ProfilePackage.ReadZip(stream));
        stream.Position = 0;
        Assert.Equal(ProfileErrorCode.InvalidPackage, Refusal(importer.Check(stream, Installed)));
    }

    [Fact]
    public void A_file_that_is_no_zip_or_far_too_large_is_refused()
    {
        Assert.Equal(ProfileErrorCode.InvalidPackage, Refusal(importer.Check(new MemoryStream(Encoding.UTF8.GetBytes(Xurrent)), Installed)));
        var huge = Custom(Xurrent, ("big.txt", new string(' ', 4 * 1024 * 1024 + 1)));
        Assert.Contains("too large", Assert.Single(importer.Check(Zip(huge), Installed).Result.Errors).Detail);
    }

    [Fact]
    public void A_custom_profile_imports_into_the_custom_store()
    {
        var plan = Check(Custom(Xurrent));
        Assert.Equal((true, false, ImportAction.Install), (plan.Success, plan.Official, plan.Action));
        Assert.True(importer.Apply(plan, Installed).Success);

        Assert.Equal("my.xurrent", Assert.Single(custom.LoadAll().Profiles).Id);
        Assert.Empty(official.LoadAll().Profiles);
        Assert.True(Installed.IsCustom("my.xurrent"));
        Assert.False(Installed.IsCustom(ProfileIds.HtmlAtlassian));
    }

    [Fact]
    public void The_version_decides_between_update_skip_conflict_and_downgrade()
    {
        Assert.True(Import(Custom(XurrentAt("1.2.0"))).Success);

        Assert.Equal(ImportAction.Skip, Check(Custom(XurrentAt("1.2.0"))).Action);
        Assert.Equal(ImportAction.Conflict, Check(Custom(XurrentAt("1.2.0"), ("readme.md", "# changed"))).Action);
        Assert.Equal(ImportAction.Update, Check(Custom(XurrentAt("1.3.0"))).Action);
        var older = Check(Custom(XurrentAt("1.0.0")));
        Assert.Equal((ImportAction.Downgrade, "1.2.0"), (older.Action, older.Installed!.Version.ToString()));

        Assert.True(importer.Apply(older, Installed).Success);
        Assert.Equal("1.0.0", custom.Load("my.xurrent")!.Profile!.Version.ToString());
    }

    [Fact]
    public void A_conflict_can_import_as_a_copy_that_keeps_the_files_text()
    {
        string commented = "// mine\n" + XurrentAt("1.0.0").Replace("\"name\"", "/* keep */ \"name\"");
        Assert.True(Import(Custom(XurrentAt("1.0.0"))).Success);
        var plan = Check(Custom(commented));
        Assert.Equal(ImportAction.Conflict, plan.Action);

        Assert.True(importer.Apply(plan, Installed, "my.xurrent-2").Success);
        string copy = File.ReadAllText(Path.Combine(root, "Custom", "my.xurrent-2", "profile.json"));
        Assert.Equal(commented.Replace("\"my.xurrent\"", "\"my.xurrent-2\""), copy);
        Assert.Equal("1.0.0", custom.Load("my.xurrent")!.Profile!.Version.ToString());

        Assert.Equal(ProfileErrorCode.IdTaken, Assert.Single(importer.Apply(plan, Installed, "my.xurrent-2").Errors).Code);
        Assert.Equal(ProfileErrorCode.IdTaken, Assert.Single(importer.Apply(plan, Installed, ProfileIds.Html).Errors).Code);
        Assert.Equal(ProfileErrorCode.InvalidId, Assert.Single(importer.Apply(plan, Installed, "my.composite.x").Errors).Code);
        Assert.Equal(ProfileErrorCode.ReservedId, Assert.Single(importer.Apply(plan, Installed, "marflow.mine").Errors).Code);
    }

    [Fact]
    public void A_custom_profile_can_never_take_a_marflow_id()
    {
        Assert.Equal(ProfileErrorCode.ReservedId, Refusal(Check(Custom(Edit(Xurrent, j => j["id"] = "marflow.xurrent")))));
        Assert.Empty(custom.LoadAll().Profiles);
    }

    [Fact]
    public void A_signed_profile_imports_as_official_or_not_at_all()
    {
        var signed = Main.Package(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian));
        var plan = Check(signed);
        Assert.Equal((true, true), (plan.Success, plan.Official));
        Assert.True(importer.Apply(plan, Installed).Success);
        Assert.Equal(ProfileIds.HtmlAtlassian, Assert.Single(official.LoadAll().Profiles).Id);
        Assert.Equal(ImportAction.Skip, Check(signed).Action);

        // A broken or foreign signature never makes it a custom profile.
        Assert.Equal(ProfileErrorCode.UntrustedKey, Refusal(Check(Stranger.Package(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian)))));
        var renamed = Custom(Edit(Xurrent, j => j["id"] = "my.copy"), ("signature.json", Encoding.UTF8.GetString(signed.Files["signature.json"])));
        Assert.Equal(ProfileErrorCode.NotSigned, Refusal(Check(renamed)));
        Assert.Empty(custom.LoadAll().Profiles);
    }

    [Fact]
    public void Duplicate_as_custom_drops_the_signature_and_records_the_original()
    {
        string json = "// mine\n" + OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian);
        var signed = Main.Package(json, ("tests/a.html", "<p>x</p>"), ("tests/a.expected.html", "<p>x</p>"));
        var result = importer.Duplicate(signed, "my.atlassian", Installed);
        Assert.True(result.Success, string.Join("; ", result.Errors));

        var copy = custom.Package("my.atlassian")!;
        Assert.Equal(["profile.json", "tests/a.expected.html", "tests/a.html"], copy.Files.Keys.Order(StringComparer.Ordinal));
        Assert.StartsWith("// mine\n", Encoding.UTF8.GetString(copy.Files["profile.json"]));
        var profile = custom.Load("my.atlassian")!.Profile!;
        Assert.Equal(new ProfileBasis(ProfileIds.HtmlAtlassian, new SemVersion(1, 0, 0)), profile.BasedOn);
        Assert.Equal(ProfileIds.Html, profile.Fallback);
        Assert.Empty(copy.RunTests(profile, Installed));
        Assert.Empty(official.LoadAll().Profiles);
    }

    [Fact]
    public void A_core_profiles_copy_falls_back_to_the_original()
    {
        var result = importer.Duplicate(Main.Package(CoreProfiles.BundledJson(ProfileIds.Markdown)), "my.markdown", Installed);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(ProfileIds.Markdown, result.Profile!.Fallback);
        Assert.Equal(ProfileIds.Markdown, result.Profile.BasedOn!.Id);
    }

    [Theory]
    [InlineData("my.taken", ProfileErrorCode.IdTaken)]
    [InlineData("marflow.html", ProfileErrorCode.IdTaken)]
    [InlineData("marflow.mine", ProfileErrorCode.ReservedId)]
    [InlineData("my.composite.mine", ProfileErrorCode.InvalidId)]
    [InlineData("My.Mine", ProfileErrorCode.InvalidId)]
    public void Duplicate_refuses_a_taken_reserved_or_wrong_id(string id, ProfileErrorCode code)
    {
        Assert.True(Import(Custom(Edit(Xurrent, j => j["id"] = "my.taken"))).Success);
        var result = importer.Duplicate(Main.Package(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian)), id, Installed);
        Assert.Equal(code, Assert.Single(result.Errors).Code);
        Assert.Equal(["my.taken"], custom.LoadAll().Profiles.Select(p => p.Id));
    }

    [Fact]
    public void Only_a_signed_profile_is_duplicated()
    {
        var result = importer.Duplicate(Custom(Xurrent), "my.copy", Installed);
        Assert.Equal(ProfileErrorCode.NotSigned, Assert.Single(result.Errors).Code);
        Assert.Empty(custom.LoadAll().Profiles);
    }

    [Fact]
    public void Without_new_custom_profiles_only_signed_ones_come_in()
    {
        var plan = Check(Custom(Xurrent));
        var blocked = new ProfileImporter(official, custom, Trust, newCustom: false);
        Assert.False(blocked.AllowsCustom);

        Assert.Equal(ProfileErrorCode.BlockedByPolicy, Refusal(blocked.Check(Zip(Custom(Xurrent)), Installed)));
        // A plan checked before the policy changed isn't installed either.
        Assert.Equal(ProfileErrorCode.BlockedByPolicy, Assert.Single(blocked.Apply(plan, Installed).Errors).Code);
        var signed = Main.Package(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian));
        Assert.Equal(ProfileErrorCode.BlockedByPolicy, Assert.Single(blocked.Duplicate(signed, "my.atlassian", Installed).Errors).Code);
        Assert.Empty(custom.LoadAll().Profiles);

        var officialPlan = blocked.Check(Zip(signed), Installed);
        Assert.True(blocked.Apply(officialPlan, Installed).Success);
        Assert.Equal(ProfileIds.HtmlAtlassian, Assert.Single(official.LoadAll().Profiles).Id);
    }

    [Fact]
    public void A_revoked_official_version_is_refused()
    {
        var revoked = new ProfileImporter(official, custom, Trust.Revoke("main", [], [new RevokedVersion(ProfileIds.HtmlAtlassian, new SemVersion(1, 0, 0))]));
        var plan = revoked.Check(Zip(Main.Package(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian))), Installed);
        Assert.Equal(ProfileErrorCode.RevokedVersion, Refusal(plan));
    }

    [Fact]
    public void A_composites_installed_parts_must_fill_their_slot_also_when_the_part_comes_later()
    {
        string htmlXurrent = Edit(Xurrent, j => { Output(j)["slot"] = "html"; Output(j)["engine"] = "html"; Output(j).Remove("escapes"); Output(j).Remove("blankLines"); });
        Assert.True(Import(Custom(htmlXurrent)).Success);
        var plan = Check(Custom(Composite));
        Assert.Equal(ProfileErrorCode.SlotMismatch, Refusal(plan));
        Assert.Equal("compose[2].from", plan.Result.Errors[0].Path);

        Assert.True(custom.Remove("my.xurrent"));
        Assert.True(Import(Custom(Composite)).Success);
        var later = Check(Custom(htmlXurrent));
        Assert.Equal((ProfileErrorCode.SlotMismatch, "my.composite.auto-xurrent"), (Refusal(later), later.Result.Errors[0].Detail));
        Assert.True(Import(Custom(Xurrent)).Success);
    }

    [Fact]
    public void The_custom_store_lists_broken_profiles_with_the_reason_and_ignores_its_own_folders()
    {
        Assert.True(Import(Custom(Xurrent)).Success);
        Directory.CreateDirectory(Path.Combine(root, "Custom", "my.broken"));
        File.WriteAllText(Path.Combine(root, "Custom", "my.broken", "profile.json"), "{");
        Directory.CreateDirectory(Path.Combine(root, "Custom", "my.other"));
        File.WriteAllText(Path.Combine(root, "Custom", "my.other", "profile.json"), Xurrent);
        Directory.CreateDirectory(Path.Combine(root, "Custom", "my.xurrent~incoming"));

        var all = custom.LoadAll();
        Assert.Equal("my.xurrent", Assert.Single(all.Profiles).Id);
        Assert.Equal([("my.broken", ProfileErrorCode.InvalidJson), ("my.other", ProfileErrorCode.InvalidId)],
            all.Broken.Select(b => (b.Id!, b.Errors[0].Code)));
    }

    [Fact]
    public void A_custom_install_cut_off_by_a_crash_is_finished_on_the_next_load()
    {
        Assert.True(Import(Custom(XurrentAt("1.0.0"))).Success);
        string folder = Path.Combine(root, "Custom", "my.xurrent");
        Directory.Move(folder, folder + "~discarded");
        Assert.Equal("1.0.0", custom.Load("my.xurrent")!.Profile!.Version.ToString());

        Directory.Move(folder, folder + "~discarded");
        Directory.CreateDirectory(folder + "~incoming");
        File.WriteAllText(Path.Combine(folder + "~incoming", "profile.json"), XurrentAt("2.0.0"));
        Assert.Equal("2.0.0", custom.Load("my.xurrent")!.Profile!.Version.ToString());
    }

    [Fact]
    public void Any_installed_profile_exports_as_it_is_and_imports_on_another_pc_the_same()
    {
        Assert.True(Import(Custom(Xurrent, ("readme.md", "# Hi"))).Success);
        Assert.True(Import(Main.Package(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian))).Success);

        var other = new ProfileImporterTests();
        try
        {
            foreach (var package in new[] { custom.Package("my.xurrent")!, official.Package(ProfileIds.HtmlAtlassian)! })
                Assert.True(other.Import(ProfilePackage.ReadZip(Zip(package))).Success);
            Assert.True(other.Installed.IsCustom("my.xurrent"));
            Assert.Equal(ProfileIds.HtmlAtlassian, Assert.Single(other.official.LoadAll().Profiles).Id);
        }
        finally { other.Dispose(); }
    }

    [Fact]
    public void A_set_never_takes_a_custom_profile_with_a_marflow_id()
    {
        var sneaky = ProfileLoader.Parse(Edit(Xurrent, j => j["id"] = "marflow.sneaky")).Profile!;
        var set = new ProfileSet(CoreProfiles.Bundled, [], [sneaky]);
        Assert.False(set.Contains("marflow.sneaky"));
        Assert.False(set.IsCustom("marflow.sneaky"));
    }
}
