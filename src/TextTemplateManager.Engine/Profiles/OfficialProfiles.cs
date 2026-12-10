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
        CoreProfiles.Resource(Folder(id) + ProfilePackage.ProfileFile) ?? throw new ArgumentException($"{id} is not a bundled official profile", nameof(id));

    /// <summary>The bundled profiles that ship with their manifest and signature, ready to install.</summary>
    public static IReadOnlyList<ProfilePackage> SignedPackages() => Bundled.Select(SignedPackage).OfType<ProfilePackage>().ToList();

    internal static ProfilePackage? SignedPackage(string id) =>
        Package(id) is var package && package.Files.ContainsKey(ProfilePackage.SignatureFile) ? package : null;

    /// <summary>All files of a bundled official profile as shipped, signed or not.</summary>
    internal static ProfilePackage Package(string id) => new(
        typeof(OfficialProfiles).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Folder(id), StringComparison.Ordinal))
            .ToDictionary(n => n[Folder(id).Length..], n => CoreProfiles.ResourceBytes(n)!, StringComparer.Ordinal));

    private static string Folder(string id) => $"Profiles.Official/{id}/";
}
