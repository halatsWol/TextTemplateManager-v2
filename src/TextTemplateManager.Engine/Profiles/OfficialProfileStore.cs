using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The installed official profiles that load, and those that don't with the reason.</summary>
public sealed record InstalledProfiles(IReadOnlyList<PasteProfile> Profiles, IReadOnlyList<ProfileLoadResult> Broken);

/// <summary>The official profiles on this PC: one folder per id with the current version and the one before it. The
/// signature is checked on every install and every load.</summary>
public sealed class OfficialProfileStore(string root, ProfileTrust trust, SemVersion? appVersion = null)
{
    private const string Current = "current", Previous = "previous", Incoming = "incoming", Discarded = "discarded";

    /// <summary>Copies the packages the app brings into the store when they aren't there, are newer than the installed
    /// version, or the installed one no longer loads. Returns the refused ones.</summary>
    public IReadOnlyList<ProfileLoadResult> InstallBundled(IEnumerable<ProfilePackage> packages)
    {
        var refused = new List<ProfileLoadResult>();
        foreach (var package in packages)
        {
            var bundled = package.LoadOfficial(trust, appVersion);
            if (bundled.Profile is { } profile && Load(profile.Id)?.Profile is { } installed && installed.Version >= profile.Version) continue;
            if (Install(package) is { Success: false } result) refused.Add(result);
        }
        return refused;
    }

    /// <summary>Installs a package as the current version. The version it replaces is kept as the previous one when it
    /// still loads. Nothing changes when the package is refused.</summary>
    public ProfileLoadResult Install(ProfilePackage package)
    {
        var result = package.LoadOfficial(trust, appVersion);
        if (result.Profile is not { } profile) return result;
        if (trust.IsRevoked(profile.Id, profile.Version))
            return Broken(profile.Id, ProfileErrorCode.RevokedVersion, profile.Version.ToString());

        try { Replace(package, profile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Broken(profile.Id, ProfileErrorCode.FileAccess, e.Message); }
        return result;
    }

    // Written beside the current version and swapped in by renames, so a crash leaves one complete version.
    private void Replace(ProfilePackage package, PasteProfile profile)
    {
        string folder = Path.Combine(root, profile.Id);
        string current = Path.Combine(folder, Current), previous = Path.Combine(folder, Previous);
        string incoming = Path.Combine(folder, Incoming), discarded = Path.Combine(folder, Discarded);
        bool keepOld = Load(profile.Id)?.Profile is { } old && old.Version != profile.Version;

        Delete(incoming);
        Delete(discarded);
        foreach (var (path, content) in package.Files)
        {
            string file = Path.Combine(incoming, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }

        if (keepOld) Delete(previous);
        if (Directory.Exists(current)) Directory.Move(current, keepOld ? previous : discarded);
        Directory.Move(incoming, current);
        try { Delete(discarded); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // installed; the next install clears it
    }

    /// <summary>The version kept before the current one, checked; null when there is none or it doesn't load.</summary>
    public PasteProfile? PreviousVersion(string id)
    {
        if (!ProfileIds.IsWellFormed(id)) return null;
        string previous = Path.Combine(root, id, Previous);
        try
        {
            if (!Directory.Exists(previous)) return null;
            return ProfilePackage.Read(previous).LoadOfficial(trust, appVersion).Profile is { } p && p.Id == id ? p : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Makes the previous version the current one and the current one the previous, so the same call undoes
    /// it. Refused when the previous version doesn't load or is revoked; then nothing changes.</summary>
    public ProfileLoadResult SwapPrevious(string id)
    {
        if (PreviousVersion(id) is not { } older) return Broken(id, ProfileErrorCode.InvalidPackage, Previous);
        if (trust.IsRevoked(id, older.Version)) return Broken(id, ProfileErrorCode.RevokedVersion, older.Version.ToString());

        string folder = Path.Combine(root, id);
        string current = Path.Combine(folder, Current), previous = Path.Combine(folder, Previous), discarded = Path.Combine(folder, Discarded);
        try
        {
            Delete(discarded);
            // A crash after the first rename leaves no current version: FinishInstall takes the previous one, which is
            // the one asked for.
            if (Directory.Exists(current)) Directory.Move(current, discarded);
            Directory.Move(previous, current);
            if (Directory.Exists(discarded)) Directory.Move(discarded, previous);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Broken(id, ProfileErrorCode.FileAccess, e.Message); }
        return Load(id)!;
    }

    /// <summary>Removes a profile with both its versions. False when it couldn't be removed; true also when it wasn't
    /// there. A bundled profile comes back from the package.</summary>
    public bool Remove(string id)
    {
        if (!ProfileIds.IsWellFormed(id)) return true;
        try { Delete(Path.Combine(root, id)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Every installed profile, checked.</summary>
    public InstalledProfiles LoadAll()
    {
        var profiles = new List<PasteProfile>();
        var broken = new List<ProfileLoadResult>();
        if (!Directory.Exists(root)) return new(profiles, broken);
        foreach (var id in Directory.EnumerateDirectories(root).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal))
        {
            if (Load(id) is not { } result) continue;
            if (result.Profile is { } profile) profiles.Add(profile);
            else broken.Add(result);
        }
        return new(profiles, broken);
    }

    /// <summary>The current version of one profile; null when it isn't installed.</summary>
    public ProfileLoadResult? Load(string id)
    {
        string folder = Path.Combine(root, id), current = Path.Combine(folder, Current);
        try
        {
            if (!Directory.Exists(current) && !FinishInstall(folder, current)) return null;
            var result = ProfilePackage.Read(current).LoadOfficial(trust, appVersion);
            // A signed profile copied into another one's folder isn't that one.
            return result.Profile is { } profile && profile.Id != id ? Broken(id, ProfileErrorCode.InvalidId, profile.Id) : result with { Id = id };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Broken(id, ProfileErrorCode.FileAccess, e.Message);
        }
    }

    /// <summary>The installed files of one profile, signature included, for export; null when it isn't installed or
    /// can't be read.</summary>
    public ProfilePackage? Package(string id)
    {
        if (!ProfileIds.IsWellFormed(id)) return null;
        string current = Path.Combine(root, id, Current);
        try { return Load(id) is { Success: true } ? ProfilePackage.Read(current) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // An install cut off between its renames left no current version: the new one when it is complete, else the old.
    private bool FinishInstall(string folder, string current)
    {
        string incoming = Path.Combine(folder, Incoming), previous = Path.Combine(folder, Previous);
        string? from = Directory.Exists(incoming) && ProfilePackage.Read(incoming).LoadOfficial(trust, appVersion).Success ? incoming
            : Directory.Exists(previous) ? previous : null;
        if (from is null) return false;
        Directory.Move(from, current);
        return true;
    }

    private static void Delete(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static ProfileLoadResult Broken(string id, ProfileErrorCode code, string detail) => new(null, id, [new ProfileError(code, "", detail)]);
}
