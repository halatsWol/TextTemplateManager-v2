using Microsoft.Win32;
using TextTemplateManager.Services.Updates;

namespace TextTemplateManager.Services.Pasting;

/// <summary>What an administrator allows for custom paste profiles (DWORD CustomPasteProfiles).</summary>
public enum CustomProfilesMode
{
    /// <summary>0: custom profiles aren't loaded; templates using one paste with its fallback.</summary>
    Off,
    /// <summary>1: the installed ones keep working, no new ones come in (no import, no Duplicate).</summary>
    KeepInstalled,
    /// <summary>2 or not set: import, Duplicate and edit as usual.</summary>
    Allowed,
}

/// <summary>The paste profile policy under the same key as the update policy. <see cref="Downloads"/> false
/// (PasteProfileDownloads = 0): no contact with the profile catalog at all. OfficialPasteProfileImport is reserved there
/// for blocking the manual import of signed profiles; nothing reads it yet.</summary>
public sealed record ProfilePolicy(CustomProfilesMode Custom, bool Downloads = true)
{
    public static ProfilePolicy Default { get; } = new(CustomProfilesMode.Allowed);

    public bool SetByOrganization => Custom != CustomProfilesMode.Allowed || !Downloads;

    /// <summary>The policy from raw registry values; null = value not set.</summary>
    public static ProfilePolicy FromValues(int? customPasteProfiles, int? pasteProfileDownloads = null) => new(
        customPasteProfiles switch { 0 => CustomProfilesMode.Off, 1 => CustomProfilesMode.KeepInstalled, _ => CustomProfilesMode.Allowed },
        pasteProfileDownloads != 0);

    /// <summary>Reads the policy from HKLM; anything unreadable counts as not set.</summary>
    public static ProfilePolicy Read()
    {
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm.OpenSubKey(UpdatePolicy.PolicyKey);
            return FromValues(key?.GetValue("CustomPasteProfiles") is int custom ? custom : null,
                key?.GetValue("PasteProfileDownloads") is int downloads ? downloads : null);
        }
        catch { return Default; }
    }
}
