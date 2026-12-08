using System;
using System.Collections.Generic;
using System.Text.Json;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The C# converters a profile can run as engine "builtin:&lt;name&gt;": the core profiles wrap them. A profile
/// can set their options, not change their code.</summary>
public static class BuiltinConverters
{
    /// <param name="Slot">The one slot the converter's output fits.</param>
    /// <param name="Options">Option name → allowed values; the first is the default.</param>
    public sealed record Builtin(ProfileSlot Slot, IReadOnlyDictionary<string, string[]> Options, Func<string, Func<string, string>, string> Convert);

    public static readonly IReadOnlyDictionary<string, Builtin> All = new Dictionary<string, Builtin>(StringComparer.Ordinal)
    {
        ["plaintext"] = new(ProfileSlot.Text,
            new Dictionary<string, string[]> { ["blankLines"] = ["merge", "keep"] },
            (html, option) => HtmlUtils.ToPlainText(html, mergeBlankLines: option("blankLines") == "merge")),
        ["markdown"] = new(ProfileSlot.Text, new Dictionary<string, string[]>(), (html, _) => HtmlToMarkdown.Convert(html)),
        ["rtf"] = new(ProfileSlot.Rtf, new Dictionary<string, string[]>(), (html, _) => HtmlConverter.ConvertHtmlToRtf(html)),
        ["html"] = new(ProfileSlot.Html, new Dictionary<string, string[]>(), (html, _) => PanelHtml.ToStyledHtml(html)),
    };

    public static string Run(ProfileOutput output, string html)
    {
        if (output.Engine != OutputEngine.Builtin || output.BuiltinName is null || !All.TryGetValue(output.BuiltinName, out var builtin))
            throw new ArgumentException($"not a known builtin output: {output.BuiltinName}", nameof(output));
        return builtin.Convert(html, name => Option(output.Options, name) ?? builtin.Options[name][0]);
    }

    private static string? Option(JsonElement? options, string name) =>
        options is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
