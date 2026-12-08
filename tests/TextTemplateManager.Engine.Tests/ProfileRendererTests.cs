using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The bundled core profiles and what a paste gets from a profile or from Auto: the slots it fills, where the
/// text next to HTML or RTF comes from, and the connector's content type.</summary>
public class ProfileRendererTests
{
    private const string Html = "<p>Intro &amp; <strong>bold</strong></p><p></p><p></p><p></p><div data-panel-type=\"info\"><p>Panel</p></div>";

    private static readonly ProfileRenderer Renderer = ProfileRenderer.Default;

    private static PasteProfile Load(string json)
    {
        var result = ProfileLoader.Parse(json);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return result.Profile!;
    }

    [Theory]
    [InlineData(ProfileIds.Plaintext, ProfileSlot.Text, "plaintext")]
    [InlineData(ProfileIds.Markdown, ProfileSlot.Text, "markdown")]
    [InlineData(ProfileIds.Rtf, ProfileSlot.Rtf, "rtf")]
    [InlineData(ProfileIds.Html, ProfileSlot.Html, "html")]
    public void The_core_profiles_are_bundled_and_wrap_their_converter(string id, ProfileSlot slot, string builtin)
    {
        var p = CoreProfiles.Bundled[id];
        Assert.Equal(id, p.Id);
        Assert.Null(p.Fallback);
        Assert.Equal(slot, p.Output!.Slot);
        Assert.Equal(OutputEngine.Builtin, p.Output.Engine);
        Assert.Equal(builtin, p.Output.BuiltinName);
    }

    [Fact]
    public void Each_core_profile_gives_what_its_converter_gives()
    {
        Assert.Equal(new PasteOutput(HtmlUtils.ToPlainText(Html), null, null, ProfileSlot.Text, "text/plain"),
            Renderer.Render(CoreProfiles.Bundled[ProfileIds.Plaintext], Html));
        Assert.Equal(new PasteOutput(HtmlToMarkdown.Convert(Html), null, null, ProfileSlot.Text, "text/markdown"),
            Renderer.Render(CoreProfiles.Bundled[ProfileIds.Markdown], Html));
        Assert.Equal(new PasteOutput(HtmlUtils.ToPlainText(Html), null, HtmlConverter.ConvertHtmlToRtf(Html), ProfileSlot.Rtf, "application/rtf"),
            Renderer.Render(CoreProfiles.Bundled[ProfileIds.Rtf], Html));
        Assert.Equal(new PasteOutput(HtmlUtils.ToPlainText(Html), PanelHtml.ToStyledHtml(Html), null, ProfileSlot.Html, "text/html"),
            Renderer.Render(CoreProfiles.Bundled[ProfileIds.Html], Html));
    }

    [Fact]
    public void Plaintext_merges_blank_lines_unless_its_option_says_keep()
    {
        Assert.Equal("Intro & bold\n\nPanel", Renderer.Render(Load(Core), Html).Text);
        Assert.Equal("Intro & bold\n\n\n\nPanel", Renderer.Render(Load(Edit(Core, j => Output(j)["options"]!["blankLines"] = "keep")), Html).Text);
        Assert.Equal("Intro & bold\n\nPanel", Renderer.Render(Load(Edit(Core, j => Output(j).Remove("options"))), Html).Text);
    }

    [Theory]
    [InlineData(AutoTextFormat.Plaintext)]
    [InlineData(AutoTextFormat.Markdown)]
    public void Auto_fills_every_slot_from_the_core_profiles(AutoTextFormat format)
    {
        string text = format == AutoTextFormat.Markdown ? HtmlToMarkdown.Convert(Html) : HtmlUtils.ToPlainText(Html);
        Assert.Equal(new PasteOutput(text, PanelHtml.ToStyledHtml(Html), HtmlConverter.ConvertHtmlToRtf(Html), ProfileSlot.Html, "text/html"),
            Renderer.RenderAuto(Html, format));
    }

    [Fact]
    public void A_rules_profile_fills_the_text_slot_itself_and_is_markdown_when_it_escapes_like_markdown()
    {
        var output = Renderer.Render(Load(Xurrent), Html);
        Assert.Equal(ProfileSlot.Text, output.Primary);
        Assert.Equal("Intro & **bold**\n\n\n\nPanel", output.Text);
        Assert.Equal(output.Text, output.PrimaryContent);
        Assert.Equal("text/markdown", output.ContentType);
        Assert.Equal("text/plain", Renderer.Render(Load(Edit(Xurrent, j => Output(j).Remove("escapes"))), Html).ContentType);
    }

    [Fact]
    public void Next_to_html_or_rtf_the_text_comes_from_plaintext()
    {
        var html = Renderer.Render(Load(Edit(Xurrent, j => { Output(j)["slot"] = "html"; Output(j).Remove("escapes"); })), Html);
        Assert.Equal(HtmlUtils.ToPlainText(Html), html.Text);
        Assert.Equal(html.Html, html.PrimaryContent);
        Assert.Null(html.Rtf);

        var rtf = Renderer.Render(Load(Edit(Xurrent, j => { Output(j)["slot"] = "rtf"; Output(j).Remove("escapes"); })), Html);
        Assert.Equal(HtmlUtils.ToPlainText(Html), rtf.Text);
        Assert.Equal("application/rtf", rtf.ContentType);
        Assert.Null(rtf.Html);
    }

    [Fact]
    public void Composites_are_not_rendered_yet()
    {
        Assert.Throws<NotSupportedException>(() => Renderer.Render(Load(Composite), Html));
    }
}
