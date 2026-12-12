using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The official profiles on disk: installed and checked on every load, the version before kept, bundled ones
/// copied in and repaired, and an install cut off by a crash finished.</summary>
public sealed class OfficialProfileStoreTests : IDisposable
{
    private const string Id = ProfileIds.HtmlAtlassian;
    private static readonly TestSigner Main = new("main"), Backup = new("backup", mayRevokeKeys: true);
    private static readonly ProfileTrust Trust = new([Main.Key, Backup.Key]);

    private readonly string root = Path.Combine(Path.GetTempPath(), "ttm-profiles-" + Guid.NewGuid().ToString("N"));
    private readonly OfficialProfileStore store;

    public OfficialProfileStoreTests() => store = new(root, Trust);

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private static ProfilePackage Version(string version, string id = Id) => Main.Package(
        Edit(OfficialProfiles.BundledJson(Id), j => { j["version"] = version; j["id"] = id; }), ("tests/one.html", "<p>x</p>"));

    private string Folder(string name, string id = Id) => Path.Combine(root, id, name);

    private static void Break(string folder) => File.AppendAllText(Path.Combine(folder, "profile.json"), " ");

    private string? Installed() => store.Load(Id)?.Profile?.Version.ToString();

    private string? Previous() => Directory.Exists(Folder("previous"))
        ? ProfilePackage.Read(Folder("previous")).LoadOfficial(Trust).Profile?.Version.ToString() : null;

