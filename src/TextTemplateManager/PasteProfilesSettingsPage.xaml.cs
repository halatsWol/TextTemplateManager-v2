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
using TextTemplateManager.Models;
using TextTemplateManager.Services.Pasting;
using TextTemplateManager.Services.Translation;
using Microsoft.Windows.Storage.Pickers;

namespace TextTemplateManager;

/// <summary>Opens Settings ▸ Paste profiles and imports <paramref name="Path"/> (a .ttmprofile opened in Explorer).</summary>
public sealed record PasteProfileImportRequest(string Path);

/// <summary>A profile in Settings ▸ Paste profiles: an installed one, one that doesn't load with the reason, or one the
/// catalog offers. <paramref name="switchTo"/> is the kept previous version of an official one, <paramref name="offer"/>
/// what the catalog has for it.</summary>
public sealed class PasteProfileRow(string id, string name, string detail, bool custom, bool canExport, bool canDuplicate = false,
    bool canRemove = false, bool canReset = false, string? switchTo = null, ProfileOffer? offer = null)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string Detail { get; } = detail;
    public bool Custom { get; } = custom;

    public Visibility ExportVisibility { get; } = canExport ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CustomVisibility => Custom ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DuplicateVisibility { get; } = canDuplicate ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RemoveVisibility { get; } = canRemove ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ResetVisibility { get; } = canReset ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SwitchVisibility { get; } = switchTo != null ? Visibility.Visible : Visibility.Collapsed;
    public string? SwitchTo { get; } = switchTo;
    public ProfileOffer? Offer { get; } = offer;
    public Visibility UpdateVisibility => Offer?.Installable is not null ? Visibility.Visible : Visibility.Collapsed;

    public string DuplicateText => Loc.Get("PasteProfiles_DuplicateButton");
    public string ExportText => Loc.Get("PasteProfiles_ExportButton");
    public string EditText => Loc.Get("PasteProfiles_EditButton");
    public string RemoveText => Loc.Get("PasteProfiles_RemoveButton");
    public string ResetText => Loc.Get("PasteProfiles_ResetButton");
    public string SwitchText => Loc.Format("PasteProfiles_SwitchButton", SwitchTo ?? "");
    public string DuplicateName => Loc.Format("PasteProfiles_DuplicateName", Name);
    public string ExportName => Loc.Format("PasteProfiles_ExportName", Name);
    public string EditName => Loc.Format("PasteProfiles_EditName", Name);
    public string RemoveName => Loc.Format("PasteProfiles_RemoveName", Name);
    public string ResetName => Loc.Format("PasteProfiles_ResetName", Name);
    public string SwitchName => Loc.Format("PasteProfiles_SwitchName", Name, SwitchTo ?? "");
    public string UpdateText => Offer?.Installed is null ? Loc.Get("PasteProfiles_DownloadButton")
        : Loc.Format("PasteProfiles_UpdateButton", Offer.Installable?.Version.ToString() ?? "");
    public string UpdateName => Offer?.Installed is null ? Loc.Format("PasteProfiles_DownloadName", Name)
        : Loc.Format("PasteProfiles_UpdateName", Name, Offer.Installable?.Version.ToString() ?? "");
}

/// <summary>Settings ▸ Paste profiles: the official profiles with their updates from the catalog, and the user's own,
/// with import, export, edit and removal. Every change reloads the profiles pastes use.</summary>
public sealed partial class PasteProfilesSettingsPage : Page
{
    /// <summary><paramref name="Offline"/>: the guided tour, Check now and downloads are off.</summary>
    public sealed record Parameters(AppSettings Settings, PasteProfileImportRequest? Import, bool Offline);

    private ProfileLibrary? _library;
    private ProfileUpdater? _updater;
    private AppSettings? _settings;
    private bool _offline;
    private bool _downloads = true;

    public PasteProfilesSettingsPage()
    {
        InitializeComponent();
        WebsiteLink.NavigateUri = new Uri(SupportLinks.PasteProfilesUrl);
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var parameters = e.Parameter as Parameters;
        _library = PasteService.Library;
        _updater = PasteService.Updater;
        _settings = parameters?.Settings;
        _offline = parameters?.Offline == true;
        _downloads = _updater?.DownloadsAllowed ?? true;
        ImportButton.IsEnabled = _library != null;
        AutoCheckBox.IsChecked = _settings?.ProfileAutoCheck == true;
        AutoInstallBox.IsChecked = _settings?.ProfileAutoInstall == true;
        // Turned off by policy, the switches keep the user's choice for when the policy goes away, but can't be changed.
        AutoCheckBox.IsEnabled = _settings != null && _downloads;
        AutoInstallBox.IsEnabled = AutoCheckBox.IsChecked == true && _downloads;
        DownloadsPolicyNote.Text = _downloads ? "" : Loc.Get("PasteProfiles_DownloadsOffByPolicy");
        DownloadsPolicyNote.Visibility = _downloads ? Visibility.Collapsed : Visibility.Visible;
        CheckButton.IsEnabled = CanGoOnline;
        ShowLastCheck();
        BuildRows();
        if (parameters?.Import is { } request) _ = ImportAsync(request.Path);
    }

