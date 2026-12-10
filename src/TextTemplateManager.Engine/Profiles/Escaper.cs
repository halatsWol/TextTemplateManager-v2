using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TextTemplateManager.Engine.Profiles;

public enum EscapeContext { Text, Url, Attribute, Code }

/// <summary>A profile's escape rules resolved against their base set. Escaping is one pass over the text, longest match
/// first, so a replacement is never escaped again; a profile's own rule wins over a base rule with the same match.</summary>
public sealed class Escaper
{
    private sealed record Rule(string Match, string Replace, bool AtLineStart);

    // Utf16Signed: the format is written once per UTF-16 unit with {dec} as a signed 16-bit number, the way RTF's
    // \uN wants it; only the rtf base set uses it.
    private sealed record Codepoints(int First, int Last, string Format, string Range, bool Utf16Signed = false);

    // NumberMarkers: at a line start, 1-9 digits followed by '.' or ')' get the mark escaped (CommonMark's ordered
    // list marker), which literal rules can't express. Removed like a rule, by "1." or "1)".
    private sealed record BaseSet(Dictionary<EscapeContext, Rule[]> Rules, Codepoints[] Codepoints, bool NumberMarkers = false);

    private static readonly string[] NumberMarkerNames = ["1.", "1)"];

    private static readonly EscapeContext[] Contexts = [EscapeContext.Text, EscapeContext.Url, EscapeContext.Attribute, EscapeContext.Code];

    private static Rule R(string match, string replace, bool atLineStart = false) => new(match, replace, atLineStart);

    private static BaseSet Set(Rule[]? text = null, Rule[]? url = null, Rule[]? attribute = null, Rule[]? code = null, Codepoints[]? codepoints = null) =>
        new(new() { [EscapeContext.Text] = text ?? [], [EscapeContext.Url] = url ?? [], [EscapeContext.Attribute] = attribute ?? [], [EscapeContext.Code] = code ?? [] },
            codepoints ?? []);

    private static readonly Rule[] HtmlText = [R("&", "&amp;"), R("<", "&lt;"), R(">", "&gt;")];
    private static readonly Rule[] RtfAll = [R("\\", "\\\\"), R("{", "\\{"), R("}", "\\}"), R("\r", ""), R("\n", "\\line "), R("\t", "\\tab ")];

    private static readonly Dictionary<string, BaseSet> Bases = new(StringComparer.Ordinal)
    {
        ["none"] = Set(),
        ["markdown"] = Set(
            text:
            [
                R("\\", "\\\\"), R("*", "\\*"), R("_", "\\_"), R("`", "\\`"), R("[", "\\["), R("]", "\\]"), R("<", "\\<"), R("~", "\\~"), R("|", "\\|"),
                R("#", "\\#", true), R("-", "\\-", true), R("+", "\\+", true), R(">", "\\>", true),
            ],
            url: [R(" ", "%20"), R("(", "%28"), R(")", "%29"), R("<", "%3C"), R(">", "%3E")]) with { NumberMarkers = true },
        ["html"] = Set(
            text: HtmlText,
            url: [.. HtmlText, R("\"", "&quot;"), R("'", "&#39;")],
            attribute: [.. HtmlText, R("\"", "&quot;"), R("'", "&#39;")],
            code: HtmlText),
        ["xml"] = Set(
            text: HtmlText,
            url: [.. HtmlText, R("\"", "&quot;"), R("'", "&apos;")],
            attribute: [.. HtmlText, R("\"", "&quot;"), R("'", "&apos;")],
            code: HtmlText),
        ["rtf"] = Set(RtfAll, RtfAll, RtfAll, RtfAll, [new(0x80, 0x10FFFF, "\\u{dec}?", "U+0080-U+10FFFF", Utf16Signed: true)]),
    };

    public static IReadOnlyCollection<string> BaseNames => Bases.Keys;

    public static readonly Escaper None = new(null);

    private readonly Dictionary<EscapeContext, Dictionary<char, Rule[]>> rules = [];
    private readonly Codepoints[] codepoints;
    private readonly bool numberMarkers;

    /// <param name="defaultBase">The base set used when the output has no escapes of its own.</param>
    public static Escaper For(EscapeRules? escapes, string defaultBase = "none") =>
        new(escapes ?? new EscapeRules(defaultBase, [], [], [], [], [], []));

