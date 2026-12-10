using TextTemplateManager.Common;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;
using TextTemplateManager.ViewModels;
using TextTemplateManager.Services.Pasting;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>The paste profiles as the menus and drop-downs list them, and how a missing one is shown.</summary>
public class PasteOptionsTests
{
    private static readonly ProfileSet CoreOnly = new(CoreProfiles.Bundled, []);
    private static readonly PasteChoice Missing = PasteChoice.For("my.notes", ProfileIds.Markdown);

    private static PasteProfile Custom(string id, string name) => ProfileLoader.Parse($$"""
        {
          "formatVersion": 1, "minAppVersion": "2.9.0", "id": "{{id}}", "kind": "single", "name": "{{name}}", "version": "1.0.0",
          "fallback": "marflow.markdown", "output": { "slot": "text", "engine": "builtin:plaintext" }
        }
        """).Profile!;

    [Fact]
    public void The_bundled_profiles_keep_the_modes_order_and_fields()
    {
        var options = PasteOptions.All(ProfileSet.Bundled);
        Assert.Equal(["Auto", "HTML/Atlassian", "HTML", "RTF", "Markdown", "Plaintext"], options.Select(o => o.Label));
        // Stored by the mode alone, as before profiles.
        Assert.Equal(
            new[] { PasteMode.Auto, PasteMode.Jira, PasteMode.HTML, PasteMode.RTF, PasteMode.Markdown, PasteMode.Plaintext }.Select(m => (PasteChoice?)new PasteChoice(m)),
            options.Select(o => o.Paste));
    }

    [Fact]
    public void Installed_profiles_are_listed_by_name_with_their_fallback()
    {
        var set = new ProfileSet(CoreProfiles.Bundled, [Custom("my.b", "Beta"), Custom("my.z", "alpha")]);
        var options = PasteOptions.All(set);
        Assert.Equal(["Auto", "alpha", "Beta", "HTML"], options.Take(4).Select(o => o.Label));
        Assert.Equal(PasteChoice.For("my.z", ProfileIds.Markdown), options[1].Paste);
    }

    [Fact]
    public void A_drop_down_selects_the_current_profile()
    {
        foreach (var mode in Enum.GetValues<PasteMode>())
        {
            var (options, selected) = PasteOptions.For(ProfileSet.Bundled, new PasteChoice(mode));
            Assert.Equal(6, options.Count);
            Assert.Equal(new PasteChoice(mode), options[selected].Paste);
        }
    }

    [Fact]
    public void A_missing_profile_gets_its_own_entry_and_stays_chosen()
    {
        var (options, selected) = PasteOptions.For(ProfileSet.Bundled, Missing);
        Assert.Equal(7, options.Count);
        Assert.Equal(new PasteOption("my.notes (missing – using Markdown)", Missing), options[selected]);
    }

    [Fact]
    public void A_missing_profile_is_labelled_with_what_is_pasted_instead()
    {
        Assert.Equal("marflow.html-atlassian (missing – using HTML)", PasteOptions.Label(CoreOnly, new PasteChoice(PasteMode.Jira)));
        Assert.Equal("my.notes (missing – using Auto)", PasteOptions.Label(CoreOnly, PasteChoice.For("my.notes", null)));
    }

    [Fact]
    public void A_mode_changed_by_an_older_version_is_the_one_selected()
    {
        var (options, selected) = PasteOptions.For(ProfileSet.Bundled, new PasteChoice(PasteMode.HTML, "my.notes", ProfileIds.Markdown));
        Assert.Equal(("HTML", 6), (options[selected].Label, options.Count));
    }

    [Fact]
    public void A_sync_folder_can_take_the_app_default()
    {
        var (options, selected) = PasteOptions.For(ProfileSet.Bundled, null, "App default");
        Assert.Equal((new PasteOption("App default", null), 0, 7), (options[0], selected, options.Count));
        (options, selected) = PasteOptions.For(ProfileSet.Bundled, new PasteChoice(PasteMode.Auto), "App default");
        Assert.Equal("Auto", options[selected].Label);
        (options, selected) = PasteOptions.For(ProfileSet.Bundled, Missing, "App default");
        Assert.Equal(Missing, options[selected].Paste);
    }

    [Fact]
    public void A_missing_profile_says_what_is_pasted_instead_and_an_installed_one_nothing()
    {
        Assert.Equal("The paste profile my.notes isn't installed on this PC, so Markdown is pasted instead.",
            PasteOptions.MissingText(ProfileSet.Bundled, Missing));
        Assert.Null(PasteOptions.MissingText(ProfileSet.Bundled, new PasteChoice(PasteMode.Jira)));
        Assert.Null(PasteOptions.MissingText(new ProfileSet(CoreProfiles.Bundled, [Custom("my.notes", "Notes")]), Missing));
    }

    [Fact]
    public void Each_missing_profile_gets_its_notice_once_a_session()
    {
        var notices = new MissingProfileNotices();
        Assert.False(notices.FirstTime(ProfileSet.Bundled, new PasteChoice(PasteMode.Jira)));
        Assert.True(notices.FirstTime(ProfileSet.Bundled, Missing));
        Assert.False(notices.FirstTime(ProfileSet.Bundled, Missing));
        Assert.True(notices.FirstTime(ProfileSet.Bundled, PasteChoice.For("my.other", ProfileIds.Html)));
        // Without the official profiles, HTML/Atlassian is missing too.
        Assert.True(notices.FirstTime(CoreOnly, new PasteChoice(PasteMode.Jira)));
    }

    [Fact]
    public void The_tree_badge_follows_the_templates_paste_fields()
    {
        var template = new Template { Title = "T", Paste = Missing };
        var node = new TreeNode(template);
        var changed = new List<string?>();
        node.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(node.HasMissingProfile);
        Assert.Contains("my.notes", node.MissingProfile);
        template.Paste = new PasteChoice(PasteMode.HTML);
        Assert.False(node.HasMissingProfile);
        Assert.Null(node.MissingProfile);
        Assert.Contains(nameof(TreeNode.HasMissingProfile), changed);
        Assert.False(new TreeNode(new Folder { Title = "F" }).HasMissingProfile);
    }
}
