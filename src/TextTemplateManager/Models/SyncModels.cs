using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json.Serialization;
using TextTemplateManager.Common;
using TextTemplateManager.Helpers;

namespace TextTemplateManager.Models
{
    /// <summary>A configured sync source (a shared .ttmdata file shown as a pinned folder).</summary>
    public partial class SyncSource : ObservableObject
    {
        /// <summary>Stable app-side Id of this source's root folder, kept across reorders/relaunches.</summary>
        public Guid Id { get; set; } = Guid.NewGuid();

        [ObservableProperty] public partial string Name { get; set; } = string.Empty;
        [ObservableProperty] public partial string Path { get; set; } = string.Empty;

        /// <summary>Inactive sources aren't loaded (cached data dropped).</summary>
        [ObservableProperty] public partial bool IsActive { get; set; } = true;

        /// <summary>The user's choice; off = read-only (nothing written back). See <see cref="CanSave"/>.</summary>
        [ObservableProperty] public partial bool AllowSave { get; set; } = false;

        /// <summary>Namespaces this folder's multikey shortcuts (e.g. "and" → "and-msg").</summary>
        [ObservableProperty] public partial string ShortcutPrefix { get; set; } = string.Empty;

        /// <summary>Paste mode for templates newly created in this folder; null = the app's default
        /// (<see cref="AppSettings.DefaultPasteMode"/>). Left out of the file while null.</summary>
        [ObservableProperty] public partial PasteMode? DefaultPasteMode { get; set; }

        /// <summary>The profile for new templates here, stored only when DefaultPasteMode doesn't already say it.</summary>
        [ObservableProperty] public partial string? DefaultPasteProfile { get; set; }
        [ObservableProperty] public partial string? DefaultPasteFallback { get; set; }

        /// <summary>Null = the app's default.</summary>
        [JsonIgnore]
        public PasteChoice? DefaultPaste
        {
            get => DefaultPasteMode is { } mode ? new(mode, DefaultPasteProfile, DefaultPasteFallback) : null;
            set
            {
                DefaultPasteMode = value?.Mode;
                DefaultPasteProfile = value?.Profile;
                DefaultPasteFallback = value?.Fallback;
            }
        }

        partial void OnDefaultPasteModeChanged(PasteMode? value)
        {
            if (DefaultPasteProfile != null && (value is not { } mode || PasteFields.LegacyMode(DefaultPasteProfile, DefaultPasteFallback) != mode))
                (DefaultPasteProfile, DefaultPasteFallback) = (null, null);
        }

        // Screen readers name the Sync settings rows by it.
        public override string ToString() => Name;

        /// <summary>Path configured but file absent (moved/offline). Not persisted.</summary>
        [JsonIgnore]
        public bool IsFileMissing => !string.IsNullOrWhiteSpace(Path) && !File.Exists(Path);

        partial void OnPathChanged(string value) => OnPropertyChanged(nameof(IsFileMissing));

        /// <summary>Re-reads <see cref="IsFileMissing"/> for the UI after the file appeared or vanished at the
        /// same path (recreated, back online).</summary>
        public void RefreshFileState() => OnPropertyChanged(nameof(IsFileMissing));

        /// <summary>The user may only read the file (permissions, read-only attribute). Transient, not persisted.</summary>
        [ObservableProperty]
        [JsonIgnore]
        public partial bool IsWriteProtected { get; set; }

        /// <summary>Whether the folder can be edited: <see cref="AllowSave"/> is on and the file may be written.</summary>
        [JsonIgnore]
        public bool CanSave => AllowSave && !IsWriteProtected;

        /// <summary>The Save box: shown off while the file is write-protected, without changing the stored choice (the
        /// binding writes the shown value back).</summary>
        [JsonIgnore]
        public bool SaveChecked
        {
            get => CanSave;
            set { if (!IsWriteProtected) AllowSave = value; }
        }

        [JsonIgnore]
        public bool CanChangeSave => !IsWriteProtected;

        /// <summary>Why the Save box is greyed out, else null.</summary>
        [JsonIgnore]
        public string? SaveHint => IsWriteProtected ? Loc.Get("Sync_WriteProtectedHint") : null;

        partial void OnAllowSaveChanged(bool value) => OnPropertyChanged(nameof(SaveChecked));

        partial void OnIsWriteProtectedChanged(bool value)
        {
            OnPropertyChanged(nameof(SaveChecked));
            OnPropertyChanged(nameof(CanChangeSave));
            OnPropertyChanged(nameof(SaveHint));
        }

        /// <summary>The message for a failed write to the file (read-only, a share refusing writes); null once a
        /// write succeeds. Transient, not persisted.</summary>
        [ObservableProperty]
        [JsonIgnore]
        public partial string? WriteProblem { get; set; }

        [JsonIgnore]
        public bool HasWriteProblem => WriteProblem != null;

        partial void OnWriteProblemChanged(string? value) => OnPropertyChanged(nameof(HasWriteProblem));

        /// <summary>Reorder-arrow affordances, set by the Sync settings page from list position:
        /// the top row can't move up, the bottom can't move down. Transient, not persisted.</summary>
        [ObservableProperty]
        [JsonIgnore]
        public partial bool CanMoveUp { get; set; } = true;

        [ObservableProperty]
        [JsonIgnore]
        public partial bool CanMoveDown { get; set; } = true;
    }

    /// <summary>Persisted sync configuration (sync.ttmsettings).</summary>
    public partial class SyncSettings : ObservableObject
    {
        /// <summary>Joins a folder's prefix to a template's multikey (e.g. "and" + "-" + "msg").</summary>
        [ObservableProperty]
        [JsonPropertyOrder(1)]   // after Sources, as before; see FileFormatTests
        public partial string Separator { get; set; } = "-";

        /// <summary>Puts each folder's <see cref="SyncSource.ShortcutPrefix"/> after the multikey instead
        /// ("msg" + "-" + "and"). Left out of the file while off, so older files stay byte-identical.</summary>
        [ObservableProperty]
        [JsonPropertyOrder(2)]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public partial bool PrefixAsSuffix { get; set; }

        /// <summary>Sources in display/priority order (index 0 = topmost).</summary>
        public ObservableCollection<SyncSource> Sources { get; set; } = new();
    }
}
