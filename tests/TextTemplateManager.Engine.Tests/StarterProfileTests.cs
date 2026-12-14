using System.Text;
using TextTemplateManager.Engine.Profiles;
using Xunit;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The starter profile Settings exports: a custom profile that imports as it is, passes its own test, and
/// shows every key the rules engine has.</summary>
public class StarterProfileTests
{
    private static readonly ProfilePackage Starter = StarterProfile.Package();

    [Fact]
    public void It_loads_as_a_custom_profile_on_the_app_that_exports_it()
    {
        var result = Starter.LoadCustom(new SemVersion(2, 10, 0));
        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(StarterProfile.Id, result.Profile!.Id);
        Assert.Equal(ProfileKind.Single, result.Profile.Kind);
        Assert.Equal(OutputEngine.Rules, result.Profile.Output!.Engine);
    }

    [Fact]
    public void Its_test_passes()
    {
        Assert.Equal(1, Starter.TestCount);
        Assert.Empty(Starter.RunTests(Starter.LoadCustom().Profile!, ProfileSet.Bundled));
    }

    [Fact]
    public void It_uses_every_block_inline_and_escape_key()
    {
        var output = Starter.LoadCustom().Profile!.Output!;
        Assert.Equal(ProfileLoader.BlockPlaceholders.Keys.Except(ProfileLoader.HtmlEngineOnlyKeys).Order(), output.Blocks.Keys.Order());
        Assert.Equal(ProfileLoader.InlinePlaceholders.Keys.Order(), output.Inline.Keys.Order());
        var escapes = output.Escapes!;
        Assert.All(new[] { escapes.Remove.Count, escapes.Text.Count, escapes.Url.Count, escapes.Code.Count, escapes.Codepoints.Count }, n => Assert.True(n > 0));
        Assert.Contains(escapes.Text, r => r.AtLineStart);

        string json = Encoding.UTF8.GetString(Starter.Files[ProfilePackage.ProfileFile]);
        foreach (var key in ProfileLoader.EscapeFields.Concat(ProfileLoader.HtmlEngineOnlyKeys).Concat(["blankLines", "header", "footer", "textColors", "targets", "description", "$schema"]))
            Assert.Contains($"\"{key}\"", json);
    }

    [Fact]
    public void It_survives_export_and_import()
    {
        using var file = new MemoryStream();
        Starter.WriteZip(file);
        file.Position = 0;
        Assert.True(ProfilePackage.ReadZip(file).SameContent(Starter));
    }
}