    private bool CanGoOnline => _updater != null && _library != null && !_offline && _downloads;

    private void BuildRows()
    {
        var set = PasteService.Profiles;
        // The catalog kept from earlier checks still counts for revocations, but with downloads off by policy it offers nothing.
        var offers = _library is { } library && _downloads ? ProfileUpdater.Offers(library, set) : [];
        var official = set.All.Where(p => !set.IsCustom(p.Id)).Select(p => Row(set, p, custom: false, offers.FirstOrDefault(o => o.Id == p.Id)))
            .Concat((_library?.BrokenOfficial ?? []).Select(b => Broken(b, custom: false)));
        var available = offers.Where(o => o.Installed is null).Select(Available)
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        AvailableList.ItemsSource = available;
        AvailableHeader.Visibility = AvailableList.Visibility = available.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var custom = set.All.Where(p => set.IsCustom(p.Id)).Select(p => Row(set, p, custom: true))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Concat((_library?.BrokenCustom ?? []).Select(b => Broken(b, custom: true)))
            .ToList();
        OfficialList.ItemsSource = official.ToList();
        CustomList.ItemsSource = custom;
        var mode = CustomMode;
        StarterButton.Visibility = EditHint.Visibility = mode == CustomProfilesMode.Allowed ? Visibility.Visible : Visibility.Collapsed;
        NoCustomText.Text = mode switch
        {
            CustomProfilesMode.Off => Loc.Get("PasteProfiles_CustomOffByPolicy"),
            CustomProfilesMode.KeepInstalled => Loc.Get("PasteProfiles_CustomNoNewByPolicy"),
            _ => Loc.Get("PasteProfiles_NoCustom"),
        };
        NoCustomText.Visibility = custom.Count == 0 || mode != CustomProfilesMode.Allowed ? Visibility.Visible : Visibility.Collapsed;
    }

    private CustomProfilesMode CustomMode => _library?.Policy.Custom ?? CustomProfilesMode.Allowed;

    private PasteProfileRow Row(ProfileSet set, PasteProfile p, bool custom, ProfileOffer? offer = null)
    {
        string detail = Loc.Format("PasteProfiles_RowDetail", p.Id, p.Version);
        if (p.Targets.Count > 0) detail += "\n" + Loc.Format("PasteProfiles_RowTargets", string.Join(", ", p.Targets));
        detail += OfferDetail(offer);
        if (custom && p.BasedOn is { } basis) detail += "\n" + BasedOn(set, basis);
        if (custom) return new(p.Id, PasteOptions.Name(set, p.Id), detail, custom, canExport: true, canRemove: true);

        // A bundled profile can't be removed, only reset to its bundled version; going back below that version would
        // be undone by the next start, so it isn't offered.
        var bundled = ProfileSet.Bundled.All.FirstOrDefault(b => b.Id == p.Id)?.Version;
        bool installed = _library?.Official.Load(p.Id)?.Success == true;
        var previous = _library?.Official.PreviousVersion(p.Id)?.Version;
        string? switchTo = previous is { } v && (bundled is null || v >= bundled) ? v.ToString() : null;
        return new(p.Id, PasteOptions.Name(set, p.Id), detail, custom, canExport: true, canDuplicate: CustomMode == CustomProfilesMode.Allowed,
            canRemove: installed && bundled is null, canReset: installed && bundled is { } b && p.Version > b, switchTo: switchTo,
            offer: CanGoOnline ? offer : null);
    }

    private PasteProfileRow Available(ProfileOffer offer)
    {
        string detail = Loc.Format("PasteProfiles_RowDetail", offer.Id, (offer.Installable ?? offer.TooNew)?.Version);
        if (offer.Description is { Length: > 0 } description) detail = description + "\n" + detail;
        if (offer.Targets.Count > 0) detail += "\n" + Loc.Format("PasteProfiles_RowTargets", string.Join(", ", offer.Targets));
        detail += OfferDetail(offer with { Installable = null });
        return new(offer.Id, offer.Name, detail, custom: false, canExport: false, offer: CanGoOnline ? offer : null);
    }

