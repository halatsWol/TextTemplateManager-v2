using System;
using System.Collections.Generic;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>Official profiles shipped in the package beside the core ones, for the app's Official store.</summary>
public static class OfficialProfiles
{
    public static readonly IReadOnlyList<string> Bundled = [ProfileIds.HtmlAtlassian];

    /// <summary>The profile.json of a bundled official profile as shipped.</summary>
    public static string BundledJson(string id) =>
        CoreProfiles.Resource($"Profiles.Official.{id}.json") ?? throw new ArgumentException($"{id} is not a bundled official profile", nameof(id));
}
