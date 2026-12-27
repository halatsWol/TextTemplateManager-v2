using TextTemplateManager.Common;
using TextTemplateManager.Data;
using TextTemplateManager.Models;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>Persistence behaviour that other features quietly depend on: the skip-if-unchanged rule that
/// keeps cloud-synced files from churning into conflict copies, the per-path write lock, and the
/// write-activity signals that tell when the files are safe to copy or the process safe to end.</summary>
public class StorageServiceTests
{
    private readonly StorageService _storage = new(TestEnvironment.NewScratchDir());

    /// <summary>Ids are normally random per instance, which would make two logically identical trees
    /// serialise differently and defeat the skip-if-unchanged check. Deriving them from the title keeps
    /// the fixture stable across calls — matching production, where the same objects are reused.</summary>
    private static Guid StableId(string seed) =>
        new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(seed)));

    private static Folder Tree(string title, params string[] templateTitles)
    {
        var root = new Folder { Id = StableId(title), Title = title, LastChange = "20260101120000" };
        foreach (var t in templateTitles)
            root.Children.Add(new Template
            {
                Id = StableId(t),
                Title = t,
                Content = $"<p>{t}</p>",
                LastChange = "20260101120000",
            });
        return root;
    }

    [Fact]
    public async Task Only_saves_that_change_a_file_count_as_writes()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "data.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));
        long afterFirst = _storage.WriteCount;

        await _storage.SaveAsync(path, Tree("Root", "Alpha"));
        Assert.Equal(afterFirst, _storage.WriteCount);

        await _storage.SaveAsync(path, Tree("Root", "Alpha", "Beta"));
        await _storage.SaveSettingsAsync(new AppSettings());
        Assert.Equal(afterFirst + 2, _storage.WriteCount);
    }

    // ---- round trip ----

    [Fact]
    public async Task Saved_tree_reloads_with_its_structure_intact()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "data.ttmdata");

        await _storage.SaveAsync(path, Tree("Root", "Alpha", "Beta"));
        var loaded = await StorageService.LoadRootAsync(path);

        Assert.NotNull(loaded);
        Assert.Equal("Root", loaded!.Title);
        Assert.Equal(new[] { "Alpha", "Beta" }, loaded.Children.Select(c => c.Title));
        Assert.Equal("<p>Alpha</p>", Assert.IsType<Template>(loaded.Children[0]).Content);
    }

    [Fact]
    public async Task Loading_a_file_that_does_not_exist_returns_null()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "absent.ttmdata");

        Assert.Null(await StorageService.LoadRootAsync(path));
    }

    [Fact]
    public async Task Loading_a_corrupt_file_returns_null_rather_than_throwing()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "corrupt.ttmdata");
        await File.WriteAllTextAsync(path, "{ not json at all");

        Assert.Null(await StorageService.LoadRootAsync(path));
    }

    // ---- the app's own files: never overwrite one that couldn't be read ----

    [Theory]
    [InlineData("{ not json at all")]
    [InlineData("")]        // truncated to nothing
    [InlineData("null")]
    public async Task An_unreadable_own_file_is_moved_aside_and_reported(string content)
    {
        string dir = TestEnvironment.NewScratchDir();
        string path = Path.Combine(dir, "data.ttmdata");
        await File.WriteAllTextAsync(path, content);
        _storage.TakeUnreadableFiles();

        var loaded = await _storage.LoadOwnFileAsync<Folder>(path);

        Assert.Null(loaded);
        Assert.False(File.Exists(path));
        var report = Assert.Single(_storage.TakeUnreadableFiles());
        Assert.Equal(path, report.Path);
        Assert.NotNull(report.KeptAs);
        Assert.Equal(content, await File.ReadAllTextAsync(report.KeptAs!));
    }

    [Fact]
    public async Task A_missing_own_file_is_not_reported()
    {
        _storage.TakeUnreadableFiles();

        Assert.Null(await _storage.LoadOwnFileAsync<Folder>(
            Path.Combine(TestEnvironment.NewScratchDir(), "absent.ttmdata")));
        Assert.Empty(_storage.TakeUnreadableFiles());
    }

    [Fact]
    public async Task A_readable_own_file_loads_normally()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "data.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));
        _storage.TakeUnreadableFiles();

        var loaded = await _storage.LoadOwnFileAsync<Folder>(path);

        Assert.Equal("Alpha", Assert.Single(loaded!.Children).Title);
        Assert.Empty(_storage.TakeUnreadableFiles());
    }

    [Fact]
    public async Task An_own_file_that_can_be_neither_read_nor_moved_is_never_overwritten()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "data.ttmdata");
        await File.WriteAllTextAsync(path, "original");
        _storage.TakeUnreadableFiles();

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Null(await _storage.LoadOwnFileAsync<Folder>(path));

        var report = Assert.Single(_storage.TakeUnreadableFiles());
        Assert.Null(report.KeptAs);
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));
        Assert.Equal("original", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task A_sync_file_read_tells_a_locked_file_from_one_that_does_not_load()
    {
        string dir = TestEnvironment.NewScratchDir();
        string good = Path.Combine(dir, "good.ttmdata"), broken = Path.Combine(dir, "broken.ttmdata");
        await _storage.SaveSharedAsync(good, Tree("Root", "Alpha"));
        await File.WriteAllTextAsync(broken, "{ not json");

        var read = await StorageService.ReadRootSharedAsync(good);
        Assert.Equal((true, false), (read.Root != null, read.Locked));
        Assert.Equal(new StorageService.SharedRead(null, false), await StorageService.ReadRootSharedAsync(broken));
        Assert.Equal(new StorageService.SharedRead(null, false), await StorageService.ReadRootSharedAsync(Path.Combine(dir, "missing.ttmdata")));
        using (new FileStream(good, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(new StorageService.SharedRead(null, true), await StorageService.ReadRootSharedAsync(good));
    }

    // Long enough that the first attempt has failed.
    private static async Task UntilRetryingAsync(string path, Task save)
    {
        while (!File.Exists(path + ".tmp") && !save.IsCompleted) await Task.Delay(5);
        await Task.Delay(150);
    }

    [Fact]
    public async Task A_sync_file_another_program_has_open_is_written_once_it_is_free()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "team.ttmdata");
        await _storage.SaveSharedAsync(path, Tree("Root", "Alpha"));

        Task<StorageService.SharedWrite> save;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            save = _storage.SaveSharedIfUnchangedAsync(path, Tree("Root", "Beta"), StorageService.LastWriteUtc(path));
            await UntilRetryingAsync(path, save);
            Assert.False(save.IsCompleted);
        }

        var result = await save;
        Assert.Null(result.Problem);
        Assert.Equal(StorageService.LastWriteUtc(path), result.SeenWriteUtc);
        Assert.Contains("Beta", await File.ReadAllTextAsync(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public async Task A_sync_file_changed_by_the_program_that_had_it_open_is_left_alone()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "team.ttmdata");
        await _storage.SaveSharedAsync(path, Tree("Root", "Alpha"));

        Task<StorageService.SharedWrite> save;
        using (var other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            save = _storage.SaveSharedIfUnchangedAsync(path, Tree("Root", "Beta"), StorageService.LastWriteUtc(path));
            await UntilRetryingAsync(path, save);
            Assert.False(save.IsCompleted);
            other.SetLength(0);
            other.Write("changed elsewhere"u8);
        }

        Assert.Equal(new StorageService.SharedWrite(null, null), await save);
        Assert.Equal("changed elsewhere", await File.ReadAllTextAsync(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public async Task A_sync_file_that_stays_open_elsewhere_reports_why_and_keeps_its_content()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "team.ttmdata");
        await _storage.SaveSharedAsync(path, Tree("Root", "Alpha"));
        string before = await File.ReadAllTextAsync(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            Assert.NotNull(await _storage.SaveSharedAsync(path, Tree("Root", "Beta")));

        Assert.Equal(before, await File.ReadAllTextAsync(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Theory]
    [InlineData(FileShare.ReadWrite)]
    [InlineData(FileShare.None)]
    public async Task The_templates_file_another_program_has_open_is_written_once_it_is_free(FileShare share)
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "data.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));

        Task save;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, share))
        {
            save = _storage.SaveAsync(path, Tree("Root", "Beta"));
            await UntilRetryingAsync(path, save);
            Assert.False(save.IsCompleted);
        }

        await save;
        Assert.Contains("Beta", await File.ReadAllTextAsync(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public async Task Settings_files_another_program_has_open_are_written_once_they_are_free()
    {
        var storage = new StorageService(TestEnvironment.NewScratchDir());
        await storage.SaveSettingsAsync(new AppSettings());
        await storage.SaveSyncSettingsAsync(new SyncSettings());

        Task settings, sync;
        using (new FileStream(storage.GetSettingsPath(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (new FileStream(storage.GetSyncSettingsPath(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            settings = storage.SaveSettingsAsync(new AppSettings { TutorialOfferDone = true });
            sync = storage.SaveSyncSettingsAsync(new SyncSettings { Separator = "+" });
            await UntilRetryingAsync(storage.GetSettingsPath(), settings);
            Assert.False(settings.IsCompleted);
            Assert.False(sync.IsCompleted);
        }

        await Task.WhenAll(settings, sync);
        Assert.True((await storage.LoadSettingsAsync()).TutorialOfferDone);
        Assert.Equal("+", (await storage.LoadSyncSettingsAsync()).Separator);
    }

    [Fact]
    public async Task The_templates_file_that_stays_open_elsewhere_fails_the_save_and_keeps_its_content()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "data.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));
        string before = await File.ReadAllTextAsync(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _storage.SaveAsync(path, Tree("Root", "Beta")));

        Assert.Equal(before, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task A_sync_file_that_cannot_be_written_reports_why_and_leaves_no_temp_file()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "team.ttmdata");
        Assert.Null(await _storage.SaveSharedAsync(path, Tree("Root", "Alpha")));
        string before = await File.ReadAllTextAsync(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Assert.NotNull(await _storage.SaveSharedAsync(path, Tree("Root", "Beta")));
            Assert.Equal(before, await File.ReadAllTextAsync(path));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally { File.SetAttributes(path, FileAttributes.Normal); }

        Assert.Null(await _storage.SaveSharedAsync(path, Tree("Root", "Beta")));
        Assert.Contains("Beta", await File.ReadAllTextAsync(path));
    }

    // A restored source can point at any file; saving leaves one alone that isn't a sync file by name.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_sync_source_never_writes_a_file_with_another_name(bool exists)
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "settings.json");
        if (exists) await File.WriteAllTextAsync(path, "{}");

        Assert.NotNull(await _storage.SaveSharedAsync(path, Tree("Root", "Alpha")));
        Assert.NotNull((await _storage.SaveSharedIfUnchangedAsync(path, Tree("Root", "Alpha"), StorageService.LastWriteUtc(path))).Problem);

        Assert.Equal(exists ? "{}" : null, exists ? await File.ReadAllTextAsync(path) : null);
        Assert.Equal(exists, File.Exists(path));
    }

    [Fact]
    public async Task Unreadable_settings_fall_back_to_defaults_but_keep_the_original()
    {
        string path = _storage.GetSettingsPath();
        await File.WriteAllTextAsync(path, "{ \"PasteWindowHotkey\": ");
        _storage.TakeUnreadableFiles();

        var settings = await _storage.LoadSettingsAsync();

        Assert.Equal(new AppSettings().PasteWindowHotkey, settings.PasteWindowHotkey);
        var report = Assert.Single(_storage.TakeUnreadableFiles());
        Assert.Equal("{ \"PasteWindowHotkey\": ", await File.ReadAllTextAsync(report.KeptAs!));
    }

    [Fact]
    public async Task Settings_with_removed_update_fields_still_load()
    {
        // Settings written by a build that still had the in-app updater.
        string path = _storage.GetSettingsPath();
        await File.WriteAllTextAsync(path,
            "{ \"AutoCheckUpdates\": false, \"AutoInstallUpdates\": true, \"ShowUpdateNotifications\": false, " +
            "\"AllowBetaUpdates\": true, \"PasteWindowHotkey\": \"Ctrl+Alt+Q\" }");
        _storage.TakeUnreadableFiles();

        var settings = await _storage.LoadSettingsAsync();

        Assert.Equal("Ctrl+Alt+Q", settings.PasteWindowHotkey);
        Assert.Empty(_storage.TakeUnreadableFiles());
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Settings_with_the_removed_keep_updating_switch_still_load()
    {
        // 2.2.x had a separate "Keep updating when automatic Store updates are off".
        await File.WriteAllTextAsync(_storage.GetSettingsPath(),
            "{ \"KeepUpdatingDespiteStorePolicy\": true, \"NoAutomaticUpdates\": true, \"PasteWindowHotkey\": \"Ctrl+Alt+Q\" }");
        _storage.TakeUnreadableFiles();

        var settings = await _storage.LoadSettingsAsync();

        Assert.Equal(("Ctrl+Alt+Q", true), (settings.PasteWindowHotkey, settings.NoAutomaticUpdates));
        Assert.Empty(_storage.TakeUnreadableFiles());
    }

    // ---- the anti-churn rule ----

    [Fact]
    public async Task Rewriting_identical_content_leaves_the_file_untouched()
    {
        // The fix behind the OneDrive conflict copies: an unchanged save must not bump the modified time,
        // or every device rewrites the shared file on load and they fight each other.
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "shared.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));
        var before = File.GetLastWriteTimeUtc(path);

        await Task.Delay(50);
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));

        Assert.Equal(before, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task Changed_content_does_rewrite_the_file()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "shared.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));

        await _storage.SaveAsync(path, Tree("Root", "Alpha", "Beta"));
        var loaded = await StorageService.LoadRootAsync(path);

        Assert.Equal(2, loaded!.Children.Count);
    }

    [Fact]
    public async Task Shared_save_applies_the_same_skip_if_unchanged_rule()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "sync.ttmdata");
        await _storage.SaveSharedAsync(path, Tree("Root", "Alpha"));
        var before = File.GetLastWriteTimeUtc(path);

        await Task.Delay(50);
        await _storage.SaveSharedAsync(path, Tree("Root", "Alpha"));

        Assert.Equal(before, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public async Task Shared_save_leaves_no_temp_file_behind()
    {
        string dir = TestEnvironment.NewScratchDir();
        await _storage.SaveSharedAsync(Path.Combine(dir, "sync.ttmdata"), Tree("Root", "Alpha"));

        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    // ---- atomic writes ----

    [Fact]
    public async Task A_failed_write_leaves_the_previous_file_intact()
    {
        // The temp file can't be created (a folder occupies its name), so the write fails before the
        // swap: the existing file must still hold the last good content, not a truncated one.
        string dir = TestEnvironment.NewScratchDir();
        string path = Path.Combine(dir, "data.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));
        Directory.CreateDirectory(path + ".tmp");

        await Assert.ThrowsAnyAsync<Exception>(() => _storage.SaveAsync(path, Tree("Root", "Alpha", "Beta")));

        var loaded = await StorageService.LoadRootAsync(path);
        Assert.Equal(new[] { "Alpha" }, loaded!.Children.Select(c => c.Title));
    }

    [Fact]
    public async Task A_temp_file_left_by_an_interrupted_write_is_replaced_on_the_next_save()
    {
        string dir = TestEnvironment.NewScratchDir();
        string path = Path.Combine(dir, "data.ttmdata");
        await File.WriteAllTextAsync(path + ".tmp", "{ half written");

        await _storage.SaveAsync(path, Tree("Root", "Alpha"));

        Assert.NotNull(await StorageService.LoadRootAsync(path));
        Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
    }

    [Fact]
    public async Task Start_hidden_is_on_unless_a_settings_file_turns_it_off()
    {
        Assert.True(new AppSettings().StartHidden);

        await File.WriteAllTextAsync(_storage.GetSettingsPath(), "{ \"PasteWindowHotkey\": \"Ctrl+Alt+Q\" }");
        Assert.True((await _storage.LoadSettingsAsync()).StartHidden);   // older file without the key

        await File.WriteAllTextAsync(_storage.GetSettingsPath(), "{ \"StartHidden\": false }");
        Assert.False((await _storage.LoadSettingsAsync()).StartHidden);
    }

    [Fact]
    public async Task Settings_are_written_atomically_and_reload()
    {
        var settings = new AppSettings { PasteWindowHotkey = "Ctrl+Alt+Q", BrowserConnectorPort = 50123 };

        await _storage.SaveSettingsAsync(settings);
        var loaded = await _storage.LoadSettingsAsync();

        Assert.Equal("Ctrl+Alt+Q", loaded.PasteWindowHotkey);
        Assert.Equal(50123, loaded.BrowserConnectorPort);
        Assert.False(File.Exists(_storage.GetSettingsPath() + ".tmp"));
    }

    [Fact]
    public async Task A_failed_settings_write_keeps_the_previous_settings()
    {
        await _storage.SaveSettingsAsync(new AppSettings { PasteWindowHotkey = "Ctrl+Alt+K" });
        string tmp = _storage.GetSettingsPath() + ".tmp";
        Directory.CreateDirectory(tmp);
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(
                () => _storage.SaveSettingsAsync(new AppSettings { PasteWindowHotkey = "Ctrl+Alt+L" }));

            Assert.Equal("Ctrl+Alt+K", (await _storage.LoadSettingsAsync()).PasteWindowHotkey);
        }
        finally { Directory.Delete(tmp); }
    }

    [Fact]
    public async Task Sync_settings_are_written_atomically_and_reload()
    {
        var sync = new SyncSettings { Separator = "." };
        sync.Sources.Add(new SyncSource { Name = "Team", Path = @"C:\shared\team.ttmdata", IsActive = true });

        await _storage.SaveSyncSettingsAsync(sync);
        var loaded = await _storage.LoadSyncSettingsAsync();

        Assert.Equal(".", loaded.Separator);
        Assert.Equal("Team", Assert.Single(loaded.Sources).Name);
        Assert.False(File.Exists(_storage.GetSyncSettingsPath() + ".tmp"));
    }

    [Fact]
    public async Task The_suffix_switch_is_written_after_the_separator_only_while_on()
    {
        await _storage.SaveSyncSettingsAsync(new SyncSettings { Separator = ".", PrefixAsSuffix = true });
        string json = await File.ReadAllTextAsync(_storage.GetSyncSettingsPath());

        Assert.Matches(@"""Separator"": ""\."",\s+""PrefixAsSuffix"": true\s*}\s*$", json);
        Assert.True((await _storage.LoadSyncSettingsAsync()).PrefixAsSuffix);

        await _storage.SaveSyncSettingsAsync(new SyncSettings());
        Assert.DoesNotContain("PrefixAsSuffix", await File.ReadAllTextAsync(_storage.GetSyncSettingsPath()));
    }

    [Fact]
    public async Task A_folders_paste_mode_is_written_only_while_set()
    {
        var settings = new SyncSettings();
        settings.Sources.Add(new SyncSource { Name = "Team", DefaultPasteMode = PasteMode.RTF });
        await _storage.SaveSyncSettingsAsync(settings);

        Assert.Equal(PasteMode.RTF, Assert.Single((await _storage.LoadSyncSettingsAsync()).Sources).DefaultPasteMode);

        settings.Sources[0].DefaultPasteMode = null;
        await _storage.SaveSyncSettingsAsync(settings);

        Assert.DoesNotContain("DefaultPasteMode", await File.ReadAllTextAsync(_storage.GetSyncSettingsPath()));
        Assert.Null(Assert.Single((await _storage.LoadSyncSettingsAsync()).Sources).DefaultPasteMode);
    }

    // ---- concurrency ----

    [Fact]
    public async Task Concurrent_saves_to_one_path_do_not_collide()
    {
        // Without the per-path lock these overlap and trip ERROR_SHARING_VIOLATION.
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "contended.ttmdata");

        await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(i => _storage.SaveAsync(path, Tree("Root", $"Item{i}"))));

        Assert.NotNull(await StorageService.LoadRootAsync(path));
    }

    // ---- write-activity signals ----

    [Fact]
    public async Task No_writes_means_quiet_and_nothing_in_flight()
    {
        await Task.Delay(2100);   // outlast the default quiet window

        Assert.False(_storage.WritesInFlight);
        Assert.True(_storage.WritesQuiet());
    }

    [Fact]
    public async Task A_write_is_visible_as_in_flight_while_it_runs()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "busy.ttmdata");
        bool sawInFlight = false;

        var writes = Task.WhenAll(Enumerable.Range(0, 40)
            .Select(i => _storage.SaveAsync(path, Tree("Root", $"Item{i}"))));
        while (!writes.IsCompleted)
        {
            if (_storage.WritesInFlight) { sawInFlight = true; break; }
            await Task.Yield();
        }
        await writes;

        Assert.True(sawInFlight, "a burst of saves never reported WritesInFlight");
    }

    [Fact]
    public async Task A_just_finished_write_is_not_yet_quiet()
    {
        // The distinction that matters: the sync poll writes with no user input, so "idle" alone is not
        // enough to declare it safe to end the process — recent write activity has to count too.
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "recent.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));

        Assert.False(_storage.WritesQuiet(2000));
        Assert.False(_storage.WritesInFlight);   // finished, but still too recent to be quiet
    }

    [Fact]
    public async Task Quiet_returns_once_the_window_elapses()
    {
        string path = Path.Combine(TestEnvironment.NewScratchDir(), "settling.ttmdata");
        await _storage.SaveAsync(path, Tree("Root", "Alpha"));

        await Task.Delay(250);

        Assert.False(_storage.WritesQuiet(2000));   // still inside a long window
        Assert.True(_storage.WritesQuiet(100));     // but past a short one
    }
}
