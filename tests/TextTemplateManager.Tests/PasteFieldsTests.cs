using TextTemplateManager.Common;
using TextTemplateManager.Data;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Translation;
using TextTemplateManager.ViewModels;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>The three stored paste fields: the legacy mode, and the profile and fallback stored only when the mode
/// doesn't say them. Every path that copies or merges a template carries all three as one.</summary>
public class PasteFieldsTests
{
    private const string Older = "20260101120000";
    private const string Newer = "20260601120000";

    private static readonly PasteChoice Xurrent = PasteChoice.For("my.xurrent", ProfileIds.Markdown);

    private static Template T(string title, PasteChoice paste, string lastChange = Older) =>
        new() { Title = title, Paste = paste, LastChange = lastChange };

    private static async Task<(DataNode node, StorageService storage)> NewNodeAsync(string? dir = null)
    {
        var storage = new StorageService(dir ?? TestEnvironment.NewScratchDir());
        var node = new DataNode(storage);
        await node.InitializeAsync();
        return (node, storage);
    }

    private static Template Find(DataNode node, string title) =>
        node.LocalItems.SelectMany(i => i.SelfAndDescendants()).OfType<Template>().First(i => i.Title == title);

    // ---- mapping ----

    [Theory]
    [InlineData(0, ProfileIds.Plaintext, null)]
    [InlineData(1, ProfileIds.Markdown, null)]
    [InlineData(2, ProfileIds.Rtf, null)]
    [InlineData(3, ProfileIds.Html, null)]
    [InlineData(4, ProfileIds.Auto, null)]
    [InlineData(5, ProfileIds.HtmlAtlassian, ProfileIds.Html)]
    [InlineData(6, ProfileIds.Auto, null)]   // a newer version's mode
    public void Data_without_profile_fields_reads_the_mode_by_its_number(int mode, string profile, string? fallback)
    {
        var choice = new PasteChoice((PasteMode)mode);
        Assert.Equal((profile, fallback), (choice.ProfileId, choice.FallbackId));
    }

    [Theory]
    [InlineData(ProfileIds.Plaintext, null, PasteMode.Plaintext)]
    [InlineData(ProfileIds.Markdown, null, PasteMode.Markdown)]
    [InlineData(ProfileIds.Rtf, null, PasteMode.RTF)]
    [InlineData(ProfileIds.Html, null, PasteMode.HTML)]
    [InlineData(ProfileIds.Auto, null, PasteMode.Auto)]
    [InlineData(ProfileIds.HtmlAtlassian, ProfileIds.Html, PasteMode.Jira)]
    public void What_the_mode_says_is_not_stored_again(string profile, string? fallback, PasteMode mode) =>
        Assert.Equal(new PasteChoice(mode), PasteChoice.For(profile, fallback));

    [Theory]
    [InlineData("my.xurrent", ProfileIds.Markdown, PasteMode.Markdown)]
    [InlineData("my.html-tool", ProfileIds.Html, PasteMode.HTML)]
    [InlineData("my.composite.auto-xurrent", ProfileIds.Auto, PasteMode.Auto)]
    [InlineData("my.composite.html-rtf", ProfileIds.Html, PasteMode.Auto)]
    [InlineData("other.vendor.profile", null, PasteMode.Auto)]
    [InlineData(ProfileIds.HtmlAtlassian, ProfileIds.Rtf, PasteMode.Jira)]
    public void Other_profiles_are_stored_beside_the_mode_older_versions_handle_best(string profile, string? fallback, PasteMode mode)
    {
        var choice = PasteChoice.For(profile, fallback);
        Assert.Equal(new PasteChoice(mode, profile, fallback), choice);
        Assert.Equal((profile, fallback), (choice.ProfileId, choice.FallbackId));
    }

    [Fact]
    public void A_mode_changed_by_an_older_version_wins_over_the_stored_profile()
    {
        var changed = Xurrent with { Mode = PasteMode.HTML };
        Assert.Equal((ProfileIds.Html, (string?)null), (changed.ProfileId, changed.FallbackId));
        Assert.Equal(("my.xurrent", (string?)ProfileIds.Markdown), (Xurrent.ProfileId, Xurrent.FallbackId));
    }

