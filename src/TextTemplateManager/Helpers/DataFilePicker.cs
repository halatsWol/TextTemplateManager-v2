using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.Windows.Storage.Pickers;

namespace TextTemplateManager.Helpers;

/// <summary>The file dialogs for .ttmdata files (exports, imports, sync files) and backup zips. Each returns the chosen
/// path, or null when the user cancels. They are the Windows App SDK pickers, which run the dialog in the app: the WinRT
/// pickers failed with E_FAIL after a file was picked.</summary>
public static class DataFilePicker
{
    public static Task<string?> PickToOpenAsync(IntPtr owner) => OpenAsync(owner, ".ttmdata");

    public static Task<string?> PickToSaveAsync(IntPtr owner, string suggestedName) =>
        SaveAsync(owner, Loc.Get("Picker_DataFileType"), ".ttmdata", suggestedName);

    public static Task<string?> PickBackupToOpenAsync(IntPtr owner) => OpenAsync(owner, ".zip");

    public static Task<string?> PickBackupToSaveAsync(IntPtr owner, string suggestedName) =>
        SaveAsync(owner, Loc.Get("Picker_BackupFileType"), ".zip", suggestedName);

    public static Task<string?> PickLogsToSaveAsync(IntPtr owner, string suggestedName) =>
        SaveAsync(owner, Loc.Get("Picker_LogsFileType"), ".zip", suggestedName, PickerLocationId.Desktop);

    public static async Task<string?> OpenAsync(IntPtr owner, string extension)
    {
        var picker = new FileOpenPicker(Win32Interop.GetWindowIdFromWindow(owner));
        picker.FileTypeFilter.Add(extension);
        return Path((await picker.PickSingleFileAsync())?.Path);
    }

    public static async Task<string?> SaveAsync(IntPtr owner, string typeName, string extension, string suggestedName,
        PickerLocationId? start = null)
    {
        var picker = new FileSavePicker(Win32Interop.GetWindowIdFromWindow(owner));
        if (start is { } location) picker.SuggestedStartLocation = location;
        picker.FileTypeChoices.Add(typeName, new List<string> { extension });
        picker.DefaultFileExtension = extension;
        picker.SuggestedFileName = suggestedName;
        return Path((await picker.PickSaveFileAsync())?.Path);
    }

    private static string? Path(string? path) => string.IsNullOrEmpty(path) ? null : path;
}
