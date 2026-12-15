using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The core profiles bundled in the engine: the fallback targets, which can never be missing.</summary>
public sealed class CoreProfiles
{
    private readonly IReadOnlyDictionary<string, PasteProfile> profiles;

    private CoreProfiles(IReadOnlyDictionary<string, PasteProfile> profiles) => this.profiles = profiles;

    public static CoreProfiles Bundled { get; } = new(ProfileIds.Core.ToDictionary(id => id, LoadBundled, StringComparer.Ordinal));

    public PasteProfile this[string id] => profiles[id];

    public IEnumerable<PasteProfile> All => ProfileIds.Core.Select(id => profiles[id]);

    /// <summary>These with installed newer versions in place of the bundled ones. A core profile whose installed
    /// version doesn't load isn't in the list, so it stays the bundled one.</summary>
    public CoreProfiles With(IEnumerable<PasteProfile> installed)
    {
        var merged = new Dictionary<string, PasteProfile>(profiles, StringComparer.Ordinal);
        foreach (var p in installed)
            if (merged.TryGetValue(p.Id, out var bundled) && p.Version > bundled.Version) merged[p.Id] = p;
        return new CoreProfiles(merged);
    }

    /// <summary>The profile.json of a bundled core profile as shipped.</summary>
    public static string BundledJson(string id) => Resource(Folder(id) + ProfilePackage.ProfileFile) ?? throw new ArgumentException($"{id} is not a bundled core profile", nameof(id));

    /// <summary>A core profile's signed package as the app brings it (export of one that isn't installed).</summary>
    public static ProfilePackage Package(string id) => ResourcePackage(Folder(id));

    private static string Folder(string id) => $"Profiles.Core/{id}/";

    internal static ProfilePackage ResourcePackage(string folder) => new(
        typeof(CoreProfiles).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(folder, StringComparison.Ordinal))
            .ToDictionary(n => n[folder.Length..], n => ResourceBytes(n)!, StringComparer.Ordinal));

    internal static string? Resource(string name)
    {
        using var stream = typeof(CoreProfiles).Assembly.GetManifestResourceStream(name);
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static byte[]? ResourceBytes(string name)
    {
        using var stream = typeof(CoreProfiles).Assembly.GetManifestResourceStream(name);
        if (stream is null) return null;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    // A bundled file that doesn't load is a build mistake, which the engine tests catch; nothing to fall back to here.
    private static PasteProfile LoadBundled(string id)
    {
        var result = ProfileLoader.Parse(BundledJson(id));
        if (result.Profile is not { } profile || profile.Id != id)
            throw new InvalidOperationException($"bundled {id} does not load: {string.Join("; ", result.Errors)}");
        return profile;
    }
}