    private Escaper(EscapeRules? escapes)
    {
        var baseSet = Bases[escapes?.Extends ?? "none"];
        var removed = new HashSet<string>(escapes?.Remove ?? [], StringComparer.Ordinal);

        foreach (var context in Contexts)
        {
            var own = (escapes is null ? [] : Own(escapes, context)).Select(r => new Rule(r.Match, r.Replace, r.AtLineStart)).ToList();
            var inherited = baseSet.Rules[context]
                .Where(b => !removed.Contains(b.Match) && !own.Any(o => o.Match == b.Match && o.AtLineStart == b.AtLineStart));

            // Stable sort: longest first, line-start rules before general ones of the same length, own before base.
            rules[context] = own.Concat(inherited)
                .OrderByDescending(r => r.Match.Length)
                .ThenByDescending(r => r.AtLineStart)
                .GroupBy(r => r.Match[0])
                .ToDictionary(g => g.Key, g => g.ToArray());
        }

        codepoints =
        [
            .. (escapes?.Codepoints ?? []).Select(c => new Codepoints(c.First, c.Last, c.Format, "")),
            .. baseSet.Codepoints.Where(c => !removed.Contains(c.Range)),
        ];
        numberMarkers = baseSet.NumberMarkers && !NumberMarkerNames.Any(removed.Contains);
    }

    private static IReadOnlyList<EscapeRule> Own(EscapeRules e, EscapeContext context) => context switch
    {
        EscapeContext.Url => e.Url,
        EscapeContext.Attribute => e.Attribute,
        EscapeContext.Code => e.Code,
        _ => e.Text,
    };

    public string Escape(string text, EscapeContext context, bool atLineStart = true)
    {
        var sb = new StringBuilder(text.Length + 8);
        Escape(text, context, atLineStart, sb);
        return sb.ToString();
    }

    /// <summary>Appends the escaped text. A line starts where <paramref name="atLineStart"/> says for the first character,
    /// and after every line break written to <paramref name="output"/> by this call.</summary>
    public void Escape(string text, EscapeContext context, bool atLineStart, StringBuilder output)
    {
        var byFirst = rules[context];
        int start = output.Length;
        int i = 0;
        while (i < text.Length)
        {
            bool lineStart = output.Length == start ? atLineStart : output[^1] == '\n';
            if (Match(byFirst, text, i, lineStart) is { } rule)
            {
                output.Append(rule.Replace);
                i += rule.Match.Length;
                continue;
            }
            if (lineStart && numberMarkers && context == EscapeContext.Text && NumberMarker(text, i) is int digits)
            {
                output.Append(text, i, digits).Append('\\').Append(text[i + digits]);
                i += digits + 1;
                continue;
            }

            // A lone surrogate decodes as U+FFFD with length 1 and is written through unchanged.
            bool valid = Rune.DecodeFromUtf16(text.AsSpan(i), out var rune, out int length) == System.Buffers.OperationStatus.Done;
            if (valid && codepoints.FirstOrDefault(c => rune.Value >= c.First && rune.Value <= c.Last) is { } cp)
                AppendCodepoint(output, cp, text.Substring(i, length), rune.Value);
            else
                output.Append(text, i, length);
            i += length;
        }
    }

    // The digit count of a list marker at i: 1-9 digits, then '.' or ')', then whitespace or the end of the text.
    private static int? NumberMarker(string text, int i)
    {
        int digits = 0;
        while (i + digits < text.Length && char.IsAsciiDigit(text[i + digits])) digits++;
        if (digits is 0 or > 9 || i + digits >= text.Length || text[i + digits] is not ('.' or ')')) return null;
        int after = i + digits + 1;
        return after == text.Length || char.IsWhiteSpace(text[after]) ? digits : null;
    }

    private static Rule? Match(Dictionary<char, Rule[]> byFirst, string text, int i, bool lineStart)
    {
        if (!byFirst.TryGetValue(text[i], out var candidates)) return null;
        foreach (var rule in candidates)
        {
            if (rule.AtLineStart && !lineStart) continue;
            if (string.CompareOrdinal(text, i, rule.Match, 0, rule.Match.Length) == 0) return rule;
        }
        return null;
    }

    private static void AppendCodepoint(StringBuilder output, Codepoints cp, string chars, int value)
    {
        if (cp.Utf16Signed)
        {
            foreach (char unit in chars) output.Append(Format(cp.Format, ((short)unit).ToString(CultureInfo.InvariantCulture), unit, chars));
            return;
        }
        output.Append(Format(cp.Format, value.ToString(CultureInfo.InvariantCulture), value, chars));
    }

    private static string Format(string format, string dec, int value, string chars) => format
        .Replace("{dec}", dec, StringComparison.Ordinal)
        .Replace("{hex}", value.ToString("X4", CultureInfo.InvariantCulture), StringComparison.Ordinal)
        .Replace("{char}", chars, StringComparison.Ordinal);
}
