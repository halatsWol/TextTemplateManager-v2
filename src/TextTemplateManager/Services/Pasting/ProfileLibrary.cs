using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using TextTemplateManager.Engine.Profiles;

namespace TextTemplateManager.Services.Pasting;

/// <summary>The paste profiles installed on this PC: the official and the custom store, the import into them, and
/// what didn't load. <see cref="Load"/> gives the set pastes use.</summary>
public sealed class ProfileLibrary
{
    public ProfileLibrary(string officialDirectory, string customDirectory, SemVersion? appVersion)
    {
        CustomDirectory = customDirectory;
        Official = new OfficialProfileStore(officialDirectory, ProfileTrust.App, appVersion);
        Custom = new CustomProfileStore(customDirectory, appVersion);
        Importer = new ProfileImporter(Official, Custom, ProfileTrust.App, appVersion);
    }

    /// <summary>Where the custom profiles are, one folder per id (Edit opens a profile.json there).</summary>
    public string CustomDirectory { get; }

    public OfficialProfileStore Official { get; }
    public CustomProfileStore Custom { get; }
    public ProfileImporter Importer { get; }

    /// <summary>Official profiles that didn't load at the last <see cref="Load"/>, with the reason.</summary>
    public IReadOnlyList<ProfileLoadResult> BrokenOfficial { get; private set; } = [];

    /// <summary>Custom profiles that didn't load at the last <see cref="Load"/>, with the reason.</summary>
    public IReadOnlyList<ProfileLoadResult> BrokenCustom { get; private set; } = [];

    /// <summary>Reads both stores; at start (<paramref name="installBundled"/>) the bundled official profiles are copied
    /// in first.</summary>
    public ProfileSet Load(bool installBundled = false)
    {
        var refused = installBundled ? Official.InstallBundled(OfficialProfiles.Packages()) : [];
        var official = Official.LoadAll();
        var custom = Custom.LoadAll();
        BrokenOfficial = official.Broken;
        BrokenCustom = custom.Broken;
        foreach (var problem in refused.Concat(official.Broken).Concat(custom.Broken))
            Debug.WriteLine($"[PROFILES] {problem.Id}: {string.Join("; ", problem.Errors)}");
        return ProfileSet.From(official, custom);
    }
}
