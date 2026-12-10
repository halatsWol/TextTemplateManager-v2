using TextTemplateManager.Engine.Profiles;
using Xunit;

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
}
