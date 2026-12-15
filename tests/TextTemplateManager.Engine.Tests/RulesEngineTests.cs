using TextTemplateManager.Engine.Profiles;
using Xunit;

namespace TextTemplateManager.Engine.Tests;

/// <summary>The rules engine: templates per element, escaping where the text really lands, blank lines and the edges.</summary>
public class RulesEngineTests
{
    private static ProfileOutput Output(string output)
    {
        var result = ProfileLoader.Parse($$"""
            { "id": "my.test", "kind": "single", "name": "Test", "version": "1.0.0", "formatVersion": 1,
              "minAppVersion": "2.9.0", "fallback": "marflow.plaintext", "output": {{output}} }
            """);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return result.Profile!.Output!;
    }

    private static string Render(string html, string output) => RulesEngine.Render(html, Output(output));

    private const string Paragraphs =
        "<p>First paragraph.</p><p>Second paragraph with a<br>line break.</p><p></p><p>After one blank line.</p><p></p><p></p><p></p><p>After three blank lines.</p>";

    private const string LineOutput = """
        { "slot": "text", "engine": "rules", "blankLines": "{0}",
          "blocks": { "p": "{content}\n", "p:empty": "\n", "br": "\n" } }
        """;

    [Fact]
    public void Kept_blank_lines_stay_as_the_editor_has_them()
    {
        Assert.Equal("First paragraph.\nSecond paragraph with a\nline break.\n\nAfter one blank line.\n\n\n\nAfter three blank lines.",
            Render(Paragraphs, LineOutput.Replace("{0}", "keep")));
    }

    [Fact]
    public void Merged_blank_lines_leave_at_most_one_empty_line()
    {
        Assert.Equal("First paragraph.\nSecond paragraph with a\nline break.\n\nAfter one blank line.\n\nAfter three blank lines.",
            Render(Paragraphs, LineOutput.Replace("{0}", "merge")));
    }

    [Fact]
    public void Blank_lines_are_kept_when_the_profile_does_not_say()
    {
        Assert.Equal("a\n\n\n\nb", Render("<p>a</p><p></p><p></p><p></p><p>b</p>",
            """{ "slot": "text", "engine": "rules", "blocks": { "p": "{content}\n" } }"""));
    }

    [Fact]
    public void An_empty_paragraph_without_its_own_template_uses_the_paragraph_one()
    {
        Assert.Equal("[a]\n[]\n[b]", Render("<p>a</p><p></p><p>b</p>",
            """{ "slot": "text", "engine": "rules", "blocks": { "p": "[{content}]\n" } }"""));
    }

    [Fact]
    public void The_spec_example_writes_xurrent_markdown()
    {
        var output = ProfileLoader.Parse(Samples.Xurrent).Profile!.Output!;
        string html = "<p><strong>Bold</strong>, <em>italic</em> and <a href=\"https://x.test/a b\">a link</a></p><p></p>"
            + "<p>+ plus, C++</p><ul><li><p>one</p></li><li><p>two</p><ul><li><p>nested</p></li></ul></li></ul>";

        Assert.Equal("**Bold**, _italic_ and [a link](https://x.test/a%20b)\n\n\\+ plus, C++\n- one\n- two\n  - nested",
            RulesEngine.Render(html, output));
    }

    [Fact]
    public void Line_start_rules_see_where_the_text_lands_in_the_output()
    {
        const string output = """
            { "slot": "text", "engine": "rules", "escapes": { "extends": "markdown" },
              "blocks": { "p": "{content}\n", "li:ul": "{indent}- {content}\n", "blockquote": "> {content}" } }
            """;
        Assert.Equal("\\# a\n- # b\n> # c", Render("<p># a</p><ul><li><p># b</p></li></ul><blockquote><p># c</p></blockquote>", output));
    }

    [Fact]
    public void Template_text_is_never_escaped_and_html_text_is_escaped_once()
    {
        const string output = """
            { "slot": "text", "engine": "rules", "escapes": { "extends": "markdown" },
              "blocks": { "p": "{content}\n" }, "inline": { "strong": "**{content}**" } }
            """;
        Assert.Equal("**a\\*b** \\\\\\*", Render("<p><strong>a*b</strong> \\*</p>", output));
    }

