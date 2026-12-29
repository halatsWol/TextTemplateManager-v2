using System.Text.Json;
using System.Text.RegularExpressions;
using TextTemplateManager.Helpers;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>The Quick Paste preview shows templates that may come from a shared file: the content is cleaned before it
/// reaches the page, and the page's policy runs only its own scripts and loads nothing.</summary>
public class PreviewPageTests
{
    private const string Start = "window.previewApi.setContent(";

    // The HTML the page gets, read back from the script.
    private static string Shown(string? template)
    {
        string script = EditorPages.PreviewScript(template);
        Assert.StartsWith(Start, script);
        Assert.EndsWith(")", script);
        return JsonSerializer.Deserialize<string>(script[Start.Length..^1])!;
    }

    [Theory]
    [InlineData("<p>Hi</p><img src=x onerror=\"alert(1)\">")]
    [InlineData("<p>Hi</p><img src=\"https://example.com/pixel.png\">")]
    [InlineData("<p>Hi</p><script>alert(1)</script>")]
    [InlineData("<p>Hi</p><iframe srcdoc=\"<script>alert(1)</script>\"></iframe>")]
    [InlineData("<p>Hi</p><meta http-equiv=\"refresh\" content=\"0;url=https://example.com\">")]
    [InlineData("<p>Hi</p><link rel=\"stylesheet\" href=\"https://example.com/a.css\">")]
    [InlineData("<p>Hi</p><svg onload=\"alert(1)\"></svg>")]
    [InlineData("<p onclick=\"alert(1)\">Hi</p>")]
    [InlineData("<p style=\"background-image: url(https://example.com/a.png)\">Hi</p>")]
    public void Script_and_remote_content_never_reach_the_page(string template)
    {
        Assert.Equal("<p>Hi</p>", Shown(template));
    }

    [Fact]
    public void A_script_link_loses_its_target()
    {
        Assert.Equal("<a>x</a>", Shown("<a href=\"javascript:alert(1)\">x</a>"));
    }

    [Fact]
    public void Formatting_panels_and_code_stay()
    {
        const string html = "<p style=\"text-align: center\"><span style=\"color: rgb(232, 17, 35)\">a</span> <strong>b</strong></p><p></p>"
            + "<div data-panel-type=\"info\"><p>c</p></div><pre data-line-numbers=\"true\"><code class=\"language-xml\">&lt;script&gt;x&lt;/script&gt;</code></pre>";
        Assert.Equal(html, Shown(html));
    }

    [Fact]
    public void No_content_shows_an_empty_page()
    {
        Assert.Equal("", Shown(null));
    }

    [Fact]
    public void The_policy_allows_the_pages_own_scripts_only()
    {
        string html = EditorPages.Preview;

        var policy = Regex.Match(html, "<meta http-equiv=\"Content-Security-Policy\" content=\"([^\"]*)\"");
        Assert.True(policy.Success);
        var rules = policy.Groups[1].Value.Split(';', StringSplitOptions.TrimEntries);
        Assert.Contains("default-src 'none'", rules);
        string nonce = Regex.Match(policy.Groups[1].Value, "script-src 'nonce-([0-9A-F]{32})'(;|$)").Groups[1].Value;
        Assert.NotEmpty(nonce);
        Assert.Equal(2, Regex.Matches(html[policy.Index..], $"<script nonce=\"{nonce}\">").Count);
        Assert.DoesNotContain("__NONCE__", html);
    }

    [Fact]
    public void Each_page_gets_its_own_nonce()
    {
        static string Nonce() => Regex.Match(EditorPages.Preview, "'nonce-([^']*)'").Groups[1].Value;
        Assert.NotEqual(Nonce(), Nonce());
    }
}
