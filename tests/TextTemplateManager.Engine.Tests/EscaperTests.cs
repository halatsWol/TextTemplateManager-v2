using TextTemplateManager.Engine.Profiles;
using Xunit;

namespace TextTemplateManager.Engine.Tests;

/// <summary>Escape rules: one pass, longest match first, own rules over the base set, line starts, removals and codepoints.</summary>
public class EscaperTests
{
    private static EscapeRule Rule(string match, string replace, bool atLineStart = false) => new(match, replace, atLineStart);

    private static Escaper With(string extends, EscapeRule[]? text = null, string[]? remove = null, CodepointRule[]? codepoints = null) =>
        Escaper.For(new EscapeRules(extends, remove ?? [], text ?? [], [], [], [], codepoints ?? []));

    [Fact]
    public void The_base_sets_are_the_ones_the_loader_accepts()
    {
        Assert.Equal(ProfileLoader.EscapeBases.Order(), Escaper.BaseNames.Order());
    }

    [Fact]
    public void A_replacement_is_never_escaped_again()
    {
        Assert.Equal("a &lt; b &amp; c", With("html").Escape("a < b & c", EscapeContext.Text));
        Assert.Equal("b", With("none", [Rule("a", "b"), Rule("b", "c")]).Escape("a", EscapeContext.Text));
    }

    [Fact]
    public void Text_that_already_looks_escaped_is_still_escaped_once()
    {
        Assert.Equal("&amp;amp;", With("html").Escape("&amp;", EscapeContext.Text));
    }

    [Fact]
    public void The_longest_match_wins()
    {
        var e = With("none", [Rule("-", "x"), Rule("--", "=")]);
        Assert.Equal("=x", e.Escape("---", EscapeContext.Text));
    }

    [Fact]
    public void An_own_rule_replaces_the_base_rule_with_the_same_match()
    {
        var e = With("markdown", [Rule("*", "&#42;")]);
        Assert.Equal("&#42;a&#42; \\_b\\_", e.Escape("*a* _b_", EscapeContext.Text));
    }

    [Fact]
    public void A_line_start_rule_applies_only_at_a_line_start()
    {
        var e = With("markdown", [Rule("+", "\\+", atLineStart: true)]);
        Assert.Equal("\\+ a+b, C++\n\\+ next", e.Escape("+ a+b, C++\n+ next", EscapeContext.Text));
        Assert.Equal("+ a", e.Escape("+ a", EscapeContext.Text, atLineStart: false));
    }

    [Fact]
    public void The_markdown_base_escapes_what_would_turn_into_formatting()
    {
        var e = With("markdown");
        Assert.Equal("\\# not a heading", e.Escape("# not a heading", EscapeContext.Text));
        Assert.Equal("1\\. not a list", e.Escape("1. not a list", EscapeContext.Text));
        Assert.Equal("\\- not a bullet, a-b", e.Escape("- not a bullet, a-b", EscapeContext.Text));
        Assert.Equal("\\> quote, a>b", e.Escape("> quote, a>b", EscapeContext.Text));
        Assert.Equal("\\*a\\* \\_b\\_ \\`c\\` \\[d\\] back\\\\slash \\<tag> \\~\\~ \\|", e.Escape("*a* _b_ `c` [d] back\\slash <tag> ~~ |", EscapeContext.Text));
        Assert.Equal("https://x/a%20b%28c%29", e.Escape("https://x/a b(c)", EscapeContext.Url));
        Assert.Equal("*a* _b_", e.Escape("*a* _b_", EscapeContext.Code));
    }

