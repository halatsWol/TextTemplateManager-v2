using System.Text.Json.Nodes;
using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The profiles a paste can use, what pastes when one is missing, and the one output the browser connector
/// gets.</summary>
public class ProfileSetTests
{
    private const string Html = "<p>Intro <strong>bold</strong></p><ul><li>one</li></ul>";

    private static readonly ProfileSet CoreOnly = new(CoreProfiles.Bundled, []);

    [Fact]
    public void The_bundled_set_has_the_core_profiles_auto_and_the_bundled_official_ones()
    {
        Assert.All(ProfileIds.Core.Append(ProfileIds.Auto).Append(ProfileIds.HtmlAtlassian), id => Assert.True(ProfileSet.Bundled.Contains(id), id));
        Assert.Equal([.. ProfileIds.Core, ProfileIds.HtmlAtlassian], ProfileSet.Bundled.All.Select(p => p.Id));
        Assert.False(ProfileSet.Bundled.Contains("my.xurrent"));
    }

    [Theory]
    [InlineData(ProfileIds.Markdown, null, ProfileIds.Markdown, false)]
    [InlineData(ProfileIds.Auto, null, ProfileIds.Auto, false)]
    [InlineData(ProfileIds.HtmlAtlassian, ProfileIds.Html, ProfileIds.Html, true)]
    [InlineData("my.xurrent", ProfileIds.Markdown, ProfileIds.Markdown, true)]
    [InlineData("my.xurrent", "my.gone", ProfileIds.Auto, true)]
    [InlineData("my.xurrent", null, ProfileIds.Auto, true)]
    public void A_missing_profile_pastes_its_fallback_else_auto(string profile, string? fallback, string used, bool missing) =>
        Assert.Equal((used, missing), CoreOnly.Resolve(profile, fallback));

    [Fact]
    public void Rendering_goes_to_the_profile_or_auto()
    {
        var renderer = ProfileRenderer.Default;
        Assert.Equal(renderer.RenderAuto(Html, AutoTextFormat.Markdown), ProfileSet.Bundled.Render(ProfileIds.Auto, Html, AutoTextFormat.Markdown));
        Assert.Equal(renderer.Render(CoreProfiles.Bundled[ProfileIds.Markdown], Html), ProfileSet.Bundled.Render(ProfileIds.Markdown, Html, AutoTextFormat.Plaintext));
        Assert.Equal("text/html", ProfileSet.Bundled.Render(ProfileIds.HtmlAtlassian, Html, AutoTextFormat.Plaintext).ContentType);
        Assert.Throws<ArgumentException>(() => CoreOnly.Render(ProfileIds.HtmlAtlassian, Html, AutoTextFormat.Plaintext));
    }

    [Fact]
    public void The_connector_gets_the_primary_output_and_the_text_for_rtf()
    {
        var set = ProfileSet.Bundled;
        string text = set.Render(ProfileIds.Plaintext, Html, AutoTextFormat.Plaintext).Text;

        Assert.Equal((text, "text/plain"), set.Render(ProfileIds.Rtf, Html, AutoTextFormat.Plaintext).ForConnector);
        Assert.Equal((text, "text/plain"), set.Render(ProfileIds.Plaintext, Html, AutoTextFormat.Plaintext).ForConnector);
        var html = set.Render(ProfileIds.Html, Html, AutoTextFormat.Plaintext);
        Assert.Equal((html.Html!, "text/html"), html.ForConnector);
        var auto = set.Render(ProfileIds.Auto, Html, AutoTextFormat.Markdown);
        Assert.Equal((auto.Html!, "text/html"), auto.ForConnector);
        Assert.Equal("text/markdown", set.Render(ProfileIds.Markdown, Html, AutoTextFormat.Plaintext).ForConnector.ContentType);
    }

    private const string CompositeId = "my.composite.auto-xurrent", XurrentId = "my.xurrent";

    private static PasteProfile Load(string json)
    {
        var result = ProfileLoader.Parse(json);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return result.Profile!;
    }

