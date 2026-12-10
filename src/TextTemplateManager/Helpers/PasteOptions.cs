using System;
using System.Collections.Generic;
using System.Linq;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Models;

namespace TextTemplateManager.Helpers;

/// <summary>An entry of a paste mode list. <paramref name="Paste"/> is null for a sync folder's "App default".</summary>
public sealed record PasteOption(string Label, PasteChoice? Paste);

/// <summary>The paste profiles as the menus and drop-downs show them.</summary>
public static class PasteOptions
{
    // Core profiles in display order, after Auto and the installed ones.
    private static readonly string[] CoreOrder = [ProfileIds.Html, ProfileIds.Rtf, ProfileIds.Markdown, ProfileIds.Plaintext];

    /// <summary>Auto, the installed profiles by name, then the core ones.</summary>
    public static List<PasteOption> All(ProfileSet profiles)
    {
        var installed = profiles.All.Where(p => !ProfileIds.IsCore(p.Id)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase);
        var options = new List<PasteOption> { Option(profiles, ProfileIds.Auto, null) };
        options.AddRange(installed.Select(p => Option(profiles, p.Id, p.Fallback)));
        options.AddRange(CoreOrder.Select(id => Option(profiles, id, null)));
        return options;
    }

    /// <summary>A drop-down's entries and the index of <paramref name="current"/>. One that isn't installed gets an
    /// entry of its own at the end, so opening the list never changes it.</summary>
    public static (List<PasteOption> Options, int Selected) For(ProfileSet profiles, PasteChoice? current, string? appDefault = null)
    {
        var options = All(profiles);
        if (appDefault != null) options.Insert(0, new(appDefault, null));
        int selected = options.FindIndex(o => o.Paste?.ProfileId == current?.ProfileId);
        if (selected >= 0 || current is not { } missing) return (options, Math.Max(selected, 0));
        options.Add(new(Label(profiles, missing), missing));
        return (options, options.Count - 1);
    }

    /// <summary>The profile's name; for a missing one also what is pasted instead.</summary>
    public static string Label(ProfileSet profiles, PasteChoice paste)
    {
        var (used, missing) = profiles.Resolve(paste.ProfileId, paste.FallbackId);
        return missing ? Loc.Format("PasteMode_Missing", paste.ProfileId, Name(profiles, used)) : Name(profiles, used);
    }

    /// <summary>Why a template pastes something other than its profile (the badge in the tree, the paste notice);
    /// null when the profile is installed.</summary>
    public static string? MissingText(ProfileSet profiles, PasteChoice paste)
    {
        var (used, missing) = profiles.Resolve(paste.ProfileId, paste.FallbackId);
        return missing ? Loc.Format("PasteProfile_MissingText", paste.ProfileId, Name(profiles, used)) : null;
    }

    private static PasteOption Option(ProfileSet profiles, string id, string? fallback) =>
        new(Name(profiles, id), PasteChoice.For(id, fallback));

    private static string Name(ProfileSet profiles, string id) => id switch
    {
        ProfileIds.Auto => Loc.Get("PasteMode_Auto"),
        ProfileIds.Plaintext => Loc.Get("PasteMode_Plaintext"),
        _ => profiles.All.First(p => p.Id == id).Name,
    };
}
