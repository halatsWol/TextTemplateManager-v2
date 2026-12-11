using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TextTemplateManager.Common;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Helpers;
using TextTemplateManager.Services.Pasting;
using Windows.Storage.Pickers;

namespace TextTemplateManager;

/// <summary>A profile in Settings ▸ Paste profiles: an installed one, or one that doesn't load with the reason.</summary>
public sealed class PasteProfileRow(string id, string name, string detail, bool custom, bool canExport)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Detail { get; } = detail;
    public bool Custom { get; } = custom;

    public Visibility ExportVisibility { get; } = canExport ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CustomVisibility => Custom ? Visibility.Visible : Visibility.Collapsed;

    public string ExportText => Loc.Get("PasteProfiles_ExportButton");
    public string EditText => Loc.Get("PasteProfiles_EditButton");
    public string RemoveText => Loc.Get("PasteProfiles_RemoveButton");
    public string ExportName => Loc.Format("PasteProfiles_ExportName", Name);
    public string EditName => Loc.Format("PasteProfiles_EditName", Name);
    public string RemoveName => Loc.Format("PasteProfiles_RemoveName", Name);
}

/// <summary>Settings ▸ Paste profiles: the official profiles and the user's own, with import, export, edit and
/// removal. Every change reloads the profiles pastes use.</summary>
public sealed partial class PasteProfilesSettingsPage : Page
{
    private ProfileLibrary? _library;