    [Fact]
    public void Html_output_escapes_text_code_and_attributes()
    {
        const string output = """
            { "slot": "html", "engine": "rules",
              "blocks": { "p": "<p>{content}</p>", "pre": "<pre>{content}</pre>" },
              "inline": { "a": "<a href=\"{href}\">{content}</a>", "color": "<span style=\"color:{color}\">{content}</span>" } }
            """;
        string html = "<p><a href=\"https://x.test/?a=1&amp;b=&quot;2&quot;\">a &amp; b</a> <span style=\"color: #e81123;\">&lt;red&gt;</span></p>"
            + "<pre><code>if (a &lt; b &amp;&amp; c) { }</code></pre>";

        Assert.Equal("<p><a href=\"https://x.test/?a=1&amp;b=&quot;2&quot;\">a &amp; b</a> <span style=\"color:#e81123\">&lt;red&gt;</span></p>"
            + "<pre>if (a &lt; b &amp;&amp; c) { }</pre>", Render(html, output));
    }

    [Fact]
    public void Whitespace_at_the_edges_of_a_mark_moves_outside_it()
    {
        const string output = """{ "slot": "text", "engine": "rules", "inline": { "strong": "**{content}**", "em": "_{content}_" } }""";
        Assert.Equal("a **bold** b _x_  ", Render("<p>a<strong> bold </strong>b <em>x </em><em> </em></p>", output));
    }

    [Fact]
    public void An_element_without_a_template_falls_back_to_its_content()
    {
        const string output = """{ "slot": "text", "engine": "rules", "blocks": { "p": "{content}\n" } }""";
        Assert.Equal("u s x\ny", Render("<p><u>u</u> <s>s</s> <span style=\"color: #ff0000;\">x</span></p><table><tr><td><p>y</p></td></tr></table><hr>", output));
    }

    [Fact]
    public void Headings_get_their_level_and_hashes()
    {
        const string output = """{ "slot": "text", "engine": "rules", "blocks": { "h": "{hashes} {content} ({level})\n" } }""";
        Assert.Equal("# One (1)\n### Three (3)", Render("<h1>One</h1><h3>Three</h3>", output));
    }

    [Fact]
    public void List_items_get_their_number_and_indent_and_nested_lists_follow_them()
    {
        const string output = """
            { "slot": "text", "engine": "rules",
              "blocks": { "li:ul": "{indent}* {content}\n", "li:ol": "{indent}{n}) {content}\n" } }
            """;
        string html = "<ol start=\"3\"><li><p>three</p></li><li><p>four</p><p>more</p><ol><li><p>sub</p></li></ol></li></ol><ul><li><p>dot</p></li></ul>";
        Assert.Equal("3) three\n4) four\n  more\n  1) sub\n* dot", Render(html, output));
    }

    [Fact]
    public void Code_blocks_and_inline_code_use_the_code_rules()
    {
        const string output = """
            { "slot": "text", "engine": "rules", "escapes": { "extends": "markdown", "code": [ { "match": "`", "replace": "``" } ] },
              "blocks": { "p": "{content}\n", "pre": "~~~\n{content}\n~~~\n" }, "inline": { "code": "`{content}`" } }
            """;
        Assert.Equal("\\*a\\* `*b* ``c``` \n~~~\n*d*\n# e\n~~~",
            Render("<p>*a* <code>*b* `c` </code></p><pre><code>*d*\n# e\n</code></pre>", output));
    }

    [Fact]
    public void Panels_get_their_type_and_emoji_and_an_unknown_type_is_info()
    {
        const string output = """{ "slot": "text", "engine": "rules", "blocks": { "p": "{content}", "panel": "[{type} {emoji}] {content}\n" } }""";
        Assert.Equal("[warning ⚠️] careful\n[info ℹ️] odd",
            Render("<div data-panel-type=\"Warning\" class=\"ttm-panel\"><p>careful</p></div><div data-panel-type=\"bogus\"><p>odd</p></div>", output));
        Assert.Equal("#fffae6 #ffab00 careful",
            Render("<div data-panel-type=\"warning\"><p>careful</p></div>", """{ "slot": "text", "engine": "rules", "blocks": { "p": "{content}", "panel": "{background} {accent} {content}" } }"""));
    }

    private const string QuoteOutput = """
        { "slot": "text", "engine": "rules", "escapes": { "extends": "markdown" },
          "blocks": { "p": "{content}\n\n", "p:empty": "\n", "blockquote": "{content}", "blockquote:line": "> ",
                      "pre": "```\n{content}\n```\n\n", "li:ul": "{indent}- {content}\n",
                      "panel": "> {emoji} **{type}**\n>\n{content}", "panel:line": "> " } }
        """;

    [Fact]
    public void Every_line_of_a_quote_gets_the_line_prefix()
    {
        Assert.Equal("> Quoted first line.\n>\n> Quoted second line.\n\nAfter.",
            Render("<blockquote><p>Quoted first line.</p><p>Quoted second line.</p></blockquote><p>After.</p>", QuoteOutput));
    }

