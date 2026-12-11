using TextTemplateManager.Common;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Pasting;
using TextTemplateManager.Services.Platform;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>Paste profiles over the connector: protocol 4 asks by id, older clients by mode name mapped like data
/// without profile fields, a missing profile sends its fallback with the missing flag, and RTF is never sent.</summary>
public class ConnectorProfilesTests
{
    private const string Html = "<p>Hello <strong>there</strong></p><div data-panel-type=\"info\"><p>Note</p></div>";

    private static readonly ProfileSet CoreOnly = new(CoreProfiles.Bundled, []);
    private static readonly PasteChoice Xurrent = PasteChoice.For("my.xurrent", ProfileIds.Markdown);

    private static (string Content, string ContentType) Expected(string profile) =>
        ProfileSet.Bundled.Render(profile, PasteService.PrepareContent(Html), AutoTextFormat.Plaintext).ForConnector;

    private static (string Mode, string Profile, bool? Missing, string Content, string ContentType) Render(
        PasteChoice own, string? mode = null, string? profile = null, ProfileSet? set = null) =>
        ConnectorProfiles.Render(set ?? ProfileSet.Bundled, own, mode, profile, Html);

    [Fact]
    public void The_list_has_auto_the_installed_profiles_and_the_core_ones_without_rtf()
    {
        Assert.Equal(
            [
                new ProfileDto(ProfileIds.Auto, "Auto", "text/html"),
                new ProfileDto(ProfileIds.HtmlAtlassian, "HTML/Atlassian", "text/html"),
                new ProfileDto(ProfileIds.Html, "HTML", "text/html"),
                new ProfileDto(ProfileIds.Markdown, "Markdown", "text/markdown"),
                new ProfileDto(ProfileIds.Plaintext, "Plaintext", "text/plain"),
            ],
            ConnectorProfiles.List(ProfileSet.Bundled));
        Assert.DoesNotContain(ConnectorProfiles.List(CoreOnly), p => p.Id == ProfileIds.HtmlAtlassian);
    }

    private static PasteProfile Load(string json) => ProfileLoader.Parse(json).Profile!;

    private static PasteProfile Composite(string id, string compose) => Load($$"""
        { "formatVersion": 1, "minAppVersion": "2.9.0", "id": "{{id}}", "kind": "composite", "name": "{{id}}", "version": "1.0.0",
          "fallback": "marflow.auto", "compose": [ {{compose}} ] }
        """);

    [Fact]
    public void The_list_has_composites_by_what_they_send_and_custom_names_with_their_suffix()
    {
        var set = new ProfileSet(CoreProfiles.Bundled, [], [
            Composite("my.composite.web", """{ "slot": "html", "from": "marflow.html" }, { "slot": "text", "from": "marflow.markdown" }"""),
            Composite("my.composite.md", """{ "slot": "text", "from": "marflow.markdown" }"""),
            Load("""{ "formatVersion": 1, "minAppVersion": "2.9.0", "id": "my.md", "kind": "single", "name": "Markdown", "version": "1.0.0", "fallback": "marflow.markdown", "output": { "slot": "text", "engine": "builtin:markdown" } }""")]);
        var list = ConnectorProfiles.List(set);
        Assert.Contains(new ProfileDto("my.composite.web", "my.composite.web", "text/html"), list);
        Assert.Contains(new ProfileDto("my.composite.md", "my.composite.md", "text/markdown"), list);
        Assert.Contains(new ProfileDto("my.md", "Markdown (custom)", "text/markdown"), list);
    }

    [Theory]
    [InlineData("Plaintext", ProfileIds.Plaintext)]
    [InlineData("markdown", ProfileIds.Markdown)]
    [InlineData("HTML", ProfileIds.Html)]
    [InlineData("Auto", ProfileIds.Auto)]
    [InlineData("Jira", ProfileIds.HtmlAtlassian)]
    public void A_mode_name_asks_for_its_profile(string mode, string profile)
    {
        var r = Render(new PasteChoice(PasteMode.Plaintext), mode);
        Assert.Equal((profile, (bool?)null), (r.Profile, r.Missing));
        Assert.Equal(Expected(profile), (r.Content, r.ContentType));
        Assert.Equal(Enum.Parse<PasteMode>(mode, true).ToString(), r.Mode);
    }

