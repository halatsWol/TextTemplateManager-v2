using System;
using System.Collections.Generic;
using System.Linq;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>Profile ids and names with a fixed meaning.</summary>
public static class ProfileIds
{
    public const string Plaintext = "marflow.plaintext";
    public const string Markdown = "marflow.markdown";
    public const string Rtf = "marflow.rtf";
    public const string Html = "marflow.html";
    public const string HtmlAtlassian = "marflow.html-atlassian";

    /// <summary>The Auto mode: built into the app, never a file.</summary>
    public const string Auto = "marflow.auto";

    public const string OfficialPrefix = "marflow";
    public const string CompositeSegment = "composite";

    /// <summary>The fallback targets: bundled forever, no fallback of their own.</summary>
    public static readonly IReadOnlyList<string> Core = [Plaintext, Markdown, Rtf, Html];

    public static bool IsCore(string id) => Core.Contains(id);

    /// <summary>The slot each core profile fills.</summary>
    public static ProfileSlot CoreSlot(string id) => id switch
    {
        Plaintext or Markdown => ProfileSlot.Text,
        Rtf => ProfileSlot.Rtf,
        Html => ProfileSlot.Html,
        _ => throw new ArgumentException($"{id} is not a core profile", nameof(id)),
    };

    /// <summary>"Auto" in every UI language (en, de, es, fr, hu, it). No profile may take one of these names; the
    /// app's tests keep the list in step with its PasteMode_Auto texts.</summary>
    public static readonly IReadOnlyList<string> ReservedNames =
        ["Auto", "Automatisch", "Automático", "Automatique", "Automatikus", "Automatica"];

    public static bool IsReservedName(string name) =>
        ReservedNames.Any(r => string.Equals(r, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Lowercase segments of a-z, 0-9 and '-', separated by dots, at least two of them.</summary>
    public static bool IsWellFormed(string id)
    {
        var segments = id.Split('.');
        return segments.Length >= 2 && segments.All(s => s.Length > 0 && s.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'));
    }

    /// <summary>Whether the id has the composite form &lt;prefix&gt;.composite.&lt;name&gt;; also true for any id with a
    /// composite segment, so such an id is never taken for a single profile.</summary>
    public static bool LooksComposite(string id) => id.Split('.').Skip(1).Contains(CompositeSegment);
}