    private static string OfferDetail(ProfileOffer? offer)
    {
        string detail = "";
        if (offer?.Installable is { } update) detail += "\n" + Loc.Format("PasteProfiles_RowUpdate", update.Version);
        if (offer?.TooNew is { } tooNew) detail += "\n" + Loc.Format("PasteProfiles_RowRequires", tooNew.Version, tooNew.MinAppVersion);
        return detail;
    }

    // Only a note: a copy never follows its original.
    private static string BasedOn(ProfileSet set, ProfileBasis basis)
    {
        var original = set.All.FirstOrDefault(o => o.Id == basis.Id && !set.IsCustom(o.Id));
        string name = original is null ? basis.Id : PasteOptions.Name(set, basis.Id);
        return original is not null && original.Version > basis.Version
            ? Loc.Format("PasteProfiles_RowBasedOnNewer", name, basis.Version, original.Version)
            : Loc.Format("PasteProfiles_RowBasedOn", name, basis.Version);
    }

    private static PasteProfileRow Broken(ProfileLoadResult result, bool custom) =>
        new(result.Id ?? "", result.Id ?? "", Loc.Format("PasteProfiles_RowBroken", string.Join("; ", result.Errors)), custom, canExport: false,
            canRemove: custom || !ProfileSet.Bundled.Contains(result.Id ?? ""));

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
        if (_library is null) return;
        var picker = new FileOpenPicker(App.MainWindow.AppWindow.Id);
        picker.FileTypeFilter.Add(ProfilePackage.FileExtension);
        if (await PickAsync(() => picker.PickSingleFileAsync().AsTask()) is not { } path) return;
        await ImportAsync(path);
    }

    private async Task ImportAsync(string path)
    {
        if (_library is not { } library) return;
        string file = Path.GetFileName(path);
        var installed = PasteService.Profiles;
        ImportPlan plan;
        Busy(Loc.Format("PasteProfiles_Checking", file));
        try { plan = await Task.Run(() => { using var stream = File.OpenRead(path); return library.Importer.Check(stream, installed); }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_ImportFailed", file, ex.Message));
            return;
        }
        finally { Busy(null); }
        if (plan.Result.Errors.Any(e => e.Code == ProfileErrorCode.BlockedByPolicy))
        {
            ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_ImportBlockedByPolicy", file));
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
                if (answer == ContentDialogResult.Secondary && await AskIdAsync(FreeId(profile.Id, installed), Loc.Get("PasteProfiles_CopyImportButton")) is { } id) newId = id;
                else if (answer != ContentDialogResult.Primary) return;
                break;
        }

        ProfileLoadResult result;
        IReadOnlyList<string>? tests = null;
        try
        {
            Busy(Loc.Format("PasteProfiles_Installing", profile.Name));
            result = await Task.Run(() => library.Importer.Apply(plan, installed, newId));
            if (!result.Success)
            {
                ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_ImportFailed", file, string.Join("; ", result.Errors)));
                return;
            }
            Busy(Loc.Get("PasteProfiles_Loading"));
            await PasteService.ReloadProfilesAsync();
            BuildRows();

            if (plan.Package!.TestCount > 0)
            {
                Busy(Loc.Format("PasteProfiles_Testing", plan.Package.TestCount));
                var profiles = PasteService.Profiles;
                tests = await Task.Run(() => plan.Package.RunTests(result.Profile!, profiles));
            }
        }
        finally { Busy(null); }
        if (tests is null) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_Imported", result.Profile!.Name, result.Profile.Version));
        else if (tests.Count == 0) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_ImportedTests", result.Profile!.Name, result.Profile.Version, plan.Package.TestCount));
        else ShowInfo(InfoBarSeverity.Warning, Loc.Format("PasteProfiles_ImportedTestsFailed", result.Profile!.Name, result.Profile.Version, string.Join("\n", tests)));
    }

    private async void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PasteProfileRow row || _library is not { } library || PackageOf(row) is not { } package) return;
        var installed = PasteService.Profiles;
        // marflow.html-atlassian -> my.html-atlassian, a composite keeps its composite part.
        string suggested = "my" + row.Id[row.Id.IndexOf('.')..];
        if (installed.Contains(suggested) || library.Custom.Load(suggested) is not null) suggested = FreeId(suggested, installed);
        if (await AskIdAsync(suggested, Loc.Get("PasteProfiles_DuplicateConfirm"), Loc.Get("PasteProfiles_DuplicateText")) is not { } id) return;

        ProfileLoadResult result;
        try
        {
            Busy(Loc.Format("PasteProfiles_Installing", row.Name));
            result = await Task.Run(() => library.Importer.Duplicate(package, id, installed));
            if (result.Success)
            {
                Busy(Loc.Get("PasteProfiles_Loading"));
                await PasteService.ReloadProfilesAsync();
                BuildRows();
            }
        }
        finally { Busy(null); }
        if (result.Success) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_Duplicated", row.Name, id));
        else ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_DuplicateFailed", row.Name, string.Join("; ", result.Errors)));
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

    private async Task<string?> AskIdAsync(string suggested, string primary, string? note = null)
    {
        var box = new TextBox { Text = suggested };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, Loc.Get("PasteProfiles_CopyTitle"));
        var content = new StackPanel { Spacing = 8 };
        if (note != null) content.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = Loc.Get("PasteProfiles_CopyText"), TextWrapping = TextWrapping.Wrap });
        content.Children.Add(box);
        var dialog = new ContentDialog
        {
            Title = Loc.Get("PasteProfiles_CopyTitle"),
            Content = content,
            PrimaryButtonText = primary,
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

    private async Task<string?> PickAsync(Func<Task<PickFileResult?>> pick)
    {
        try { return (await pick())?.Path is { Length: > 0 } path ? path : null; }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_PickerFailed", ex.Message));
            return null;
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is PasteProfileRow row && PackageOf(row) is { } package) await ExportAsync(package, row.Id);
    }

    private async void ExportStarter_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string tag && Enum.TryParse<StarterKind>(tag, out var kind))
            await ExportAsync(StarterProfile.Package(kind), StarterProfile.Id(kind));
    }

    private async Task ExportAsync(ProfilePackage package, string suggestedName)
    {
        var picker = new FileSavePicker(App.MainWindow.AppWindow.Id);
        picker.FileTypeChoices.Add(Loc.Get("PasteProfiles_FileType"), new List<string> { ProfilePackage.FileExtension });
        picker.DefaultFileExtension = ProfilePackage.FileExtension;
        picker.SuggestedFileName = suggestedName;
        if (await PickAsync(() => picker.PickSaveFileAsync().AsTask()) is not { } path) return;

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
        try
        {
            Busy(Loc.Get("PasteProfiles_Loading"));
            if (!await Task.Run(() => row.Custom ? library.Custom.Remove(row.Id) : library.Official.Remove(row.Id)))
                ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_RemoveFailed", row.Name));
            else Info.IsOpen = false;
            await PasteService.ReloadProfilesAsync();
            BuildRows();
        }
        finally { Busy(null); }
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PasteProfileRow row || _library is not { } library) return;
        var installed = PasteService.Profiles.All.FirstOrDefault(p => p.Id == row.Id)?.Version;
        var bundled = ProfileSet.Bundled.All.FirstOrDefault(p => p.Id == row.Id)?.Version;
        if (await AskAsync(Loc.Format("PasteProfiles_ResetTitle", row.Name), Loc.Format("PasteProfiles_ResetText", installed, bundled),
                Loc.Get("PasteProfiles_ResetButton")) != ContentDialogResult.Primary) return;
        try
        {
            Busy(Loc.Get("PasteProfiles_Loading"));
            // A bundled official profile goes back into the store at once, as the next start would do.
            bool done = await Task.Run(() => library.Official.Remove(row.Id)
                && (!OfficialProfiles.Bundled.Contains(row.Id) || library.Official.Install(OfficialProfiles.Package(row.Id)).Success));
            if (!done) ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_RemoveFailed", row.Name));
            else
            {
                Info.IsOpen = false;
                library.Skip(row.Id, installed);
            }
            await PasteService.ReloadProfilesAsync();
            BuildRows();
        }
        finally { Busy(null); }
    }

    private async void Switch_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PasteProfileRow row || _library is not { } library) return;
        var before = PasteService.Profiles.All.FirstOrDefault(p => p.Id == row.Id)?.Version;
        ProfileLoadResult result;
        try
        {
            Busy(Loc.Get("PasteProfiles_Loading"));
            result = await Task.Run(() => library.Official.SwapPrevious(row.Id));
            // Going back keeps the daily check from installing the version left again; going forward undoes that.
            if (result.Profile is { } swapped) library.Skip(row.Id, swapped.Version < before ? before : null);
            await PasteService.ReloadProfilesAsync();
            BuildRows();
        }
        finally { Busy(null); }
        if (result.Profile is { } now) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_Switched", row.Name, now.Version, before));
        else ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_SwitchFailed", row.Name, string.Join("; ", result.Errors)));
    }

    private void AutoCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_settings == null) return;
        _settings.ProfileAutoCheck = AutoCheckBox.IsChecked == true;
        AutoInstallBox.IsEnabled = _settings.ProfileAutoCheck;
    }

    private void AutoInstall_Changed(object sender, RoutedEventArgs e)
    {
        if (_settings != null) _settings.ProfileAutoInstall = AutoInstallBox.IsChecked == true;
    }

    private void ShowLastCheck() =>
        CheckText.Text = TranslationUpdater.ParseLastCheck(_settings?.ProfileLastCheck) is { } last
            ? Loc.Format("PasteProfiles_LastCheck", last.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture))
            : Loc.Get("PasteProfiles_NeverChecked");

    // Check now installs what the daily check would, so both switches behave the same either way.
    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        if (!CanGoOnline || _updater is not { } updater) return;
        ProfileUpdateResult result;
        try
        {
            Busy(Loc.Get("PasteProfiles_CheckingCatalog"), catalog: true);
            result = await updater.CheckAsync(install: _settings is { ProfileAutoCheck: true, ProfileAutoInstall: true }, notify: false);
        }
        finally { Busy(null, catalog: true); }
        if (result.Problem == null && _settings != null)
        {
            _settings.ProfileLastCheck = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            ShowLastCheck();
        }
        BuildRows();

        var lines = new List<string>();
        if (result.Installed.Count > 0) lines.Add(Loc.Format("PasteProfiles_CheckInstalled", Names(result.Installed)));
        var left = result.Offered.Except(result.Installed).ToList();
        if (left.Count > 0) lines.Add(Loc.Format("PasteProfiles_CheckFound", Names(left)));
        if (result.Problem != null) lines.Add(result.Problem);
        else if (lines.Count == 0) lines.Add(Loc.Get("PasteProfiles_UpToDate"));
        ShowInfo(result.Problem != null ? InfoBarSeverity.Warning : InfoBarSeverity.Success, string.Join("\n", lines));
    }

    private static string Names(IEnumerable<ProfileUpdate> updates) => string.Join(", ", updates.Select(u => $"{u.Name} {u.Offered.Version}"));

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PasteProfileRow { Offer: { Installable: { } version } offer } row
            || !CanGoOnline || _updater is not { } updater) return;
        // A new major version may paste differently, so its release notes come first.
        if (offer.Installed is { } installed && ProfileUpdater.IsMajorStep(installed, version.Version))
        {
            string text = Loc.Format("PasteProfiles_MajorText", version.Version, installed);
            if (version.ReleaseNotes is { Length: > 0 } notes) text += "\n\n" + Loc.Get("PasteProfiles_ReleaseNotes") + "\n" + notes;
            if (await AskAsync(Loc.Format("PasteProfiles_MajorTitle", row.Name, version.Version), text,
                    Loc.Get("PasteProfiles_MajorButton")) != ContentDialogResult.Primary) return;
        }
        string? problem;
        try
        {
            Busy(Loc.Format("PasteProfiles_Downloading", row.Name), catalog: true);
            problem = await updater.InstallAsync(row.Id, version);
            BuildRows();
        }
        finally { Busy(null, catalog: true); }
        if (problem == null) ShowInfo(InfoBarSeverity.Success, Loc.Format("PasteProfiles_Imported", row.Name, version.Version));
        else ShowInfo(InfoBarSeverity.Error, Loc.Format("PasteProfiles_DownloadFailed", row.Name, problem));
    }

    private async void Reload_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Busy(Loc.Get("PasteProfiles_Loading"));
            await PasteService.ReloadProfilesAsync();
            BuildRows();
        }
        finally { Busy(null); }
        ShowInfo(InfoBarSeverity.Success, Loc.Get("PasteProfiles_Reloaded"));
    }

    // While a status shows, the ring turns and nothing on the page that changes profiles can be clicked. Catalog work
    // shows by Check now, the rest by Import.
    private void Busy(string? status, bool catalog = false)
    {
        bool busy = status != null;
        var (ring, text) = catalog ? (CheckRing, CheckText) : (BusyRing, BusyText);
        ring.IsActive = busy;
        ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        if (busy || !catalog) text.Text = status ?? "";
        else ShowLastCheck();
        ImportButton.IsEnabled = ReloadButton.IsEnabled = OfficialList.IsEnabled = AvailableList.IsEnabled = CustomList.IsEnabled = !busy;
        CheckButton.IsEnabled = !busy && CanGoOnline;
    }

    private void ShowInfo(InfoBarSeverity severity, string message)
    {
        Info.Severity = severity;
        Info.Message = message;
        Info.IsOpen = true;
    }
}