    [Fact]
    public void Rtf_sends_the_plain_text()
    {
        var r = Render(new PasteChoice(PasteMode.Auto), "RTF");
        Assert.Equal(("RTF", ProfileIds.Rtf), (r.Mode, r.Profile));
        Assert.Equal(Expected(ProfileIds.Plaintext), (r.Content, r.ContentType));
        Assert.Equal("text/plain", Render(new PasteChoice(PasteMode.RTF)).ContentType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("default")]
    [InlineData("Default")]
    [InlineData("Unknown")]
    [InlineData("99")]
    public void No_or_an_unknown_mode_means_the_templates_own(string? mode)
    {
        var r = Render(new PasteChoice(PasteMode.Markdown), mode);
        Assert.Equal(("Markdown", ProfileIds.Markdown), (r.Mode, r.Profile));
        Assert.Equal(Expected(ProfileIds.Markdown), (r.Content, r.ContentType));
    }

    [Fact]
    public void Jira_while_html_atlassian_is_missing_gets_the_html_output_flagged()
    {
        var r = Render(new PasteChoice(PasteMode.Auto), "Jira", set: CoreOnly);
        Assert.Equal(("Jira", ProfileIds.HtmlAtlassian, (bool?)true), (r.Mode, r.Profile, r.Missing));
        Assert.Equal(Expected(ProfileIds.Html), (r.Content, r.ContentType));
    }

    [Fact]
    public void A_template_whose_profile_is_missing_sends_its_fallback_flagged()
    {
        var r = Render(Xurrent);
        Assert.Equal(("Markdown", "my.xurrent", (bool?)true), (r.Mode, r.Profile, r.Missing));
        Assert.Equal(Expected(ProfileIds.Markdown), (r.Content, r.ContentType));
        Assert.Equal(("my.xurrent", (bool?)true), ConnectorProfiles.Describe(ProfileSet.Bundled, Xurrent));
        Assert.Equal((ProfileIds.HtmlAtlassian, (bool?)null), ConnectorProfiles.Describe(ProfileSet.Bundled, new PasteChoice(PasteMode.Jira)));
    }

    [Fact]
    public void A_profile_id_wins_over_the_mode_name()
    {
        var r = Render(new PasteChoice(PasteMode.Plaintext), "Markdown", ProfileIds.HtmlAtlassian);
        Assert.Equal(("Jira", ProfileIds.HtmlAtlassian, (bool?)null), (r.Mode, r.Profile, r.Missing));
        Assert.Equal(Expected(ProfileIds.HtmlAtlassian), (r.Content, r.ContentType));
        Assert.Equal(ProfileIds.Plaintext, Render(new PasteChoice(PasteMode.Plaintext), null, "default").Profile);
    }

    [Fact]
    public void An_unknown_profile_id_sends_auto_flagged_unless_it_is_the_templates_own()
    {
        var r = Render(new PasteChoice(PasteMode.Plaintext), profile: "my.gone");
        Assert.Equal(("my.gone", (bool?)true), (r.Profile, r.Missing));
        Assert.Equal(Expected(ProfileIds.Auto), (r.Content, r.ContentType));

        Assert.Equal(Expected(ProfileIds.Markdown), (Render(Xurrent, profile: "my.xurrent").Content, Render(Xurrent, profile: "my.xurrent").ContentType));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("default", true)]
    [InlineData("marflow.auto", true)]
    [InlineData("my.xurrent", true)]
    [InlineData("Markdown", false)]
    [InlineData("my..x", false)]
    [InlineData("my.x<y", false)]
    public void Only_well_formed_profile_ids_are_asked_for(string? profile, bool valid) =>
        Assert.Equal(valid, ConnectorProfiles.IsValidRequest(profile));

    [Fact]
    public void The_auto_label_is_the_connectors_invariant_one() =>
        Assert.Equal(PasteModeLabel.Invariant(PasteMode.Auto), ConnectorProfiles.List(CoreOnly)[0].Name);
}
