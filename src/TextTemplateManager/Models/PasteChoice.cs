using TextTemplateManager.Common;
using TextTemplateManager.Engine.Profiles;

namespace TextTemplateManager.Models;

/// <summary>The three stored paste fields as one value: the legacy mode older versions use, and the profile id and its
/// fallback, stored only when the mode doesn't already say them (see <see cref="PasteFields"/>).</summary>
public readonly record struct PasteChoice(PasteMode Mode, string? Profile = null, string? Fallback = null)
{
    /// <summary>The profile this choice pastes with.</summary>
    public string ProfileId => PasteFields.Read(this).Profile;

    /// <summary>What is pasted when the profile is missing; null for a profile that can't be missing.</summary>
    public string? FallbackId => PasteFields.Read(this).Fallback;

    public static PasteChoice For(string profile, string? fallback) => PasteFields.Write(profile, fallback);
}

/// <summary>The legacy mapping between the paste mode and profile ids. The mode numbers are frozen (0 Plaintext,
/// 1 Markdown, 2 RTF, 3 HTML, 4 Auto, 5 Jira) and the mapping stays permanently.</summary>
public static class PasteFields
{
    /// <summary>The profile a mode stands for. A number from a newer version pastes as Auto.</summary>
    public static string ProfileFor(PasteMode mode) => mode switch
    {
        PasteMode.Plaintext => ProfileIds.Plaintext,
        PasteMode.Markdown => ProfileIds.Markdown,
        PasteMode.RTF => ProfileIds.Rtf,
        PasteMode.HTML => ProfileIds.Html,
        PasteMode.Jira => ProfileIds.HtmlAtlassian,
        _ => ProfileIds.Auto,
    };

    public static string? FallbackFor(PasteMode mode) => mode == PasteMode.Jira ? ProfileIds.Html : null;

    /// <summary>The mode older versions handle best: the matching one for the core profiles and HTML/Atlassian, Auto
    /// for composites, otherwise the fallback's.</summary>
    public static PasteMode LegacyMode(string profile, string? fallback) => profile switch
    {
        ProfileIds.Plaintext => PasteMode.Plaintext,
        ProfileIds.Markdown => PasteMode.Markdown,
        ProfileIds.Rtf => PasteMode.RTF,
        ProfileIds.Html => PasteMode.HTML,
        ProfileIds.HtmlAtlassian => PasteMode.Jira,
        _ when ProfileIds.LooksComposite(profile) => PasteMode.Auto,
        _ when fallback is not null && fallback != profile => LegacyMode(fallback, null),
        _ => PasteMode.Auto,
    };

    /// <summary>The stored profile counts only while the mode still is what it gives: a mode that differs was changed
    /// by a version that doesn't know profiles, so the mode wins.</summary>
    public static (string Profile, string? Fallback) Read(PasteChoice choice) =>
        choice.Profile is { } profile && LegacyMode(profile, choice.Fallback) == choice.Mode
            ? (profile, choice.Fallback)
            : (ProfileFor(choice.Mode), FallbackFor(choice.Mode));

    public static PasteChoice Write(string profile, string? fallback)
    {
        var mode = LegacyMode(profile, fallback);
        return profile == ProfileFor(mode) && fallback == FallbackFor(mode) ? new(mode) : new(mode, profile, fallback);
    }
}
