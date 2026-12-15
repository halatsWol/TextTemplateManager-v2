using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>What importing a profile would do, by its version against the installed one with its id.</summary>
public enum ImportAction
{
    /// <summary>Not installed yet.</summary>
    Install,
    /// <summary>Newer than the installed one.</summary>
    Update,
    /// <summary>The same version with the same files: nothing to do.</summary>
    Skip,
    /// <summary>The same version with other files: keep mine, replace, or import as a copy with a new id.</summary>
    Conflict,
    /// <summary>Older than the installed one: only after a confirmation.</summary>
    Downgrade,
}

/// <summary>An import checked and not yet done. <see cref="Result"/> has the profile, or why it is refused; then
/// nothing may be imported.</summary>
public sealed record ImportPlan(ProfilePackage? Package, ProfileLoadResult Result, bool Official, ImportAction Action, PasteProfile? Installed)
{
    public bool Success => Result.Success;
}

/// <summary>Imports a .ttmprofile: one way in for custom and signed official profiles. The signature, not a field,
/// decides which store it goes to. Without <paramref name="newCustom"/> (an administrator's policy) no custom profile
/// comes in, neither imported nor duplicated.</summary>
public sealed class ProfileImporter(OfficialProfileStore official, CustomProfileStore custom, ProfileTrust trust, SemVersion? appVersion = null,
    bool newCustom = true)
{
    public bool AllowsCustom => newCustom;

    /// <summary>Reads and checks a .ttmprofile against what is installed (<paramref name="installed"/>, for the parts
    /// of composites). Checks, in this order: the file, its profile (schema, ids, kind, names, fallbacks, composite
    /// fields), the composite's installed parts, the signature, the version.</summary>
    public ImportPlan Check(Stream file, ProfileSet installed)
    {
        ProfilePackage package;
        try { package = ProfilePackage.ReadZip(file); }
        catch (InvalidDataException e) { return Refused(null, null, ProfileErrorCode.InvalidPackage, "", e.Message); }
        return Check(package, installed);
    }

    public ImportPlan Check(ProfilePackage package, ProfileSet installed)
    {
        bool signed = package.IsSigned;
        if (!signed && !newCustom) return Refused(package, null, ProfileErrorCode.BlockedByPolicy, "", "custom");
        var result = signed ? package.LoadOfficial(trust, appVersion) : package.LoadCustom(appVersion);
        if (result.Profile is not { } profile) return new(package, result, signed, ImportAction.Install, null);
        if (signed && trust.IsRevoked(profile.Id, profile.Version))
            return Refused(package, profile.Id, ProfileErrorCode.RevokedVersion, "", profile.Version.ToString());
        if (PartProblem(profile, installed) is { } problem) return new(package, new(null, profile.Id, [problem]), signed, ImportAction.Install, null);

        var current = signed ? official.Load(profile.Id)?.Profile : custom.Load(profile.Id)?.Profile;
        var action = current is null ? ImportAction.Install
            : profile.Version > current.Version ? ImportAction.Update
            : profile.Version < current.Version ? ImportAction.Downgrade
            : signed || custom.Package(profile.Id) is { } mine && mine.SameContent(package) ? ImportAction.Skip
            : ImportAction.Conflict;
        return new(package, result, signed, action, current);
    }

    /// <summary>Installs a checked import; with <paramref name="newId"/> a custom one as a copy under that id, which
    /// mustn't be taken. Nothing changes when it is refused.</summary>
    public ProfileLoadResult Apply(ImportPlan plan, ProfileSet installed, string? newId = null)
    {
        if (!plan.Success || plan.Package is not { } package) return plan.Result;
        if (!plan.Official && !newCustom) return new(null, plan.Result.Id, [new ProfileError(ProfileErrorCode.BlockedByPolicy, "", "custom")]);
        if (newId is null) return plan.Official ? official.Install(package) : custom.Install(package);

        if (plan.Official) return new(null, newId, [new ProfileError(ProfileErrorCode.InvalidId, "id", newId)]);
        if (installed.Contains(newId) || custom.Load(newId) is not null) return new(null, newId, [new ProfileError(ProfileErrorCode.IdTaken, "id", newId)]);
        if (!ProfileIds.IsWellFormed(newId) || ProfileIds.LooksComposite(newId) != (plan.Result.Profile!.Kind == ProfileKind.Composite))
            return new(null, newId, [new ProfileError(ProfileErrorCode.InvalidId, "id", newId)]);
        return custom.Install(package.WithId(newId));
    }

    /// <summary>Installs an official profile (signed, installed or bundled) as a custom one under <paramref name="newId"/>,
    /// which mustn't be taken and must match its kind. The copy records the original's id and version in basedOn; a
    /// core profile's copy falls back to the original.</summary>
    public ProfileLoadResult Duplicate(ProfilePackage original, string newId, ProfileSet installed)
    {
        if (!newCustom) return new(null, newId, [new ProfileError(ProfileErrorCode.BlockedByPolicy, "", "custom")]);
        var source = original.LoadOfficial(trust, appVersion);
        if (source.Profile is not { } profile) return source;
        if (installed.Contains(newId) || custom.Load(newId) is not null) return new(null, newId, [new ProfileError(ProfileErrorCode.IdTaken, "id", newId)]);
        if (!ProfileIds.IsWellFormed(newId) || ProfileIds.LooksComposite(newId) != (profile.Kind == ProfileKind.Composite))
            return new(null, newId, [new ProfileError(ProfileErrorCode.InvalidId, "id", newId)]);
        string? fallback = profile.Fallback is null ? profile.Id : null;
        return custom.Install(original.AsCustomCopy(newId, new ProfileBasis(profile.Id, profile.Version), fallback));
    }

    // A part must produce its slot's format: a composite's parts that are installed are checked at its import, a part
    // installed later against the composites using it.
    private static ProfileError? PartProblem(PasteProfile profile, ProfileSet installed)
    {
        var byId = installed.All.ToDictionary(p => p.Id, StringComparer.Ordinal);
        if (profile.Kind == ProfileKind.Composite)
        {
            for (int i = 0; i < profile.Compose.Count; i++)
            {
                var part = profile.Compose[i];
                if (byId.TryGetValue(part.From, out var p) && p.Output?.Slot != part.Slot)
                    return new(ProfileErrorCode.SlotMismatch, $"compose[{i}].from", part.From);
            }
            return null;
        }
        var user = byId.Values.FirstOrDefault(c => c.Id != profile.Id && c.Compose.Any(part => part.From == profile.Id && part.Slot != profile.Output!.Slot));
        return user is null ? null : new(ProfileErrorCode.SlotMismatch, "output.slot", user.Id);
    }

    private static ImportPlan Refused(ProfilePackage? package, string? id, ProfileErrorCode code, string path, string detail) =>
        new(package, new(null, id, [new ProfileError(code, path, detail)]), package?.IsSigned ?? false, ImportAction.Install, null);
}
