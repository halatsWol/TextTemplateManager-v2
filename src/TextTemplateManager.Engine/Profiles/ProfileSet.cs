using System;
using System.Collections.Generic;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The profiles a paste can use: the core ones, which can never be missing, Auto, and the installed
/// others.</summary>
public sealed class ProfileSet
{
    private readonly Dictionary<string, PasteProfile> installed;
    private readonly ProfileRenderer renderer;

    public ProfileSet(CoreProfiles core, IEnumerable<PasteProfile> installed)
    {
        Core = core;
        // Composites come with phase 2; until then one counts as missing and its fallback pastes.
        this.installed = installed.Where(p => !ProfileIds.IsCore(p.Id) && p.Output is not null).ToDictionary(p => p.Id, StringComparer.Ordinal);
        renderer = new ProfileRenderer(core);
    }

    /// <summary>The core profiles and the bundled official ones, as shipped in the package.</summary>
    public static ProfileSet Bundled { get; } = new(CoreProfiles.Bundled, OfficialProfiles.Bundled.Select(LoadOfficial));

    /// <summary>The profiles of the official store over the bundled core ones. A bundled profile that ships without a
    /// signature can't be installed, so it is used from the package.</summary>
    public static ProfileSet From(InstalledProfiles store) => new(
        CoreProfiles.Bundled.With(store.Profiles),
        store.Profiles.Concat(OfficialProfiles.Bundled.Where(id => OfficialProfiles.SignedPackage(id) is null).Select(LoadOfficial)).DistinctBy(p => p.Id));

    public CoreProfiles Core { get; }

    /// <summary>The core profiles first, then the installed ones.</summary>
    public IEnumerable<PasteProfile> All => Core.All.Concat(installed.Values);

    public bool Contains(string id) => id == ProfileIds.Auto || ProfileIds.IsCore(id) || installed.ContainsKey(id);

    /// <summary>What pastes for a profile: itself, else its fallback, else Auto. Missing when it isn't itself.</summary>
    public (string Id, bool Missing) Resolve(string profile, string? fallback) =>
        Contains(profile) ? (profile, false)
        : fallback is not null && Contains(fallback) ? (fallback, true)
        : (ProfileIds.Auto, true);

    /// <summary>Renders with an available profile (see <see cref="Resolve"/>) or Auto.</summary>
    public PasteOutput Render(string id, string html, AutoTextFormat textFormat)
    {
        if (id == ProfileIds.Auto) return renderer.RenderAuto(html, textFormat);
        var profile = ProfileIds.IsCore(id) ? Core[id]
            : installed.TryGetValue(id, out var found) ? found
            : throw new ArgumentException($"{id} is not available", nameof(id));
        return renderer.Render(profile, html);
    }

    private static PasteProfile LoadOfficial(string id)
    {
        var result = ProfileLoader.Parse(OfficialProfiles.BundledJson(id));
        if (result.Profile is not { } profile || profile.Id != id)
            throw new InvalidOperationException($"bundled {id} does not load: {string.Join("; ", result.Errors)}");
        return profile;
    }
}
