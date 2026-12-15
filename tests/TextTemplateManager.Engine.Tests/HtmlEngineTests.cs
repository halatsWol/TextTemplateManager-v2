using TextTemplateManager.Engine.Profiles;
using Xunit;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The html engine: the editor's HTML stays as it is apart from elements with a template; text colours snap to
/// a palette; the closed-slice wrapper. marflow.html-atlassian must give exactly what PanelHtml.Prepare gives.</summary>
public class HtmlEngineTests
{
    private static ProfileOutput Output(string output)
    {
        var result = ProfileLoader.Parse($$"""
            { "id": "my.test", "kind": "single", "name": "Test", "version": "1.0.0", "formatVersion": 1,
              "minAppVersion": "2.9.0", "fallback": "marflow.html", "output": {{output}} }
            """);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return result.Profile!.Output!;
    }

    private static string Render(string html, string output) => HtmlEngine.Render(html, Output(output));

    private static readonly PasteProfile Atlassian = ProfileLoader.Parse(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian)).Profile!;

    [Fact]
    public void Html_without_templates_goes_out_as_it_came_in()
    {
        string html = "<P CLASS=x>Hi <b>there</b></P><p></p><div data-panel-type=\"info\">x</div>";
        Assert.Equal(html, Render(html, """{ "slot": "html", "engine": "html" }"""));
    }

    [Fact]
    public void Only_elements_with_a_template_change_and_their_content_is_written_through()
    {
        Assert.Equal("<p class=\"k\">a <b>b <em>c</em></b> <i>d</i></p>",
            Render("<p class=\"k\">a <strong>b <em>c</em></strong> <i>d</i></p>",
                """{ "slot": "html", "engine": "html", "inline": { "strong": "<b>{content}</b>" } }"""));
        Assert.Equal("<p>a</p><p><br></p><p>b</p>",
            Render("<p>a</p><p></p><p>b</p>", """{ "slot": "html", "engine": "html", "blocks": { "p:empty": "<p><br></p>" } }"""));
    }

    [Fact]
    public void Placeholders_other_than_content_are_attribute_encoded()
    {
        var output = """
            { "slot": "html", "engine": "html",
              "blocks": { "h": "<h{level} data-h=\"{hashes}\">{content}</h{level}>", "li:ol": "<li value=\"{n}\">{content}</li>" },
              "inline": { "a": "<a href=\"{href}\" rel=\"noopener\">{content}</a>" } }
            """;
        Assert.Equal("<h2 data-h=\"##\">T</h2><ol start=\"3\"><li value=\"3\">a</li><li value=\"4\"><a href=\"https://x.test/?a=1&amp;b=&quot;2&quot;\" rel=\"noopener\">b</a></li></ol>",
            Render("<h2>T</h2><ol start=\"3\"><li>a</li><li><a href=\"https://x.test/?a=1&amp;b=&quot;2&quot;\">b</a></li></ol>", output));
    }

    [Fact]
    public void A_panel_gets_its_normalised_type_and_bare_content_a_paragraph()
    {
        var output = """{ "slot": "html", "engine": "html", "blocks": { "panel": "<section class=\"{type}\">{emoji} {content}</section>" } }""";
        Assert.Equal("<section class=\"warning\">⚠️ <p>Hi</p></section><section class=\"info\">ℹ️ <p>x</p></section>",
            Render("<div data-panel-type=\"WARNING\">Hi</div><div data-panel-type=\"tip\"><p>x</p></div>", output));
    }

    [Theory]
    [InlineData("never", "<b>H</b><div data-panel-type=\"info\"><p>x</p></div><i>F</i>")]
    [InlineData("withPanels", "<div data-pm-slice=\"0 0 []\"><b>H</b><div data-panel-type=\"info\"><p>x</p></div><i>F</i></div>")]
    [InlineData("always", "<div data-pm-slice=\"0 0 []\"><b>H</b><div data-panel-type=\"info\"><p>x</p></div><i>F</i></div>")]
    public void The_closed_slice_wraps_header_content_and_footer(string mode, string expected)
    {
        var output = $$"""{ "slot": "html", "engine": "html", "header": "<b>H</b>", "footer": "<i>F</i>", "closedSlice": "{{mode}}" }""";
        Assert.Equal(expected, Render("<div data-panel-type=\"info\"><p>x</p></div>", output));
        Assert.Equal(mode == "always" ? "<div data-pm-slice=\"0 0 []\"><b>H</b><p>x</p><i>F</i></div>" : "<b>H</b><p>x</p><i>F</i>", Render("<p>x</p>", output));
    }

    [Fact]
    public void Text_colours_snap_to_the_palette_and_a_neutral_one_keeps_the_element()
    {
        var output = """
            { "slot": "html", "engine": "html", "inline": { "color": "<em c=\"{color}\">{content}</em>" },
              "textColors": { "palette": ["#ff0000", "#0000ff"], "neutral": ["#000000"] } }
            """;
        Assert.Equal("<p><em c=\"#ff0000\">a</em> <em c=\"#0000ff\">b</em> <span style=\"color: #222222;\">c</span></p>",
            Render("<p><span style=\"color: #e81123;\">a</span> <span style=\"color: #3355ff;\">b</span> <span style=\"color: #222222;\">c</span></p>", output));
        Assert.Equal("<p><em c=\"#e81123\">a</em></p>",
            Render("<p><span style=\"color: #e81123;\">a</span></p>", """{ "slot": "html", "engine": "html", "inline": { "color": "<em c=\"{color}\">{content}</em>" } }"""));
    }

    [Fact]
    public void Background_goes_outside_the_text_colour()
    {
        var output = """{ "slot": "html", "engine": "html", "inline": { "color": "<c v=\"{color}\">{content}</c>", "background": "<g v=\"{color}\">{content}</g>" } }""";
        Assert.Equal("<p><g v=\"#00ff00\"><c v=\"#e81123\">both</c></g></p>",
            Render("<p><span style=\"background-color: #00ff00; color: #e81123;\">both</span></p>", output));
    }

    // The panel boxes of HTML mode, rebuilt from templates.
    private const string StyledPanels = """
        { "slot": "html", "engine": "html", "closedSlice": "withPanels",
          "blocks": { "panel": "<table cellpadding=\"0\" cellspacing=\"0\" style=\"border-collapse:collapse;margin:8px 0;\"><tr><td style=\"background-color:{background};border-left:4px solid {accent};padding:8px 12px;\">{content}</td></tr></table>",
                      "panel:lead": "{emoji}&nbsp;" } }
        """;

    [Theory]
    [InlineData("<p>Intro.</p><div data-panel-type=\"note\"><p>n</p><p>second</p></div><div data-panel-type=\"success\"><p>s</p></div>"
        + "<div data-panel-type=\"warning\"><ul><li><p>w</p></li></ul></div><div data-panel-type=\"error\" class=\"ttm-panel\"><p><strong>e</strong></p></div>")]
    [InlineData("<div data-panel-type=\"Tip\"><p>Unknown type</p></div><p>After.</p>")]
    public void Panel_colours_and_lead_rebuild_the_panels_of_html_mode(string html) =>
        Assert.Equal(PanelHtml.ToStyledHtml(html), Render(html, StyledPanels));

    [Fact]
    public void The_lead_of_a_panel_without_a_paragraph_starts_its_content()
    {
        Assert.Equal("<section><p>ℹ️ Bare</p></section>",
            Render("<div data-panel-type=\"info\">Bare</div>", """{ "slot": "html", "engine": "html", "blocks": { "panel": "<section>{content}</section>", "panel:lead": "{emoji} " } }"""));
        Assert.Equal("<div data-panel-type=\"info\"><p>x</p></div>",
            Render("<div data-panel-type=\"info\"><p>x</p></div>", """{ "slot": "html", "engine": "html", "blocks": { "panel:lead": "{emoji} " } }"""));
    }

    public static TheoryData<string> PrepareCases() => new()
    {
        "",
        "<p></p>",
        "<p>Nothing Atlassian-specific here.</p>",
        "<div data-panel-type=\"info\" class=\"ttm-panel ak-editor-panel\"><p>A leading panel.</p></div><p>After.</p>",
        "<p>Intro.</p><div data-panel-type=\"note\" class=\"ttm-panel ak-editor-panel\"><p>n</p></div><div data-panel-type=\"success\" class=\"ttm-panel\"><p>s</p></div>"
            + "<div data-panel-type=\"warning\"><p>w</p></div><div data-panel-type=\"error\" class=\"ttm-panel ak-editor-panel\"><p>e</p></div>",
        "<div data-panel-type=\"Tip\" class=\"ttm-panel\">Bare text in a panel of an unknown type</div>",
        "<p><span style=\"color: #e81123;\">red</span> <span style=\"color: #0078d4;\">blue</span> <span style=\"color: #000000;\">black</span> "
            + "<span style=\"color: #808080;\">grey</span> <span style=\"color: #f0f0f0;\">light</span> <span style=\"color: #ffffff;\">white</span> "
            + "<span style=\"color: #f00;\">short</span> <span style=\"color: #172b4d;\">dark</span> <span style=\"color: #7a5c00;\">olive</span></p>",
        "<p><mark data-color=\"#fff100\" style=\"background-color: #fff100; color: inherit;\">marked</mark> "
            + "<mark data-color=\"#00ff00\" style=\"background-color: #00ff00; color: inherit;\"><span style=\"color: #e81123;\">both</span></mark></p>",
        "<div data-panel-type=\"warning\" class=\"ttm-panel ak-editor-panel\"><p><strong>Attention:</strong> <span style=\"color: #e81123;\">red</span> inside.</p>"
            + "<ul><li><p>List in a panel</p></li></ul></div><p>Coloured <span style=\"color: #36b37e;\">green</span> outside.</p>",
    };

    [Theory]
    [MemberData(nameof(PrepareCases))]
    public void Html_atlassian_gives_what_PanelHtml_Prepare_gives(string html) =>
        Assert.Equal(PanelHtml.Prepare(html), ProfileRenderer.Default.Render(Atlassian, html).Html);
}