    private static string Text(ProfileSet set, string id, AutoTextFormat format = AutoTextFormat.Plaintext) => set.Render(id, Html, format).Text;

    [Fact]
    public void A_composite_fills_each_slot_from_its_part()
    {
        var set = CoreOnly.With(Load(Xurrent)).With(Load(Composite));
        var output = set.Render(CompositeId, Html, AutoTextFormat.Plaintext);

        Assert.Equal((CompositeId, false), set.Resolve(CompositeId, ProfileIds.Auto));
        Assert.Empty(set.MissingParts(CompositeId));
        Assert.Equal(Text(set, XurrentId), output.Text);
        Assert.Equal(set.Render(ProfileIds.Html, Html, AutoTextFormat.Plaintext).Html, output.Html);
        Assert.Equal(set.Render(ProfileIds.Rtf, Html, AutoTextFormat.Plaintext).Rtf, output.Rtf);
        Assert.Equal((output.Html!, "text/html"), output.ForConnector);
        Assert.Contains(CompositeId, set.All.Select(p => p.Id));
    }

    [Fact]
    public void A_missing_part_pastes_its_fallback_else_what_auto_puts_in_that_slot()
    {
        var set = CoreOnly.With(Load(Composite));
        Assert.Equal(XurrentId, Assert.Single(set.MissingParts(CompositeId)).From);
        Assert.Equal(Text(set, ProfileIds.Markdown), Text(set, CompositeId));

        var noFallback = CoreOnly.With(Load(Edit(Composite, j => j["compose"]![2]!.AsObject().Remove("fallback"))));
        Assert.Equal(Text(set, ProfileIds.Plaintext), Text(noFallback, CompositeId));
        Assert.Equal(Text(set, ProfileIds.Markdown), Text(noFallback, CompositeId, AutoTextFormat.Markdown));
        Assert.NotEqual(Text(set, ProfileIds.Plaintext), Text(set, ProfileIds.Markdown));
    }

    [Fact]
    public void A_part_that_fills_another_slot_counts_as_missing()
    {
        var htmlXurrent = Load(Edit(Xurrent, j => { Output(j)["slot"] = "html"; Output(j)["engine"] = "html"; Output(j).Remove("escapes"); Output(j).Remove("blankLines"); }));
        var set = CoreOnly.With(htmlXurrent).With(Load(Composite));
        Assert.Equal(XurrentId, Assert.Single(set.MissingParts(CompositeId)).From);
        Assert.Equal(Text(set, ProfileIds.Markdown), Text(set, CompositeId));
    }

    [Fact]
    public void A_composite_without_html_sends_its_text_and_one_without_text_gets_plain_text()
    {
        var textOnly = CoreOnly.With(Load(Xurrent)).With(Load(Edit(Composite, j => j["compose"] = new JsonArray(new JsonObject { ["slot"] = "text", ["from"] = XurrentId }))));
        var output = textOnly.Render(CompositeId, Html, AutoTextFormat.Plaintext);
        Assert.Null(output.Html);
        Assert.Null(output.Rtf);
        Assert.Equal((Text(textOnly, XurrentId), "text/markdown"), output.ForConnector);

        var htmlOnly = CoreOnly.With(Load(Edit(Composite, j => j["compose"] = new JsonArray(new JsonObject { ["slot"] = "html", ["from"] = ProfileIds.Html }))));
        var html = htmlOnly.Render(CompositeId, Html, AutoTextFormat.Markdown);
        Assert.Equal(Text(htmlOnly, ProfileIds.Plaintext), html.Text);
        Assert.Null(html.Rtf);
        Assert.Equal((html.Html!, "text/html"), html.ForConnector);
    }

    [Fact]
    public void MissingParts_is_empty_for_anything_but_an_installed_composite()
    {
        Assert.Empty(CoreOnly.MissingParts(CompositeId));
        Assert.Empty(CoreOnly.With(Load(Xurrent)).MissingParts(XurrentId));
        Assert.Empty(CoreOnly.MissingParts(ProfileIds.Auto));
    }
}
