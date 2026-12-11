using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The custom profiles on this PC: one folder per id with its files. Never signed and never a marflow id, so
/// one can't stand in for an official profile.</summary>
public sealed class CustomProfileStore(string root, SemVersion? appVersion = null)
{
    // Not valid in an id, so these folders never pass for a profile.
    private const string Incoming = "~incoming", Discarded = "~discarded";

    /// <summary>Installs a package in place of the one with its id. Nothing changes when it is refused.</summary>
    public ProfileLoadResult Install(ProfilePackage package)
    {
        var result = package.LoadCustom(appVersion);
        if (result.Profile is not { } profile) return result;

        try { Replace(package, Path.Combine(root, profile.Id)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Broken(profile.Id, ProfileErrorCode.FileAccess, e.Message); }
        return result;
    }

    // Written beside the folder and swapped in by renames, so a crash leaves one complete version.
    private void Replace(ProfilePackage package, string folder)
    {
        string incoming = folder + Incoming, discarded = folder + Discarded;
        Delete(incoming);
        Delete(discarded);
        foreach (var (path, content) in package.Files)
        {
            string file = Path.Combine(incoming, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }
        if (Directory.Exists(folder)) Directory.Move(folder, discarded);
        Directory.Move(incoming, folder);
        try { Delete(discarded); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // installed; the next install clears it
    }

    /// <summary>Removes a profile. False when it couldn't be removed; true also when it wasn't there.</summary>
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
        foreach (var id in Directory.EnumerateDirectories(root).Select(d => Path.GetFileName(d)!).Where(ProfileIds.IsWellFormed).Order(StringComparer.Ordinal))
        {
            if (Load(id) is not { } result) continue;
            if (result.Profile is { } profile) profiles.Add(profile);
            else broken.Add(result);
        }
        return new(profiles, broken);
    }

    /// <summary>One profile; null when it isn't installed.</summary>
    public ProfileLoadResult? Load(string id) => Package(id) is { } package ? Check(id, package) : null;

    /// <summary>The installed files of one profile, for export and to compare with an import; null when it isn't
    /// installed or can't be read.</summary>
    public ProfilePackage? Package(string id)
    {
        string folder = Path.Combine(root, id);
        try
        {
            if (!Directory.Exists(folder) && !FinishInstall(folder)) return null;
            return ProfilePackage.Read(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private ProfileLoadResult Check(string id, ProfilePackage package)
    {
        var result = package.LoadCustom(appVersion);
        // A profile copied into another one's folder isn't that one.
        return result.Profile is { } profile && profile.Id != id ? Broken(id, ProfileErrorCode.InvalidId, profile.Id) : result with { Id = id };
    }

    // An install cut off between its renames left no folder: the new one when it is complete, else the old.
    private bool FinishInstall(string folder)
    {
        string incoming = folder + Incoming, discarded = folder + Discarded;
        string? from = Directory.Exists(incoming) && ProfilePackage.Read(incoming).LoadCustom(appVersion).Success ? incoming
            : Directory.Exists(discarded) ? discarded : null;
        if (from is null) return false;
        Directory.Move(from, folder);
        return true;
    }

    private static void Delete(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private static ProfileLoadResult Broken(string id, ProfileErrorCode code, string detail) => new(null, id, [new ProfileError(code, "", detail)]);
}