    [Theory]
    [InlineData("1. not a list", "1\\. not a list")]
    [InlineData("24. Dezember", "24\\. Dezember")]
    [InlineData("1) step", "1\\) step")]
    [InlineData("123456789. nine digits", "123456789\\. nine digits")]
    [InlineData("1234567890. ten digits", "1234567890. ten digits")]
    [InlineData("12.", "12\\.")]
    [InlineData("1.5 kg", "1.5 kg")]
    [InlineData("2024)", "2024\\)")]
    [InlineData("a 1. b\n3. c", "a 1. b\n3\\. c")]
    [InlineData("+ plus, a+b", "\\+ plus, a+b")]
    public void The_markdown_base_escapes_list_markers_at_a_line_start(string text, string expected)
    {
        Assert.Equal(expected, With("markdown").Escape(text, EscapeContext.Text));
    }

    [Fact]
    public void List_numbers_are_escaped_only_in_text()
    {
        Assert.Equal("1. a", With("markdown").Escape("1. a", EscapeContext.Code));
    }

    [Theory]
    [InlineData("1.")]
    [InlineData("1)")]
    public void The_list_number_rule_is_removed_by_its_name(string name)
    {
        var e = With("markdown", remove: [name]);
        Assert.Equal("24. a\n1) b\n\\# c", e.Escape("24. a\n1) b\n# c", EscapeContext.Text));
    }

    [Fact]
    public void An_own_rule_wins_over_the_list_number_rule()
    {
        Assert.Equal("1&#46; a", With("markdown", [Rule("1.", "1&#46;", atLineStart: true)]).Escape("1. a", EscapeContext.Text));
    }

    [Fact]
    public void Html_and_xml_differ_only_in_the_apostrophe()
    {
        Assert.Equal("&quot;a&quot; &#39;b&#39; &amp;", With("html").Escape("\"a\" 'b' &", EscapeContext.Attribute));
        Assert.Equal("&quot;a&quot; &apos;b&apos; &amp;", With("xml").Escape("\"a\" 'b' &", EscapeContext.Attribute));
        Assert.Equal("\"a\" 'b'", With("html").Escape("\"a\" 'b'", EscapeContext.Text));
    }

    [Fact]
    public void Removed_base_rules_no_longer_apply()
    {
        var e = With("markdown", remove: ["_", "#"]);
        Assert.Equal("# snake_case \\*", e.Escape("# snake_case *", EscapeContext.Text));
    }

    [Fact]
    public void The_rtf_base_writes_non_ascii_as_signed_utf16_units()
    {
        var e = With("rtf");
        Assert.Equal("\\\\ \\{x\\} \\u233? \\u-10179?\\u-8704?", e.Escape("\\ {x} é 😀", EscapeContext.Text));
        Assert.Equal("a\\line b\\tab c", e.Escape("a\r\nb\tc", EscapeContext.Code));
    }

    [Fact]
    public void Own_codepoint_rules_come_before_the_base_and_fill_every_placeholder()
    {
        var e = With("rtf", codepoints: [new CodepointRule(0xE9, 0xE9, "[{dec} {hex} {char}]")]);
        Assert.Equal("[233 00E9 é] \\u252?", e.Escape("é ü", EscapeContext.Text));

        var emoji = With("none", codepoints: [new CodepointRule(0x1F600, 0x1F64F, "&#x{hex};")]);
        Assert.Equal("&#x1F600;", emoji.Escape("😀", EscapeContext.Text));
    }

    [Fact]
    public void A_base_codepoint_rule_is_removed_by_its_range()
    {
        Assert.Equal("é", With("rtf", remove: ["U+0080-U+10FFFF"]).Escape("é", EscapeContext.Text));
    }

    [Fact]
    public void A_lone_surrogate_is_written_through()
    {
        Assert.Equal("a\uD83Db", With("none", codepoints: [new CodepointRule(0x80, 0x10FFFF, "?")]).Escape("a\uD83Db", EscapeContext.Text));
    }

    [Fact]
    public void Without_escapes_the_default_base_applies()
    {
        Assert.Equal("&lt;", Escaper.For(null, "html").Escape("<", EscapeContext.Text));
        Assert.Equal("<", Escaper.For(null).Escape("<", EscapeContext.Text));
    }
}
