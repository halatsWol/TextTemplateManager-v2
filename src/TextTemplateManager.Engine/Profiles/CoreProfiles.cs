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

    /// <summary>The profile.json of a bundled core profile as shipped.</summary>
    public static string BundledJson(string id) => Resource($"Profiles.Core.{id}.json") ?? throw new ArgumentException($"{id} is not a bundled core profile", nameof(id));

    internal static string? Resource(string name)
    {
        using var stream = typeof(CoreProfiles).Assembly.GetManifestResourceStream(name);
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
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
