using TextTemplateManager.Data;
using TextTemplateManager.Services.Platform;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>TTM 2 never keeps its live data in the 1.x folder, which it only ever reads: a dev run (no package
/// identity, as in this test host) gets its own folder, and TTM_DATA_DIR still wins over both.</summary>
public class AppEnvironmentTests
{
    [Fact]
    public void A_dev_run_is_unpackaged_and_keeps_its_data_apart_from_1x()
    {
        var environment = AppEnvironment.Detect();

        Assert.False(environment.IsPackaged);
        Assert.EndsWith(Path.Combine("Marflow Software", "TextTemplateManager 2 Dev"), environment.DataDirectory);
        Assert.NotEqual(
            Path.GetFullPath(AppEnvironment.LegacyDataDirectory).TrimEnd('\\'),
            Path.GetFullPath(environment.DataDirectory).TrimEnd('\\'),
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_dev_run_cannot_start_with_windows_and_was_not_started_by_it()
    {
        var environment = new AppEnvironment.Unpackaged();

        Assert.False(environment.IsAutostartLaunch);
        Assert.Null(environment.OpenedFile);
        Assert.Equal(AutostartState.NotAvailable, await environment.GetAutostartAsync());
        Assert.Equal(AutostartState.NotAvailable, await environment.SetAutostartAsync(true));
    }

    [Fact]
    public void An_opened_file_is_the_first_existing_ttmdata()
    {
        string dir = TestEnvironment.NewScratchDir();
        string existing = Path.Combine(dir, "team.TTMDATA");
        File.WriteAllText(existing, "{}");
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "");

        Assert.Equal(existing, AppEnvironment.FirstOpenableFile(new[]
        {
            "--hidden", Path.Combine(dir, "notes.txt"), Path.Combine(dir, "missing.ttmdata"), existing,
        }));
        Assert.Null(AppEnvironment.FirstOpenableFile(new[] { Path.Combine(dir, "missing.ttmdata"), "a\0b.ttmdata" }));
    }

    [Fact]
    public void A_paste_profile_opens_too_and_other_files_do_not()
    {
        string dir = TestEnvironment.NewScratchDir();
        string profile = Path.Combine(dir, "notes.TTMPROFILE");
        File.WriteAllText(profile, "");
        File.WriteAllText(Path.Combine(dir, "notes.zip"), "");

        Assert.Equal(profile, AppEnvironment.FirstOpenableFile(new[] { Path.Combine(dir, "notes.zip"), profile }));
        var args = AppEnvironment.SplitCommandLine($@"""C:\x\ttm.exe"" ""{profile}""");
        Assert.Equal(new LaunchRequest(false, profile), AppEnvironment.FromArguments(args, hiddenFlag: false));
    }

    [Fact]
    public void Default_apps_opens_on_the_apps_own_page_when_packaged()
    {
        Assert.Equal("ms-settings:defaultapps?registeredAUMID=MarflowSoftware.TextTemplateManager_eb1r5ey0kd4ny%21App",
            TextTemplateManager.Helpers.ExternalLinks.DefaultAppsUri("MarflowSoftware.TextTemplateManager_eb1r5ey0kd4ny!App"));
        Assert.Equal("ms-settings:defaultapps", TextTemplateManager.Helpers.ExternalLinks.DefaultAppsUri(null));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData(@"""C:\Program Files\TTM\ttm.exe"" --hidden", 2)]
    [InlineData(@"--hidden ""C:\My Files\team.ttmdata""", 2)]
    public void A_command_line_splits_like_main_args(string commandLine, int count)
    {
        var args = AppEnvironment.SplitCommandLine(commandLine);

        Assert.Equal(count, args.Length);
        Assert.DoesNotContain(args, a => a.Contains('"'));
    }

    [Fact]
    public void A_redirected_launch_reads_the_file_and_the_hidden_flag_of_dev_runs_only()
    {
        string file = Path.Combine(TestEnvironment.NewScratchDir(), "team.ttmdata");
        File.WriteAllText(file, "{}");
        var args = AppEnvironment.SplitCommandLine($@"""C:\x\ttm.exe"" --hidden ""{file}""");

        Assert.Equal(new LaunchRequest(true, file), AppEnvironment.FromArguments(args, hiddenFlag: true));
        Assert.Equal(new LaunchRequest(false, file), AppEnvironment.FromArguments(args, hiddenFlag: false));
        Assert.Equal(default, AppEnvironment.FromArguments(AppEnvironment.SplitCommandLine(""), hiddenFlag: true));
    }

    [Fact]
    public void The_data_folder_override_wins_for_data_and_backups()
    {
        var storage = StorageService.CreateDefault(new AppEnvironment.Unpackaged());

        Assert.StartsWith(TestEnvironment.DataRoot, storage.GetDataPath(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Path.Combine(TestEnvironment.DataRoot, "Backups"), storage.BackupDirectory, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Dev_run_backups_go_to_documents_apart_from_the_installed_apps()
    {
        var environment = new AppEnvironment.Unpackaged();

        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TextTemplateManager", "Backups (Dev)"),
            environment.BackupDirectory);
    }
}