    [Fact]
    public void Nested_quotes_stack_their_prefixes()
    {
        Assert.Equal("> outer\n>\n> > inner\n> >\n> > more",
            Render("<blockquote><p>outer</p><blockquote><p>inner</p><p>more</p></blockquote></blockquote>", QuoteOutput));
    }

    [Fact]
    public void Text_after_a_line_prefix_still_counts_as_a_line_start()
    {
        Assert.Equal("> \\# not a heading\n>\n> 24\\. Dezember\n>\n> - item # one",
            Render("<blockquote><p># not a heading</p><p>24. Dezember</p><ul><li><p>item # one</p></li></ul></blockquote>", QuoteOutput));
    }

    [Fact]
    public void Code_and_lists_inside_a_quote_are_prefixed_line_by_line()
    {
        Assert.Equal("> ```\n> a\n> b\n> ```\n>\n> - one\n>   - two",
            Render("<blockquote><pre><code>a\nb</code></pre><ul><li><p>one</p><ul><li><p>two</p></li></ul></li></ul></blockquote>", QuoteOutput));
    }

    [Fact]
    public void Panel_content_gets_the_panel_line_prefix()
    {
        Assert.Equal("> ⚠️ **warning**\n>\n> careful\n>\n> really",
            Render("<div data-panel-type=\"warning\"><p>careful</p><p>really</p></div>", QuoteOutput));
    }

    [Fact]
    public void Without_a_line_prefix_the_content_is_only_wrapped()
    {
        const string output = """{ "slot": "text", "engine": "rules", "blocks": { "p": "{content}\n", "blockquote": "> {content}" } }""";
        Assert.Equal("> a\nb", Render("<blockquote><p>a</p><p>b</p></blockquote>", output));
    }

    [Fact]
    public void Background_wraps_the_text_colour_on_the_same_element()
    {
        const string output = """
            { "slot": "text", "engine": "rules",
              "inline": { "color": "<c {color}>{content}</c>", "background": "<b {color}>{content}</b>" } }
            """;
        string html = "<p><mark data-color=\"#fff100\" style=\"background-color: #fff100; color: inherit;\">hi</mark> "
            + "<span style=\"background-color: #00ff00; color: #e81123;\">both</span></p>";
        Assert.Equal("<b #fff100>hi</b> <b #00ff00><c #e81123>both</c></b>", Render(html, output));
    }

    [Fact]
    public void Text_colours_snap_to_the_palette_and_a_neutral_one_gets_no_colour()
    {
        const string output = """
            { "slot": "text", "engine": "rules", "inline": { "color": "<{color}>{content}" },
              "textColors": { "palette": ["#ff0000", "#0000ff"], "neutral": ["#000000"] } }
            """;
        Assert.Equal("<#ff0000>a <#0000ff>b c", Render("<p><span style=\"color: #e81123;\">a</span> <span style=\"color: #3355ff;\">b</span> <span style=\"color: #222;\">c</span></p>", output));
    }

    [Fact]
    public void Header_and_footer_are_written_as_they_are_around_trimmed_content()
    {
        const string output = """
            { "slot": "rtf", "engine": "rules", "header": "{\\rtf1 ", "footer": "}",
              "blocks": { "p": "{content}\\par\n" } }
            """;
        Assert.Equal("{\\rtf1 a\\{b\\} \\u233?\\par}", Render("<p>a{b} é</p>", output));
    }

    [Fact]
    public void Each_slot_has_its_default_escapes()
    {
        const string html = "<p>&lt;x&gt; {y}</p>";
        Assert.Equal("<x> {y}", Render(html, """{ "slot": "text", "engine": "rules" }"""));
        Assert.Equal("&lt;x&gt; {y}", Render(html, """{ "slot": "html", "engine": "rules" }"""));
        Assert.Equal("<x> \\{y\\}", Render(html, """{ "slot": "rtf", "engine": "rules" }"""));
    }

    [Fact]
    public void Empty_content_gives_only_header_and_footer()
    {
        Assert.Equal("[]", Render("", """{ "slot": "text", "engine": "rules", "header": "[", "footer": "]" }"""));
    }

    [Fact]
    public void Only_rules_outputs_are_rendered()
    {
        var output = ProfileLoader.Parse(Samples.Core).Profile!.Output!;
        Assert.Throws<System.ArgumentException>(() => RulesEngine.Render("<p>x</p>", output));
    }
}
