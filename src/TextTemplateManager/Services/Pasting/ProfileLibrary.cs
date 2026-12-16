using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using TextTemplateManager.Engine.Profiles;

namespace TextTemplateManager.Services.Pasting;

/// <summary>The paste profiles installed on this PC: the official and the custom store, the import into them, and
/// what didn't load. <see cref="Load"/> gives the set pastes use. It keeps the last catalog it accepted, whose
/// revocations count from the next start on even offline, every key revoked so far, and the versions the user went
/// back from.</summary>
public sealed class ProfileLibrary
{
    private const string SkippedFile = "skipped.json";
    private const string RevokedKeysFile = "revoked-keys.json";

    private readonly string officialDirectory;
    private readonly string? catalogDirectory;
    private readonly Func<ProfilePolicy> readPolicy;

    public ProfileLibrary(string officialDirectory, string customDirectory, SemVersion? appVersion, string? catalogDirectory = null,
        Func<ProfilePolicy>? readPolicy = null)
        : this(officialDirectory, customDirectory, appVersion, catalogDirectory, ProfileTrust.App, readPolicy) { }

    internal ProfileLibrary(string officialDirectory, string customDirectory, SemVersion? appVersion, string? catalogDirectory, ProfileTrust trust,
        Func<ProfilePolicy>? readPolicy = null)
    {
        this.officialDirectory = officialDirectory;
        this.catalogDirectory = catalogDirectory;
        this.readPolicy = readPolicy ?? ProfilePolicy.Read;
        Policy = this.readPolicy();
        AppVersion = appVersion;
        CustomDirectory = customDirectory;
        Custom = new CustomProfileStore(customDirectory, appVersion);
        var kept = trust.KeepRevokedKeys(ReadRevokedKeys());
        Catalog = ReadSavedCatalog(kept);
        Trust = Catalog?.Apply(kept) ?? kept;
        Official = new OfficialProfileStore(officialDirectory, Trust, appVersion);
        Importer = NewImporter();
    }

    public SemVersion? AppVersion { get; }

    /// <summary>The administrator's policy, read again at every <see cref="Load"/>.</summary>
    public ProfilePolicy Policy { get; private set; }

    /// <summary>The app's keys with the last catalog's revocations.</summary>
    public ProfileTrust Trust { get; private set; }

    /// <summary>The last catalog accepted, null before the first check.</summary>
    public ProfileCatalog? Catalog { get; private set; }

    /// <summary>Where the custom profiles are, one folder per id (Edit opens a profile.json there).</summary>
    public string CustomDirectory { get; }

    public OfficialProfileStore Official { get; private set; }
    public CustomProfileStore Custom { get; }
    public ProfileImporter Importer { get; private set; }

    /// <summary>Official profiles that didn't load at the last <see cref="Load"/>, with the reason.</summary>
    public IReadOnlyList<ProfileLoadResult> BrokenOfficial { get; private set; } = [];

    /// <summary>Custom profiles that didn't load at the last <see cref="Load"/>, with the reason.</summary>
    public IReadOnlyList<ProfileLoadResult> BrokenCustom { get; private set; } = [];

    /// <summary>Reads both stores; at start (<paramref name="installBundled"/>) the bundled official profiles are copied
    /// in first.</summary>
    public ProfileSet Load(bool installBundled = false)
    {
        Policy = readPolicy();
        Importer = NewImporter();
        var refused = installBundled ? Official.InstallBundled(OfficialProfiles.Packages()) : [];
        var official = Official.LoadAll();
        // Turned off by policy, custom profiles stay on disk but count as not installed.
        var custom = Policy.Custom == CustomProfilesMode.Off ? new InstalledProfiles([], []) : Custom.LoadAll();
        BrokenOfficial = official.Broken;
        BrokenCustom = custom.Broken;
        foreach (var problem in refused.Concat(official.Broken).Concat(custom.Broken))
            Debug.WriteLine($"[PROFILES] {problem.Id}: {string.Join("; ", problem.Errors)}");
        return ProfileSet.From(official, custom);
    }

