using System;
using System.Collections.Generic;
using System.Linq;
using TextTemplateManager.Common;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Pasting;

namespace TextTemplateManager.Services.Platform;

/// <summary>Paste profiles as the connector serves them: protocol 4 asks by profile id, older clients by mode name,
/// mapped like data without profile fields. One output per request, never RTF.</summary>
public static class ConnectorProfiles
{
    // Core profiles in the order the extension lists them; the RTF one is left out, it sends the same as Plaintext.
    private static readonly string[] CoreOrder = [ProfileIds.Html, ProfileIds.Markdown, ProfileIds.Plaintext];

    /// <summary>The profiles a client can ask for: Auto, the installed ones by name, then the core ones.</summary>
    public static List<ProfileDto> List(ProfileSet profiles)
    {
        var list = new List<ProfileDto> { new(ProfileIds.Auto, PasteModeLabel.Invariant(PasteMode.Auto), "text/html") };
        list.AddRange(profiles.All
            .Where(p => !ProfileIds.IsCore(p.Id) && p.Output is not { Slot: ProfileSlot.Rtf })
            .Select(p => Dto(profiles, p))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase));
        list.AddRange(CoreOrder.Select(id => Dto(profiles, profiles.Core[id])));
        return list;
    }

    // A composite sends its HTML slot if it has one, else its text.
    private static ProfileDto Dto(ProfileSet profiles, PasteProfile p) => new(p.Id, PasteOptions.DisplayName(profiles, p),
        p.Output is { } output ? ProfileRenderer.ContentType(output)
        : profiles.Render(p.Id, "", AutoTextFormat.Plaintext).ForConnector.ContentType);

    /// <summary>A template's own profile, and whether it is missing here.</summary>
    public static (string Profile, bool? Missing) Describe(ProfileSet profiles, PasteChoice paste) =>
        (paste.ProfileId, profiles.Contains(paste.ProfileId) ? null : true);

    /// <summary>What a request asks for: a profile id, else a mode name, else the template's own. An unknown mode
    /// name means the template's own, as it always did.</summary>
    public static (string Profile, string? Fallback) Requested(PasteChoice own, string? mode, string? profile)
    {
        if (!IsDefault(profile))
            return profile == own.ProfileId ? (profile, own.FallbackId) : (profile!, null);
        if (!IsDefault(mode) && Enum.TryParse<PasteMode>(mode, ignoreCase: true, out var m) && Enum.IsDefined(m))
            return (PasteFields.ProfileFor(m), PasteFields.FallbackFor(m));
        return (own.ProfileId, own.FallbackId);
    }

    /// <summary>A profile id a client may ask for; "default" and an empty value mean the template's own.</summary>
    public static bool IsValidRequest(string? profile) => IsDefault(profile) || ProfileIds.IsWellFormed(profile!);

    /// <summary>Renders already sanitized template HTML for a request. Mode is the legacy name of what was asked
    /// for; Missing is set when that isn't installed and its fallback, or Auto, was sent instead.</summary>
    public static (string Mode, string Profile, bool? Missing, string Content, string ContentType) Render(
        ProfileSet profiles, PasteChoice own, string? mode, string? profile, string sanitizedHtml)
    {
        var (asked, fallback) = Requested(own, mode, profile);
        var (used, missing) = profiles.Resolve(asked, fallback);
        var (content, contentType) = profiles.Render(used, PasteService.PrepareContent(sanitizedHtml), AutoTextFormat.Plaintext).ForConnector;
        return (PasteFields.LegacyMode(asked, fallback).ToString(), asked, missing ? true : null, content, contentType);
    }

    private static bool IsDefault(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Equals("default", StringComparison.OrdinalIgnoreCase);
}
