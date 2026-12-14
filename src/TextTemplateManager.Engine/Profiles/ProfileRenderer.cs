using System;
using System.Diagnostics;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>Which core profile fills Auto's text slot; a setting per PC.</summary>
public enum AutoTextFormat { Plaintext, Markdown }

/// <summary>What one paste puts on the clipboard. Text is always there; HTML and RTF only when the profile fills them
/// (null or empty: left out). <see cref="Primary"/> is the slot the profile is about, the one the browser connector
/// gets.</summary>
public sealed record PasteOutput(string Text, string? Html, string? Rtf, ProfileSlot Primary, string ContentType)
{
    public string PrimaryContent => this[Primary];

    /// <summary>What a slot holds; empty when it is left out.</summary>
    public string this[ProfileSlot slot] => slot switch
    {
        ProfileSlot.Html => Html ?? "",
        ProfileSlot.Rtf => Rtf ?? "",
        _ => Text,
    };

    /// <summary>The one output the browser connector sends. RTF never: web editors don't read it, so an RTF profile
    /// sends its text.</summary>
    public (string Content, string ContentType) ForConnector =>
        Primary == ProfileSlot.Rtf ? (Text, "text/plain") : (PrimaryContent, ContentType);
}

/// <summary>Runs a profile, or the Auto mode, over a template's prepared HTML (variables filled in, colours
/// normalised).</summary>
public sealed class ProfileRenderer(CoreProfiles core)
{
    public static ProfileRenderer Default { get; } = new(CoreProfiles.Bundled);

    /// <summary>A single profile fills its own slot; next to HTML or RTF the text comes from marflow.plaintext.</summary>
    public PasteOutput Render(PasteProfile profile, string html)
    {
        if (profile.Output is not { } output) throw new NotSupportedException("a composite needs its parts, see ProfileSet.Render");

        string content = RenderOutput(output, html);
        string type = ContentType(output);
        return output.Slot switch
        {
            ProfileSlot.Html => new(PlainText(html), content, null, ProfileSlot.Html, type),
            ProfileSlot.Rtf => new(PlainText(html), null, content, ProfileSlot.Rtf, type),
            _ => new(content, null, null, ProfileSlot.Text, type),
        };
    }

    /// <summary>HTML from marflow.html, RTF from marflow.rtf, text from marflow.plaintext or marflow.markdown.</summary>
    public PasteOutput RenderAuto(string html, AutoTextFormat textFormat)
    {
        string textId = textFormat == AutoTextFormat.Markdown ? ProfileIds.Markdown : ProfileIds.Plaintext;
        return new(
            RenderOutput(core[textId].Output!, html),
            RenderOutput(core[ProfileIds.Html].Output!, html),
            RenderOutput(core[ProfileIds.Rtf].Output!, html),
            ProfileSlot.Html,
            "text/html");
    }

    private string PlainText(string html) => RenderOutput(core[ProfileIds.Plaintext].Output!, html);

    public static string RenderOutput(ProfileOutput output, string html) => output.Engine switch
    {
        OutputEngine.Rules => RulesEngine.Render(html, output),
        OutputEngine.Html => HtmlEngine.Render(html, output),
        _ => SafeBuiltin(output, html),
    };

    // A paste never fails because of a core converter: a throwing one leaves its slot empty, as the RTF converter
    // always did.
    private static string SafeBuiltin(ProfileOutput output, string html)
    {
        try { return BuiltinConverters.Run(output, html); }
        catch (Exception ex) when (ex is not ArgumentException)
        {
            Debug.WriteLine($"[PROFILES] builtin:{output.BuiltinName} failed: {ex.Message}");
            return string.Empty;
        }
    }

    /// <summary>The MIME type of an output, for the browser connector.</summary>
    public static string ContentType(ProfileOutput output) => output.Slot switch
    {
        ProfileSlot.Html => "text/html",
        ProfileSlot.Rtf => "application/rtf",
        _ when output.BuiltinName == "markdown" || output.Escapes?.Extends == "markdown" => "text/markdown",
        _ => "text/plain",
    };
}
