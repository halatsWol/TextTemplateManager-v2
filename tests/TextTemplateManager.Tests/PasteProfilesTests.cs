using TextTemplateManager.Common;
using TextTemplateManager.Data;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Pasting;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>Which profile a paste choice renders with. The output of the profiles that replace the old modes is held
/// by <see cref="PasteGoldenTests"/>.</summary>
public class PasteProfilesTests
{
    private const string Html = "<p>Hello <strong>there</strong></p><div data-panel-type=\"info\"><p>Note</p></div>";

    private static readonly ProfileSet CoreOnly = new(CoreProfiles.Bundled, []);

    private static readonly ProfileSet WithCustom = new(CoreProfiles.Bundled, [ProfileLoader.Parse("""
        {
          "formatVersion": 1, "minAppVersion": "2.9.0", "id": "my.notes", "kind": "single", "name": "Notes", "version": "1.0.0", "fallback": "marflow.markdown",
          "output": { "slot": "text", "engine": "builtin:plaintext", "header": "NOTES " }
        }
        """).Profile!]);

    private static PasteOutput As(string profile) =>
        ProfileSet.Bundled.Render(profile, PasteService.PrepareContent(Html), AutoTextFormat.Plaintext);

    [Fact]
    public void Auto_puts_plain_text_or_markdown_next_to_html_and_rtf()
    {
        var auto = new PasteChoice(PasteMode.Auto);
        var plain = PasteService.Render(CoreOnly, Html, auto);
        var markdown = PasteService.Render(CoreOnly, Html, auto, AutoTextFormat.Markdown);

        Assert.Equal(As(ProfileIds.Plaintext).Text, plain.Text);
        Assert.Equal(As(ProfileIds.Markdown).Text, markdown.Text);
        Assert.NotEqual(plain.Text, markdown.Text);
        Assert.Equal(plain.Html, markdown.Html);
        Assert.Equal(plain.Rtf, markdown.Rtf);
    }

    [Fact]
    public async Task The_auto_text_format_is_stored_only_when_it_is_markdown()
    {
        var storage = new StorageService(TestEnvironment.NewScratchDir());
        string file = Path.Combine(Path.GetDirectoryName(storage.GetDataPath())!, "settings.ttmsettings");

        await storage.SaveSettingsAsync(new AppSettings());
        Assert.DoesNotContain(nameof(AppSettings.AutoTextFormat), File.ReadAllText(file));
        Assert.Equal(AutoTextFormat.Plaintext, (await storage.LoadSettingsAsync()).AutoTextFormat);

        await storage.SaveSettingsAsync(new AppSettings { AutoTextFormat = AutoTextFormat.Markdown });
        Assert.Equal(AutoTextFormat.Markdown, (await storage.LoadSettingsAsync()).AutoTextFormat);
    }

    [Fact]
    public void An_installed_profile_pastes_itself_not_its_fallback()
    {
        var output = PasteService.Render(WithCustom, Html, PasteChoice.For("my.notes", ProfileIds.Markdown));
        Assert.StartsWith("NOTES ", output.Text);
        Assert.Null(output.Html);
    }

    [Fact]
    public void A_missing_profile_pastes_its_fallback()
    {
        Assert.Equal(As(ProfileIds.Markdown), PasteService.Render(CoreOnly, Html, PasteChoice.For("my.notes", ProfileIds.Markdown)));
        Assert.Equal(As(ProfileIds.Html), PasteService.Render(CoreOnly, Html, new PasteChoice(PasteMode.Jira)));
    }

    [Fact]
    public void Without_a_usable_fallback_auto_pastes()
    {
        Assert.Equal(As(ProfileIds.Auto), PasteService.Render(CoreOnly, Html, PasteChoice.For("my.notes", null)));
        Assert.Equal(As(ProfileIds.Auto), PasteService.Render(CoreOnly, Html, PasteChoice.For("my.notes", "my.other")));
    }

    [Fact]
    public void A_mode_changed_by_an_older_version_wins_over_the_stored_profile() =>
        Assert.Equal(As(ProfileIds.Html), PasteService.Render(WithCustom, Html, new PasteChoice(PasteMode.HTML, "my.notes", ProfileIds.Markdown)));

    [Fact]
    public void Before_the_installed_profiles_are_loaded_the_bundled_ones_paste() =>
        Assert.Same(ProfileSet.Bundled, PasteService.Profiles);
}