    [Fact]
    public void Choosing_another_mode_here_drops_the_stored_profile()
    {
        var t = T("Mail", Xurrent);
        t.DefaultPasteMode = PasteMode.Markdown;   // unchanged
        Assert.Equal(Xurrent, t.Paste);

        t.DefaultPasteMode = PasteMode.RTF;
        Assert.Equal(new PasteChoice(PasteMode.RTF), t.Paste);
    }

    // ---- files ----

    [Fact]
    public async Task The_fields_are_written_behind_the_title_and_read_back()
    {
        string dir = TestEnvironment.NewScratchDir();
        var (node, storage) = await NewNodeAsync(dir);
        await node.AddItemAsync(T("Mail", Xurrent));
        await node.AddItemAsync(T("Jira", new PasteChoice(PasteMode.Jira)));
        await node.SaveDataAsync();
        string text = File.ReadAllText(storage.GetDataPath());

        int title = text.IndexOf("\"Title\": \"Mail\"", StringComparison.Ordinal);
        int profile = text.IndexOf("\"PasteProfile\": \"my.xurrent\"", StringComparison.Ordinal);
        int fallback = text.IndexOf("\"PasteFallback\": \"marflow.markdown\"", StringComparison.Ordinal);
        Assert.True(title > 0 && profile > title && fallback > profile, text);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "PasteProfile"));   // Jira says it by its mode

        var (again, _) = await NewNodeAsync(dir);
        Assert.Equal(Xurrent, Find(again, "Mail").Paste);
        Assert.Equal(ProfileIds.HtmlAtlassian, Find(again, "Jira").Paste.ProfileId);
        await again.SaveDataAsync();
        Assert.Equal(text, File.ReadAllText(storage.GetDataPath()));
    }

    [Fact]
    public async Task A_file_whose_mode_an_older_version_changed_pastes_the_mode_and_is_written_back_unchanged()
    {
        string dir = TestEnvironment.NewScratchDir();
        var (node, storage) = await NewNodeAsync(dir);
        await node.AddItemAsync(T("Mail", Xurrent));
        await node.SaveDataAsync();
        string changed = File.ReadAllText(storage.GetDataPath()).Replace("\"DefaultPasteMode\": 1", "\"DefaultPasteMode\": 3");
        File.WriteAllText(storage.GetDataPath(), changed);

        var (again, _) = await NewNodeAsync(dir);
        Assert.Equal(ProfileIds.Html, Find(again, "Mail").Paste.ProfileId);
        await again.SaveDataAsync();
        Assert.Equal(changed, File.ReadAllText(storage.GetDataPath()));
    }

    [Fact]
    public async Task The_defaults_for_new_templates_keep_their_profile()
    {
        var storage = new StorageService(TestEnvironment.NewScratchDir());
        await storage.SaveSettingsAsync(new AppSettings { DefaultPaste = Xurrent });
        var team = new SyncSource { Name = "Team", Path = Path.Combine(TestEnvironment.NewScratchDir(), "team.ttmdata"), DefaultPaste = PasteChoice.For("my.tool", ProfileIds.Html) };
        await storage.SaveSyncSettingsAsync(new SyncSettings { Sources = { team, new SyncSource { Name = "Plain", DefaultPaste = new PasteChoice(PasteMode.RTF) } } });

        Assert.Equal(Xurrent, (await storage.LoadSettingsAsync()).DefaultPaste);
        var sources = (await storage.LoadSyncSettingsAsync()).Sources;
        Assert.Equal(PasteChoice.For("my.tool", ProfileIds.Html), sources[0].DefaultPaste);
        Assert.Equal(new PasteChoice(PasteMode.RTF), sources[1].DefaultPaste);
        Assert.DoesNotContain("DefaultPasteProfile\": null", File.ReadAllText(Directory.GetFiles(Path.GetDirectoryName(storage.GetDataPath())!, "sync.ttmsettings").Single()));

        var node = new DataNode(storage);
        await node.InitializeAsync();
        Assert.Equal(Xurrent, node.NewTemplatePaste(null));
        Assert.Equal(PasteMode.Markdown, node.NewTemplatePasteMode(null));

        sources[1].DefaultPaste = null;
        Assert.Null(sources[1].DefaultPasteMode);
    }

    // ---- copies and merges ----

    [Fact]
    public async Task An_import_or_restore_overwrite_takes_the_incoming_profile()
    {
        var (node, _) = await NewNodeAsync();
        await node.AddItemAsync(T("Mail", new PasteChoice(PasteMode.HTML)));
        await node.ImportAsync(new List<BaseItem> { T("Mail", Xurrent, Newer) }, null, ImportConflicts.OverwriteAll);
        Assert.Equal(Xurrent, Find(node, "Mail").Paste);

        var into = new Folder { Id = Guid.Empty, Children = { T("Mail", new PasteChoice(PasteMode.HTML)) } };
        RestoreService.MergeFileTree(into, new Folder { Id = Guid.Empty, Children = { T("Mail", Xurrent, Newer) } }, ImportConflicts.OverwriteAll, dryRun: false);
        Assert.Equal(Xurrent, ((Template)into.Children[0]).Paste);
    }

    [Fact]
    public void Sync_copies_carry_the_profile_both_ways()
    {
        var sid = Guid.NewGuid();
        var cached = T("Mail", new PasteChoice(PasteMode.HTML));
        cached.SyncId = sid;
        var target = new Folder { Children = { cached } };
        var file = T("Mail", Xurrent, Newer);
        file.Id = sid;

        SyncEngine.Merge(target, new Folder { Id = Guid.Empty, Title = "Root", LastChange = Older, Children = { file } }, "S", Guid.NewGuid(), allowSave: true);
        Assert.Equal(Xurrent, cached.Paste);

        var fileTree = DataNode.BuildFileTree(new Folder { SyncId = Guid.Empty, Children = { T("Out", Xurrent) } });
        Assert.Equal(Xurrent, ((Template)fileTree.Children[0]).Paste);
    }

    [Fact]
    public void The_sync_merge_takes_the_three_fields_as_one()
    {
        var sid = Guid.NewGuid();
        Template Run(PasteChoice synced, PasteChoice cachedPaste, string cachedChange, PasteChoice filePaste, string fileChange)
        {
            var cached = T("Mail", cachedPaste, cachedChange);
            cached.Id = Guid.NewGuid();
            cached.SyncId = sid;
            var file = T("Mail", filePaste, fileChange);
            file.Id = sid;
            var last = T("Mail", synced);
            last.Id = sid;
            var target = new Folder { Children = { cached } };
            SyncEngine.Merge(target, new Folder { Id = Guid.Empty, Title = "Root", LastChange = Older, Children = { file } }, "S", Guid.NewGuid(), true,
                lastSynced: new Dictionary<Guid, BaseItem> { [sid] = last });
            return cached;
        }

        var html = new PasteChoice(PasteMode.HTML);
        var tool = PasteChoice.For("my.tool", ProfileIds.Markdown);
        Assert.Equal(Xurrent, Run(html, html, Newer, Xurrent, "20260301120000").Paste);             // changed in the file only
        Assert.Equal(Xurrent, Run(html, Xurrent, "20260301120000", html, Newer).Paste);             // changed here only
        Assert.Equal(tool, Run(html, Xurrent, "20260301120000", tool, Newer).Paste);                 // both: the newer
        Assert.Equal(tool, Run(Xurrent, Xurrent, Newer, tool, "20260301120000").Paste);              // same mode, other profile
    }

    [Fact]
    public void Duplicates_translated_copies_and_drafts_carry_the_profile()
    {
        var mail = T("Mail", Xurrent);
        Assert.Equal(Xurrent, ((Template)mail.DuplicateAs("Mail copy")).Paste);
        Assert.Equal(Xurrent, TranslatedCopy.Of(mail, "Mail (DE)", "<p>Hallo</p>", "en", "de").Paste);

        var unedited = ItemDraft.For(T("Mail", Xurrent));
        Assert.Equal(Xurrent, ((Template)unedited.Edited).Paste);
        Assert.False(unedited.IsDirty);

        var draft = ItemDraft.For(T("Note", new PasteChoice(PasteMode.HTML)));
        Assert.Equal(new PasteChoice(PasteMode.HTML), ((Template)draft.Edited).Paste);
        ((Template)draft.Edited).Paste = Xurrent;
        Assert.True(draft.IsDirty);
        Assert.Equal(Xurrent, ((Template)draft.RebaseOnto(draft.Original).Edited).Paste);
        draft.Commit();
        Assert.Equal(Xurrent, ((Template)draft.Original).Paste);
    }
}
