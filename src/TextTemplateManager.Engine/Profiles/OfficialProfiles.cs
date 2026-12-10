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

    /// <summary>The signed packages of the bundled profiles, ready to install.</summary>
    public static IReadOnlyList<ProfilePackage> Packages() => Bundled.Select(Package).ToList();

    internal static ProfilePackage Package(string id) => new(
        typeof(OfficialProfiles).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Folder(id), StringComparison.Ordinal))
            .ToDictionary(n => n[Folder(id).Length..], n => CoreProfiles.ResourceBytes(n)!, StringComparer.Ordinal));

    private static string Folder(string id) => $"Profiles.Official/{id}/";
}