    [Fact]
    public void An_empty_store_has_nothing()
    {
        Assert.Null(store.Load(Id));
        Assert.Empty(store.LoadAll().Profiles);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void An_install_keeps_one_version_before_it()
    {
        Assert.True(store.Install(Version("1.0.0")).Success);
        Assert.Equal(("1.0.0", null), (Installed(), Previous()));

        store.Install(Version("1.1.0"));
        store.Install(Version("1.2.0"));
        Assert.Equal(("1.2.0", "1.1.0"), (Installed(), Previous()));

        store.Install(Version("1.2.0"));   // again: the version before stays
        Assert.Equal(("1.2.0", "1.1.0"), (Installed(), Previous()));
        Assert.Equal(["current", "previous"], Directory.GetDirectories(Path.Combine(root, Id)).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void A_refused_package_changes_nothing()
    {
        store.Install(Version("1.0.0"));
        var changed = new Dictionary<string, byte[]>(Version("1.1.0").Files) { ["readme.md"] = [1] };
        Assert.False(store.Install(new ProfilePackage(changed)).Success);
        Assert.Equal(("1.0.0", null), (Installed(), Previous()));
    }

    [Fact]
    public void A_revoked_version_isnt_installed_but_an_installed_one_stays()
    {
        store.Install(Version("1.0.0"));
        var revoking = new OfficialProfileStore(root, Trust.Revoke("backup", [],
            [new(Id, new SemVersion(1, 0, 0)), new(Id, new SemVersion(1, 1, 0))]));

        Assert.Equal(ProfileErrorCode.RevokedVersion, Assert.Single(revoking.Install(Version("1.1.0")).Errors).Code);
        Assert.Equal("1.0.0", revoking.Load(Id)!.Profile!.Version.ToString());
    }

    [Fact]
    public void A_changed_file_or_a_revoked_key_fails_the_next_load()
    {
        store.Install(Version("1.0.0"));
        Assert.Equal(ProfileErrorCode.RevokedKey,
            Assert.Single(new OfficialProfileStore(root, Trust.Revoke("backup", ["main"], [])).Load(Id)!.Errors).Code);

        Break(Folder("current"));
        var all = store.LoadAll();
        Assert.Empty(all.Profiles);
        Assert.Equal((Id, ProfileErrorCode.FileMismatch), (Assert.Single(all.Broken).Id, all.Broken[0].Errors[0].Code));
    }

    [Fact]
    public void A_profile_in_another_ones_folder_is_broken()
    {
        store.Install(Version("1.0.0"));
        Directory.Move(Path.Combine(root, Id), Path.Combine(root, "marflow.other"));
        Assert.Equal(("marflow.other", ProfileErrorCode.InvalidId), (store.Load("marflow.other")!.Id, store.Load("marflow.other")!.Errors[0].Code));
    }

    [Fact]
    public void Bundled_profiles_are_copied_in_and_updated_but_never_downgraded()
    {
        Assert.Empty(store.InstallBundled([Version("1.0.0")]));
        Assert.Equal("1.0.0", Installed());
        store.InstallBundled([Version("1.1.0")]);
        Assert.Equal(("1.1.0", "1.0.0"), (Installed(), Previous()));
        store.InstallBundled([Version("1.0.0")]);
        Assert.Equal(("1.1.0", "1.0.0"), (Installed(), Previous()));
    }

    [Fact]
    public void A_broken_installed_profile_is_replaced_by_the_bundled_one_and_not_kept()
    {
        store.Install(Version("1.0.0"));
        store.Install(Version("1.1.0"));
        Break(Folder("current"));

        Assert.Empty(store.InstallBundled([Version("1.1.0")]));
        Assert.Equal(("1.1.0", "1.0.0"), (Installed(), Previous()));
    }

    [Fact]
    public void A_refused_bundled_package_is_reported_and_the_others_still_install()
    {
        var unsigned = new ProfilePackage(new Dictionary<string, byte[]> { ["profile.json"] = [1] });
        Assert.Equal(ProfileErrorCode.NotSigned, Assert.Single(store.InstallBundled([unsigned, Version("1.0.0")])).Errors[0].Code);
        Assert.Equal("1.0.0", Installed());
    }

    [Fact]
    public void Going_back_swaps_the_two_versions_and_can_be_undone()
    {
        store.Install(Version("1.0.0"));
        Assert.Null(store.PreviousVersion(Id));
        Assert.False(store.SwapPrevious(Id).Success);

        store.Install(Version("1.1.0"));
        Assert.Equal("1.0.0", store.PreviousVersion(Id)!.Version.ToString());
        Assert.Equal("1.0.0", store.SwapPrevious(Id).Profile!.Version.ToString());
        Assert.Equal(("1.0.0", "1.1.0"), (Installed(), Previous()));
        store.SwapPrevious(Id);
        Assert.Equal(("1.1.0", "1.0.0"), (Installed(), Previous()));
        Assert.Equal(["current", "previous"], Directory.GetDirectories(Path.Combine(root, Id)).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Going_back_to_a_broken_or_revoked_version_changes_nothing()
    {
        store.Install(Version("1.0.0"));
        store.Install(Version("1.1.0"));
        var revoked = new OfficialProfileStore(root, Trust.Revoke("main", [], [new RevokedVersion(Id, new SemVersion(1, 0, 0))]));
        Assert.Equal(ProfileErrorCode.RevokedVersion, Assert.Single(revoked.SwapPrevious(Id).Errors).Code);

        Break(Folder("previous"));
        Assert.Null(store.PreviousVersion(Id));
        Assert.False(store.SwapPrevious(Id).Success);
        Assert.Equal("1.1.0", Installed());
    }

    [Fact]
    public void A_swap_cut_off_after_the_first_rename_ends_on_the_version_asked_for()
    {
        store.Install(Version("1.0.0"));
        store.Install(Version("1.1.0"));
        Directory.Move(Folder("current"), Folder("discarded"));
        Assert.Equal("1.0.0", Installed());
    }

    [Fact]
    public void Remove_takes_both_versions_and_a_bundled_profile_stays_in_the_set()
    {
        store.Install(Version("1.1.0"));
        store.Install(Version("1.2.0"));
        store.Install(Version("1.0.0", "marflow.other"));
        Assert.True(store.Remove(Id));
        Assert.True(store.Remove("marflow.other"));
        Assert.True(store.Remove("marflow.never-installed"));
        Assert.False(Directory.Exists(Path.Combine(root, Id)));

        var set = ProfileSet.From(store.LoadAll());
        Assert.False(set.Contains("marflow.other"));
        Assert.Equal(OfficialProfiles.Package(Id).LoadOfficial(ProfileTrust.App).Profile!.Version, set.All.Single(p => p.Id == Id).Version);
    }

    [Fact]
    public void An_install_cut_off_between_the_renames_is_finished()
    {
        store.Install(Version("1.0.0"));
        store.Install(Version("1.1.0"));
        Directory.Move(Folder("current"), Folder("incoming"));
        Assert.Equal(("1.1.0", "1.0.0"), (Installed(), Previous()));

        // An incomplete new version: the one before comes back.
        Directory.Move(Folder("current"), Folder("incoming"));
        File.Delete(Path.Combine(Folder("incoming"), "manifest.json"));
        Assert.Equal("1.0.0", Installed());
        Assert.True(store.Install(Version("1.2.0")).Success);
        Assert.Equal(("1.2.0", "1.0.0"), (Installed(), Previous()));
    }

    [Fact]
    public void An_installed_core_profile_counts_when_newer_and_loading_else_the_bundled_one()
    {
        string newer = Edit(CoreProfiles.BundledJson(ProfileIds.Markdown), j => { j["version"] = "1.1.0"; j["output"]!["header"] = "new:"; });
        store.Install(Main.Package(newer));
        Assert.StartsWith("new:", ProfileSet.From(store.LoadAll()).Render(ProfileIds.Markdown, "<p>x</p>", AutoTextFormat.Plaintext).Text);

        Break(Folder("current", ProfileIds.Markdown));
        Assert.Equal("1.0.0", ProfileSet.From(store.LoadAll()).Core[ProfileIds.Markdown].Version.ToString());

        store.Install(Main.Package(newer.Replace("1.1.0", "0.9.0")));
        Assert.Equal("1.0.0", ProfileSet.From(store.LoadAll()).Core[ProfileIds.Markdown].Version.ToString());
    }

    [Fact]
    public void The_set_takes_the_stores_profiles_composites_included()
    {
        store.Install(Version("1.4.0"));
        store.Install(Version("1.0.0", "marflow.other"));
        store.Install(Main.Package(Edit(Composite, j => { j["id"] = "marflow.composite.x"; j["name"] = "X"; j["compose"]![2]!["from"] = ProfileIds.Markdown; j["compose"]![2]!.AsObject().Remove("fallback"); })));
        Assert.Equal(3, store.LoadAll().Profiles.Count);

        var set = ProfileSet.From(store.LoadAll());
        Assert.Equal("1.4.0", set.All.Single(p => p.Id == Id).Version.ToString());
        Assert.True(set.Contains("marflow.other"));
        Assert.Equal(("marflow.composite.x", false), set.Resolve("marflow.composite.x", ProfileIds.Auto));
    }

    [Fact]
    public void The_shipped_profiles_install_with_the_keys_the_app_trusts()
    {
        var app = new OfficialProfileStore(root, ProfileTrust.App);
        Assert.Empty(app.InstallBundled(OfficialProfiles.Packages()));
        Assert.Equal(OfficialProfiles.Bundled, app.LoadAll().Profiles.Select(p => p.Id));
        Assert.Empty(app.LoadAll().Broken);
    }

    [Fact]
    public void A_shipped_profile_that_cant_be_installed_is_used_from_the_package()
    {
        File.WriteAllText(root, "");   // a file where the folder should be
        try
        {
            var app = new OfficialProfileStore(root, ProfileTrust.App);
            Assert.Equal(ProfileErrorCode.FileAccess, Assert.Single(Assert.Single(app.InstallBundled(OfficialProfiles.Packages())).Errors).Code);
            Assert.Equal((Id, false), ProfileSet.From(app.LoadAll()).Resolve(Id, ProfileIds.Html));
        }
        finally { File.Delete(root); }
    }
}
