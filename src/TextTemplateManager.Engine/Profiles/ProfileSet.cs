using System;
using System.Collections.Generic;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The profiles a paste can use: the core ones, which can never be missing, Auto, and the installed
/// others, official and custom.</summary>
public sealed class ProfileSet
{
    private readonly Dictionary<string, PasteProfile> installed;
    private readonly HashSet<string> custom;
    private readonly ProfileRenderer renderer;

    /// <param name="custom">Custom profiles; one with a marflow id is left out, it could only pass for an official one.</param>
    public ProfileSet(CoreProfiles core, IEnumerable<PasteProfile> installed, IEnumerable<PasteProfile>? custom = null)
    {
        Core = core;
        var mine = (custom ?? []).Where(p => !p.Id.StartsWith(ProfileIds.OfficialPrefix + ".", StringComparison.Ordinal)).ToList();
        this.installed = installed.Where(p => !ProfileIds.IsCore(p.Id)).Concat(mine).ToDictionary(p => p.Id, StringComparer.Ordinal);
        this.custom = mine.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        renderer = new ProfileRenderer(core);
    }

    /// <summary>The core profiles and the bundled official ones, as shipped in the package.</summary>
    public static ProfileSet Bundled { get; } = new(CoreProfiles.Bundled, OfficialProfiles.Bundled.Select(LoadOfficial));

    /// <summary>The profiles of the official store over the bundled core ones. A bundled profile that
    /// couldn't be installed (a folder that can't be written) is used from the package.</summary>
    public static ProfileSet From(InstalledProfiles store, InstalledProfiles? custom = null) => new(
        CoreProfiles.Bundled.With(store.Profiles),
        store.Profiles.Concat(OfficialProfiles.Bundled.Select(LoadOfficial)).DistinctBy(p => p.Id),
        custom?.Profiles);

    public CoreProfiles Core { get; }

    /// <summary>This set with <paramref name="profile"/> added, or in place of the installed one with its id.</summary>
    public ProfileSet With(PasteProfile profile) => new(Core, installed.Values.Where(p => p.Id != profile.Id && !custom.Contains(p.Id)).Append(profile),
        installed.Values.Where(p => p.Id != profile.Id && custom.Contains(p.Id)));

    /// <summary>Whether a profile is a custom one.</summary>
    public bool IsCustom(string id) => custom.Contains(id);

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
        return profile.Kind == ProfileKind.Composite ? RenderComposite(profile, html, textFormat) : renderer.Render(profile, html);
    }

    /// <summary>The parts of an installed composite that can't paste as defined: not installed, or not producing their
    /// slot's format. Their slots get the part's fallback, else what Auto puts there. Empty for anything else.</summary>
    public IReadOnlyList<ComposePart> MissingParts(string id) =>
        installed.TryGetValue(id, out var profile) ? [.. profile.Compose.Where(part => Usable(part) is null)] : [];

    // Text is always filled, from marflow.plaintext when the composite has no text part; a slot it doesn't name stays
    // empty. The connector gets the HTML slot if there is one, else the text.
    private PasteOutput RenderComposite(PasteProfile profile, string html, AutoTextFormat textFormat)
    {
        var slots = profile.Compose.ToDictionary(part => part.Slot, part => Usable(part) ?? Core[Replacement(part, textFormat)].Output!);
        var text = slots.GetValueOrDefault(ProfileSlot.Text) ?? Core[ProfileIds.Plaintext].Output!;
        var primary = slots.ContainsKey(ProfileSlot.Html) ? ProfileSlot.Html : ProfileSlot.Text;
        string? Run(ProfileSlot slot) => slots.TryGetValue(slot, out var output) ? ProfileRenderer.RenderOutput(output, html) : null;
        return new(ProfileRenderer.RenderOutput(text, html), Run(ProfileSlot.Html), Run(ProfileSlot.Rtf), primary,
            ProfileRenderer.ContentType(primary == ProfileSlot.Html ? slots[ProfileSlot.Html] : text));
    }

    private ProfileOutput? Usable(ComposePart part) =>
        ProfileIds.IsCore(part.From) ? Core[part.From].Output
        : installed.TryGetValue(part.From, out var profile) && profile.Output is { } output && output.Slot == part.Slot ? output
        : null;

    /// <summary>What pastes in a missing part's slot: its fallback, else the core profile Auto puts there.</summary>
    public static string Replacement(ComposePart part, AutoTextFormat textFormat) => part.Fallback ?? part.Slot switch
    {
        ProfileSlot.Html => ProfileIds.Html,
        ProfileSlot.Rtf => ProfileIds.Rtf,
        _ => textFormat == AutoTextFormat.Markdown ? ProfileIds.Markdown : ProfileIds.Plaintext,
    };

    private static PasteProfile LoadOfficial(string id)
    {
        var result = ProfileLoader.Parse(OfficialProfiles.BundledJson(id));
        if (result.Profile is not { } profile || profile.Id != id)
            throw new InvalidOperationException($"bundled {id} does not load: {string.Join("; ", result.Errors)}");
        return profile;
    }
}
