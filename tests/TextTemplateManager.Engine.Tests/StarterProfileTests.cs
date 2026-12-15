using System.Text;
using TextTemplateManager.Engine.Profiles;
using Xunit;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The starter profiles Settings exports, one per kind: custom profiles that import as they are and pass their
/// own test. The Markdown one shows every key the rules engine has.</summary>
public class StarterProfileTests
{
    public static TheoryData<StarterKind> Kinds() => [.. Enum.GetValues<StarterKind>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void It_loads_as_a_custom_profile_on_the_app_that_exports_it(StarterKind kind)
    {
        var result = StarterProfile.Package(kind).LoadCustom(new SemVersion(2, 10, 0));
        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Equal(StarterProfile.Id(kind), result.Profile!.Id);
        Assert.Equal(kind == StarterKind.Composite ? ProfileKind.Composite : ProfileKind.Single, result.Profile.Kind);
    }

    [Theory]
    [InlineData(StarterKind.Plaintext, ProfileSlot.Text, OutputEngine.Rules)]
    [InlineData(StarterKind.Markdown, ProfileSlot.Text, OutputEngine.Rules)]
    [InlineData(StarterKind.Html, ProfileSlot.Html, OutputEngine.Html)]
    [InlineData(StarterKind.Rtf, ProfileSlot.Rtf, OutputEngine.Rules)]
    public void A_single_starter_fills_its_slot_with_its_engine(StarterKind kind, ProfileSlot slot, OutputEngine engine)
    {
        var output = StarterProfile.Package(kind).LoadCustom().Profile!.Output!;
        Assert.Equal(slot, output.Slot);
        Assert.Equal(engine, output.Engine);
    }

    [Fact]
    public void The_composite_starter_fills_every_slot_from_core_profiles()
    {
        var profile = StarterProfile.Package(StarterKind.Composite).LoadCustom().Profile!;
        Assert.Equal([ProfileSlot.Text, ProfileSlot.Html, ProfileSlot.Rtf], profile.Compose.Select(p => p.Slot).Order());
        Assert.Empty(ProfileSet.Bundled.With(profile).MissingParts(profile.Id));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Its_test_passes(StarterKind kind)
    {
        var package = StarterProfile.Package(kind);
        Assert.Equal(1, package.TestCount);
        Assert.Empty(package.RunTests(package.LoadCustom().Profile!, ProfileSet.Bundled));
    }

    [Fact]
    public void The_markdown_starter_uses_every_block_inline_and_escape_key()
    {
        var starter = StarterProfile.Package(StarterKind.Markdown);
        var output = starter.LoadCustom().Profile!.Output!;
        Assert.Equal(ProfileLoader.BlockPlaceholders.Keys.Except(ProfileLoader.HtmlEngineOnlyKeys).Order(), output.Blocks.Keys.Order());
        Assert.Equal(ProfileLoader.InlinePlaceholders.Keys.Order(), output.Inline.Keys.Order());
        var escapes = output.Escapes!;
        Assert.All(new[] { escapes.Remove.Count, escapes.Text.Count, escapes.Url.Count, escapes.Code.Count, escapes.Codepoints.Count }, n => Assert.True(n > 0));
        Assert.Contains(escapes.Text, r => r.AtLineStart);

        string json = Encoding.UTF8.GetString(starter.Files[ProfilePackage.ProfileFile]);
        foreach (var key in ProfileLoader.EscapeFields.Concat(ProfileLoader.HtmlEngineOnlyKeys).Concat(["blankLines", "header", "footer", "textColors", "targets", "description", "$schema"]))
            Assert.Contains($"\"{key}\"", json);
    }

    [Fact]
    public void The_html_starter_uses_the_keys_only_the_html_engine_has()
    {
        var output = StarterProfile.Package(StarterKind.Html).LoadCustom().Profile!.Output!;
        Assert.All(ProfileLoader.HtmlEngineOnlyKeys, key => Assert.Contains(key, output.Blocks.Keys));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void It_survives_export_and_import(StarterKind kind)
    {
        var starter = StarterProfile.Package(kind);
        using var file = new MemoryStream();
        starter.WriteZip(file);
        file.Position = 0;
        Assert.True(ProfilePackage.ReadZip(file).SameContent(starter));
    }
}
