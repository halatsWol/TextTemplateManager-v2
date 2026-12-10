using System;
using System.Collections.Generic;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>Official profiles shipped in the package beside the core ones, for the app's Official store.</summary>
public static class OfficialProfiles
{
    public static readonly IReadOnlyList<string> Bundled = [ProfileIds.HtmlAtlassian];

    /// <summary>The profile.json of a bundled official profile as shipped.</summary>
    public static string BundledJson(string id) =>
        CoreProfiles.Resource($"Profiles.Official.{id}.json") ?? throw new ArgumentException($"{id} is not a bundled official profile", nameof(id));

    /// <summary>The bundled profiles that ship with their manifest and signature, ready to install.</summary>
    public static IReadOnlyList<ProfilePackage> SignedPackages() => Bundled.Select(SignedPackage).OfType<ProfilePackage>().ToList();

    internal static ProfilePackage? SignedPackage(string id) =>
        CoreProfiles.ResourceBytes($"Profiles.Official.{id}.json") is { } profile
        && CoreProfiles.ResourceBytes($"Profiles.Official.{id}.manifest.json") is { } manifest
        && CoreProfiles.ResourceBytes($"Profiles.Official.{id}.signature.json") is { } signature
            ? new(new Dictionary<string, byte[]>
            {
                [ProfilePackage.ProfileFile] = profile, [ProfilePackage.ManifestFile] = manifest, [ProfilePackage.SignatureFile] = signature,
            })
            : null;
}