    public PasteProfilesSettingsPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _library = PasteService.Library;
        ImportButton.IsEnabled = _library != null;
        BuildRows();
    }

    private void BuildRows()
    {
        var set = PasteService.Profiles;
        var official = set.All.Where(p => !set.IsCustom(p.Id)).Select(p => Row(set, p, custom: false))
            .Concat((_library?.BrokenOfficial ?? []).Select(b => Broken(b, custom: false)));
        var custom = set.All.Where(p => set.IsCustom(p.Id)).Select(p => Row(set, p, custom: true))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Concat((_library?.BrokenCustom ?? []).Select(b => Broken(b, custom: true)))
            .ToList();
        OfficialList.ItemsSource = official.ToList();
        CustomList.ItemsSource = custom;
        NoCustomText.Text = Loc.Get("PasteProfiles_NoCustom");
        NoCustomText.Visibility = custom.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private PasteProfileRow Row(ProfileSet set, PasteProfile p, bool custom)
    {
        string detail = Loc.Format("PasteProfiles_RowDetail", p.Id, p.Version);
        if (p.Targets.Count > 0) detail += "\n" + Loc.Format("PasteProfiles_RowTargets", string.Join(", ", p.Targets));
        return new(p.Id, PasteOptions.Name(set, p.Id), detail, custom, canExport: true);
    }

    private static PasteProfileRow Broken(ProfileLoadResult result, bool custom) =>
        new(result.Id ?? "", result.Id ?? "", Loc.Format("PasteProfiles_RowBroken", string.Join("; ", result.Errors)), custom, canExport: false);

    // An installed package as it is (an official one with its signature); a bundled one that isn't installed from the app.
    private ProfilePackage? PackageOf(PasteProfileRow row)
    {
        if (_library is not { } library) return null;
        if (row.Custom) return library.Custom.Package(row.Id);
        return library.Official.Package(row.Id)
            ?? (ProfileIds.IsCore(row.Id) ? CoreProfiles.Package(row.Id)
            : OfficialProfiles.Bundled.Contains(row.Id) ? OfficialProfiles.Package(row.Id) : null);
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (_library is not { } library) return;
        var picker = new FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        picker.FileTypeFilter.Add(ProfilePackage.FileExtension);
        if ((await picker.PickSingleFileAsync())?.Path is not { } path) return;

        string file = Path.GetFileName(path);
        var installed = PasteService.Profiles;
        ImportPlan plan;
        try { plan = await Task.Run(() => { using var stream = File.OpenRead(path); return library.Importer.Check(stream, installed); }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_ImportFailed", file, ex.Message));
            return;
        }
        if (plan.Result.Profile is not { } profile)
        {
            ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_ImportFailed", file, string.Join("; ", plan.Result.Errors)));
            return;
        }

        string? newId = null;
        switch (plan.Action)
        {
            case ImportAction.Skip:
                ShowInfo(InfoBarSeverity.Informational, Loc.Format("PasteProfiles_AlreadyInstalled", profile.Name, profile.Version));
                return;
            case ImportAction.Downgrade:
                if (await AskAsync(Loc.Get("PasteProfiles_DowngradeTitle"),
                        Loc.Format("PasteProfiles_DowngradeText", profile.Name, plan.Installed!.Version, profile.Version),
                        Loc.Get("PasteProfiles_DowngradeButton")) != ContentDialogResult.Primary) return;
                break;
            case ImportAction.Conflict:
                var answer = await AskAsync(Loc.Format("PasteProfiles_ConflictTitle", profile.Name, profile.Version), Loc.Get("PasteProfiles_ConflictText"),
                    Loc.Get("PasteProfiles_ReplaceButton"), Loc.Get("PasteProfiles_CopyButton"), Loc.Get("PasteProfiles_KeepButton"));
                if (answer == ContentDialogResult.Secondary && await AskIdAsync(FreeId(profile.Id, installed)) is { } id) newId = id;
                else if (answer != ContentDialogResult.Primary) return;
                break;
        }

        var result = library.Importer.Apply(plan, installed, newId);
        if (!result.Success)
        {
            ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_ImportFailed", file, string.Join("; ", result.Errors)));
            return;
        }
        PasteService.ReloadProfiles();
        BuildRows();

        var tests = plan.Package!.TestCount > 0 ? plan.Package.RunTests(result.Profile!, PasteService.Profiles) : null;
        if (tests is null) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_Imported", result.Profile!.Name, result.Profile.Version));
        else if (tests.Count == 0) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_ImportedTests", result.Profile!.Name, result.Profile.Version, plan.Package.TestCount));
        else ShowInfo(InfoBarSeverity.Warning, Loc.Format("PasteProfiles_ImportedTestsFailed", result.Profile!.Name, result.Profile.Version, string.Join("\n", tests)));
    }

    // The id with -2, -3 ... until it isn't taken.
    private string FreeId(string id, ProfileSet installed)
    {
        for (int n = 2; ; n++)
        {
            string candidate = $"{id}-{n}";
            if (!installed.Contains(candidate) && _library?.Custom.Load(candidate) is null) return candidate;
        }
    }

    private async Task<string?> AskIdAsync(string suggested)
    {
        var box = new TextBox { Text = suggested };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, Loc.Get("PasteProfiles_CopyTitle"));
        var dialog = new ContentDialog
        {
            Title = Loc.Get("PasteProfiles_CopyTitle"),
            Content = new StackPanel
            {
                Spacing = 8,
                Children = { new TextBlock { Text = Loc.Get("PasteProfiles_CopyText"), TextWrapping = TextWrapping.Wrap }, box },
            },
            PrimaryButtonText = Loc.Get("PasteProfiles_CopyImportButton"),
            CloseButtonText = Loc.Get("Common_CancelButton"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
        };
        try { return await dialog.ShowAsync() == ContentDialogResult.Primary ? box.Text.Trim() : null; }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private async Task<ContentDialogResult> AskAsync(string title, string text, string primary, string? secondary = null, string? close = null)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = primary,
            CloseButtonText = close ?? Loc.Get("Common_CancelButton"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        if (secondary != null) dialog.SecondaryButtonText = secondary;
        try { return await dialog.ShowAsync(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { return ContentDialogResult.None; }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PasteProfileRow row || PackageOf(row) is not { } package) return;
        var picker = new FileSavePicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
        picker.FileTypeChoices.Add(Loc.Get("PasteProfiles_FileType"), new List<string> { ProfilePackage.FileExtension });
        picker.SuggestedFileName = row.Id;
        if ((await picker.PickSaveFileAsync())?.Path is not { } path) return;

        string? problem = await Task.Run(() =>
        {
            try
            {
                using var stream = File.Create(path);
                package.WriteZip(stream);
                return null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
        });
        if (problem == null) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_Exported", path));
        else ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_ExportFailed", problem));
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PasteProfileRow row || _library is not { } library) return;
        string file = Path.Combine(library.CustomDirectory, row.Id, ProfilePackage.ProfileFile);
        try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_EditFailed", ex.Message));
        }
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PasteProfileRow row || _library is not { } library) return;
        if (await AskAsync(Loc.Format("PasteProfiles_RemoveTitle", row.Name), Loc.Get("PasteProfiles_RemoveText"),
                Loc.Get("PasteProfiles_RemoveButton")) != ContentDialogResult.Primary) return;
        if (!library.Custom.Remove(row.Id)) ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_RemoveFailed", row.Name));
        else Info.IsOpen = false;
        PasteService.ReloadProfiles();
        BuildRows();
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        PasteService.ReloadProfiles();
        BuildRows();
        ShowInfo(InfoBarSeverity.Success, Loc.Get("PasteProfiles_Reloaded"));
    }

    private void ShowInfo(InfoBarSeverity severity, string message)
    {
        Info.Severity = severity;
        Info.Message = message;
        Info.IsOpen = true;
    }
}