    /// <summary>Takes a downloaded catalog when its signature is good and it isn't older than the one kept: it is
    /// saved, and its revocations count at once. Gives why it was refused, null when it was taken.</summary>
    public ProfileError? AcceptCatalog(byte[] json, byte[] signature)
    {
        var result = ProfileCatalog.Read(json, signature, Trust, Catalog?.Published);

        // A stolen key could have signed a catalog dated far ahead; one that revokes that key replaces it anyway.
        if (result.Error?.Code == ProfileErrorCode.OutdatedCatalog && Catalog is { } kept
            && ProfileCatalog.Read(json, signature, Trust) is { Catalog: { } older }
            && older.Apply(Trust).IsRevokedKey(kept.SignedBy))
            result = new(older, null);
        if (result.Catalog is not { } catalog) return result.Error;

        if (catalogDirectory is not null)
        {
            Directory.CreateDirectory(catalogDirectory);
            WriteFile(ProfileCatalog.SignatureFileName, signature);
            WriteFile(ProfileCatalog.FileName, json);
        }
        Catalog = catalog;
        var revokedKeys = Trust.RevokedKeys;
        Trust = catalog.Apply(Trust);
        if (catalogDirectory is not null && !Trust.RevokedKeys.SetEquals(revokedKeys))
            WriteFile(RevokedKeysFile, JsonSerializer.SerializeToUtf8Bytes(Trust.RevokedKeys.Order(StringComparer.Ordinal)));
        Official = new OfficialProfileStore(officialDirectory, Trust, AppVersion);
        Importer = NewImporter();
        return null;
    }

    private ProfileImporter NewImporter() =>
        new(Official, Custom, Trust, AppVersion, newCustom: Policy.Custom == CustomProfilesMode.Allowed);

    /// <summary>The version the user went back from (Use x.y, Reset); updates up to it aren't installed on their
    /// own.</summary>
    public SemVersion? Skipped(string id) =>
        ReadSkipped().TryGetValue(id, out var text) && SemVersion.TryParse(text, out var version) ? version : null;

    /// <summary>Remembers <paramref name="version"/> as gone back from, or forgets it (null), as after an update the
    /// user started.</summary>
    public void Skip(string id, SemVersion? version)
    {
        if (catalogDirectory is null) return;
        var skipped = ReadSkipped();
        if (version is { } v) skipped[id] = v.ToString();
        else if (!skipped.Remove(id)) return;
        Directory.CreateDirectory(catalogDirectory);
        WriteFile(SkippedFile, JsonSerializer.SerializeToUtf8Bytes(skipped));
    }

    private Dictionary<string, string> ReadSkipped()
    {
        try
        {
            if (catalogDirectory is not null && File.Exists(Path.Combine(catalogDirectory, SkippedFile)))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(Path.Combine(catalogDirectory, SkippedFile))) ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return [];
    }

    private string[] ReadRevokedKeys()
    {
        try
        {
            if (catalogDirectory is not null && File.Exists(Path.Combine(catalogDirectory, RevokedKeysFile)))
                return JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(Path.Combine(catalogDirectory, RevokedKeysFile))) ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return [];
    }

    // The saved catalog is checked again like a downloaded one; one that doesn't pass counts as none.
    private ProfileCatalog? ReadSavedCatalog(ProfileTrust trust)
    {
        if (catalogDirectory is null) return null;
        try
        {
            string json = Path.Combine(catalogDirectory, ProfileCatalog.FileName), signature = Path.Combine(catalogDirectory, ProfileCatalog.SignatureFileName);
            if (!File.Exists(json) || !File.Exists(signature)) return null;
            var result = ProfileCatalog.Read(File.ReadAllBytes(json), File.ReadAllBytes(signature), trust);
            if (result.Catalog is null) Debug.WriteLine($"[PROFILES] saved catalog: {result.Error}");
            return result.Catalog;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Written beside and moved in, so a crash never leaves half a file.
    private void WriteFile(string name, byte[] content)
    {
        string path = Path.Combine(catalogDirectory!, name), temp = path + ".tmp";
        File.WriteAllBytes(temp, content);
        File.Move(temp, path, overwrite: true);
    }
}
