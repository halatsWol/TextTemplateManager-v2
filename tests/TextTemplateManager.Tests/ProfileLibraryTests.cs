using System.Text;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Services.Pasting;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>The profiles installed on this PC as the app loads them: the bundled official ones copied in at start,
/// the custom ones next to them, and both stores' broken profiles with the reason.</summary>
public sealed class ProfileLibraryTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ttm-tests", "library-" + Guid.NewGuid().ToString("N"));
    private readonly ProfileLibrary library;

    public ProfileLibraryTests() => library = new(Path.Combine(root, "Official"), Path.Combine(root, "Custom"), null);

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private const string Notes = """
        { "formatVersion": 1, "minAppVersion": "2.9.0", "id": "my.notes", "kind": "single", "name": "Notes", "version": "1.0.0",
          "fallback": "marflow.markdown", "output": { "slot": "text", "engine": "builtin:plaintext" } }
        """;

    [Fact]
    public void Loading_at_start_installs_the_bundled_ones_and_takes_the_custom_ones_too()
    {
        var package = new ProfilePackage(new Dictionary<string, byte[]> { [ProfilePackage.ProfileFile] = Encoding.UTF8.GetBytes(Notes) });
        Assert.True(library.Custom.Install(package).Success);
        Directory.CreateDirectory(Path.Combine(root, "Custom", "my.broken"));
        File.WriteAllText(Path.Combine(root, "Custom", "my.broken", "profile.json"), "{");

        var set = library.Load(installBundled: true);
        Assert.True(set.Contains(ProfileIds.HtmlAtlassian));
        Assert.True(set.IsCustom("my.notes"));
        Assert.Equal("my.broken", Assert.Single(library.BrokenCustom).Id);
        Assert.Empty(library.BrokenOfficial);
        Assert.Equal(Path.Combine(root, "Custom"), library.CustomDirectory);

        Assert.True(library.Custom.Remove("my.notes"));
        Assert.False(library.Load().Contains("my.notes"));
    }

    [Theory]
    [InlineData(null, CustomProfilesMode.Allowed)]
    [InlineData(0, CustomProfilesMode.Off)]
    [InlineData(1, CustomProfilesMode.KeepInstalled)]
    [InlineData(2, CustomProfilesMode.Allowed)]
    [InlineData(7, CustomProfilesMode.Allowed)]
    public void The_custom_profile_policy_reads_its_value(int? value, CustomProfilesMode mode)
    {
        var policy = ProfilePolicy.FromValues(value);
        Assert.Equal(mode, policy.Custom);
        Assert.Equal(mode != CustomProfilesMode.Allowed, policy.SetByOrganization);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void The_download_policy_reads_its_value(int? value, bool downloads)
    {
        var policy = ProfilePolicy.FromValues(null, value);
        Assert.Equal(downloads, policy.Downloads);
        Assert.Equal(!downloads, policy.SetByOrganization);
    }

    [Fact]
    public void The_policy_is_read_again_at_every_load()
    {
        var policy = ProfilePolicy.Default;
        var governed = new ProfileLibrary(Path.Combine(root, "Official"), Path.Combine(root, "Custom"), null, readPolicy: () => policy);
        var package = new ProfilePackage(new Dictionary<string, byte[]> { [ProfilePackage.ProfileFile] = Encoding.UTF8.GetBytes(Notes) });
        Assert.True(governed.Custom.Install(package).Success);
        Directory.CreateDirectory(Path.Combine(root, "Custom", "my.broken"));
        File.WriteAllText(Path.Combine(root, "Custom", "my.broken", "profile.json"), "{");
        Assert.True(governed.Load().IsCustom("my.notes"));
        Assert.True(governed.Importer.AllowsCustom);

        policy = ProfilePolicy.FromValues(1);
        Assert.True(governed.Load().IsCustom("my.notes"));
        Assert.False(governed.Importer.AllowsCustom);

        // Off: still on disk, but neither pasted with nor listed as broken.
        policy = ProfilePolicy.FromValues(0);
        var set = governed.Load(installBundled: true);
        Assert.False(set.Contains("my.notes"));
        Assert.True(set.Contains(ProfileIds.HtmlAtlassian));
        Assert.Empty(governed.BrokenCustom);
        Assert.NotNull(governed.Custom.Load("my.notes"));

        policy = ProfilePolicy.Default;
        Assert.True(governed.Load().IsCustom("my.notes"));
    }
}
