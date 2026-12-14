using HtmlAgilityPack;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The "rules" engine: writes the editor's HTML through a profile's block and inline templates. An element
/// without a template falls back to its content.</summary>
/// <remarks>Text from the template is literal; only text from the HTML is escaped, after the whole output is put together,
/// so atLineStart rules see where the text really lands and nothing is escaped twice.</remarks>
public static class RulesEngine
{
    // Context null: literal template text. LinePrefix: a ":line" prefix, after which a line still counts as starting.
    private readonly record struct Piece(string Text, EscapeContext? Context, bool LinePrefix = false);

    internal static readonly Regex Placeholder = new(@"\{([A-Za-z0-9_]+)\}", RegexOptions.Compiled);
    internal static readonly Regex ColorProperty = new(@"(?<![\w-])color\s*:\s*(#[0-9a-fA-F]{3,8})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    internal static readonly Regex BackgroundProperty = new(@"background(?:-color)?\s*:\s*(#[0-9a-fA-F]{3,8})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ManyLineBreaks = new(@"\n{3,}", RegexOptions.Compiled);
    internal static readonly HashSet<string> PanelTypes = new(StringComparer.Ordinal) { "info", "note", "success", "warning", "error" };

    /// <summary>The base escape set an output without escapes of its own gets.</summary>
    public static string DefaultEscapeBase(ProfileSlot slot) => slot switch
    {
        ProfileSlot.Html => "html",
        ProfileSlot.Rtf => "rtf",
        _ => "none",
    };

    public static string Render(string? html, ProfileOutput output)
    {
        if (output.Engine != OutputEngine.Rules) throw new ArgumentException("not a rules output", nameof(output));

        var pieces = new List<Piece>();
        if (!string.IsNullOrWhiteSpace(html))
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(html);
            new Writer(output).Children(doc.DocumentNode, pieces, depth: 0);
        }

        var escaper = Escaper.For(output.Escapes, DefaultEscapeBase(output.Slot));
        var sb = new StringBuilder();
        int prefixEnd = -1;
        foreach (var piece in pieces)
        {
            bool lineStart = sb.Length == 0 || sb[^1] == '\n' || sb.Length == prefixEnd;
            if (piece.Context is { } context) escaper.Escape(piece.Text, context, lineStart, sb);
            else sb.Append(piece.Text);
            if (piece.LinePrefix && lineStart) prefixEnd = sb.Length;
        }

        return Frame(sb.ToString().Trim('\r', '\n'), output);
    }

    /// <summary>The output's blankLines, header and footer, applied to finished content; builtin converters get them too.</summary>
    internal static string Frame(string content, ProfileOutput output)
    {
        if (output.BlankLines == BlankLines.Merge) content = ManyLineBreaks.Replace(content, "\n\n");
        return (output.Header ?? "") + content + (output.Footer ?? "");
    }

    private sealed class Writer(ProfileOutput output)
    {
        public void Children(HtmlNode node, List<Piece> into, int depth, EscapeContext text = EscapeContext.Text)
        {
            foreach (var child in node.ChildNodes) Node(child, into, depth, text);
        }

        private void Node(HtmlNode node, List<Piece> into, int depth, EscapeContext text)
        {
            if (node.NodeType == HtmlNodeType.Text)
            {
                // Outside <pre> a line break in the source is only HTML whitespace.
                string decoded = WebUtility.HtmlDecode(node.InnerText).Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
                if (decoded.Length > 0) into.Add(new Piece(decoded, text));
                return;
            }
            if (node.NodeType != HtmlNodeType.Element) return;

            switch (node.Name.ToLowerInvariant())
            {
                case "p":
                    var content = Inner(node, depth, text);
                    bool isEmpty = content.All(p => p.Text.Length == 0) && output.Blocks.ContainsKey("p:empty");
                    Block(into, isEmpty ? "p:empty" : "p", content);
                    break;

                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    int level = node.Name[1] - '0';
                    Block(into, "h", Inner(node, depth, text), ("level", Literal(level.ToString(CultureInfo.InvariantCulture))), ("hashes", Literal(new string('#', level))));
                    break;

                case "ul" or "ol":
                    List(node, into, depth);
                    break;

                case "li": // outside a list
                    Item(node, "li:ul", 1, into, depth);
                    break;

                case "pre":
                    string code = WebUtility.HtmlDecode(node.InnerText).Replace("\r\n", "\n").Trim('\n');
                    Block(into, "pre", [new Piece(code, EscapeContext.Code)]);
                    break;

                case "blockquote":
                    Block(into, "blockquote", PrefixLines(Inner(node, depth, text), "blockquote:line"));
                    break;

                case "table" or "tr" or "td" or "th":
                    Block(into, node.Name.ToLowerInvariant(), Inner(node, depth, text));
                    break;

                case "hr" or "br":
                    Block(into, node.Name.ToLowerInvariant(), []);
                    break;

                case "div" when node.GetAttributeValue("data-panel-type", "") is { Length: > 0 } panelType:
                    string type = PanelTypes.Contains(panelType.ToLowerInvariant()) ? panelType.ToLowerInvariant() : "info";
                    var style = PanelHtml.StyleFor(type);
                    Block(into, "panel", PrefixLines(Inner(node, depth, text), "panel:line"), ("type", Literal(type)), ("emoji", Literal(style.Emoji)),
                        ("background", Literal(style.Bg)), ("accent", Literal(style.Accent)));
                    break;

                case "strong" or "b": Mark(into, "strong", Inner(node, depth, text)); break;
                case "em" or "i": Mark(into, "em", Inner(node, depth, text)); break;
                case "u": Mark(into, "u", Inner(node, depth, text)); break;
                case "s" or "del" or "strike": Mark(into, "s", Inner(node, depth, text)); break;
                case "code": Mark(into, "code", Inner(node, depth, EscapeContext.Code)); break;

                case "a":
                    string href = WebUtility.HtmlDecode(node.GetAttributeValue("href", ""));
                    Mark(into, "a", Inner(node, depth, text), ("href", [new Piece(href, EscapeContext.Url)]));
                    break;

                case "span" or "mark":
                    Colored(node, into, depth, text);
                    break;

                default:
                    Children(node, into, depth, text);
                    break;
            }
        }

        private List<Piece> Inner(HtmlNode node, int depth, EscapeContext text)
        {
            var pieces = new List<Piece>();
            Children(node, pieces, depth, text);
            return pieces;
        }

        private static List<Piece> Literal(string text) => [new Piece(text, null)];

        // Writes the key's prefix at the start of every line of the content; an empty line gets it without trailing
        // spaces ("> > " nests to ">" on blank lines). Line breaks before and after the content stay unprefixed, so the
        // block template decides the spacing around it.
        private List<Piece> PrefixLines(List<Piece> content, string key)
        {
            if (!output.Blocks.TryGetValue(key, out var prefix) || prefix.Length == 0) return content;

            string all = string.Concat(content.Select(p => p.Text));
            int lead = all.Length - all.TrimStart('\r', '\n').Length, trail = all.Length - all.TrimEnd('\r', '\n').Length;
            if (lead == all.Length) return content;

            var result = Slice(content, 0, lead);
            bool atLineStart = true;
            foreach (var piece in Slice(content, lead, all.Length - trail))
            {
                int pos = 0;
                while (pos < piece.Text.Length)
                {
                    int newline = piece.Text.IndexOf('\n', pos);
                    int end = newline < 0 ? piece.Text.Length : newline + 1;
                    string segment = piece.Text[pos..end];
                    if (atLineStart)
                        result.Add(new Piece(segment.TrimStart('\r') == "\n" ? prefix.TrimEnd() : prefix, null, LinePrefix: true));
                    result.Add(piece with { Text = segment });
                    atLineStart = newline >= 0;
                    pos = end;
                }
            }
            result.AddRange(Slice(content, all.Length - trail, all.Length));
            return result;
        }

        // Background outside, text colour inside, when one element carries both.
        private void Colored(HtmlNode node, List<Piece> into, int depth, EscapeContext text)
        {
            string style = node.GetAttributeValue("style", "");
            string? background = BackgroundProperty.Match(style) is { Success: true } b ? b.Groups[1].Value
                : node.Name == "mark" && node.GetAttributeValue("data-color", "") is { Length: > 0 } d && d.StartsWith('#') ? d : null;
            string? color = ColorProperty.Match(style) is { Success: true } c ? c.Groups[1].Value : null;
            if (color is not null && output.TextColors is { } palette) color = ColorPalette.Snap(color, palette);

            var content = Inner(node, depth, text);
            if (color is not null) content = MarkInto("color", content, ("color", [new Piece(color, EscapeContext.Attribute)]));
            if (background is not null) content = MarkInto("background", content, ("color", [new Piece(background, EscapeContext.Attribute)]));
            into.AddRange(content);
        }

        private void List(HtmlNode list, List<Piece> into, int depth)
        {
            bool ordered = list.Name.Equals("ol", StringComparison.OrdinalIgnoreCase);
            int n = ordered && int.TryParse(list.GetAttributeValue("start", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int start) ? start : 1;
            foreach (var li in list.ChildNodes.Where(c => c.Name.Equals("li", StringComparison.OrdinalIgnoreCase)))
                Item(li, ordered ? "li:ol" : "li:ul", n++, into, depth);
        }

        // The item's own text goes into its template; nested lists follow it one level deeper. Several paragraphs in
        // one item are joined by a line break indented to the next level.
        private void Item(HtmlNode li, string key, int n, List<Piece> into, int depth)
        {
            string continuation = "\n" + Indent(depth + 1);
            var content = new List<Piece>();
            var nested = new List<HtmlNode>();
            bool firstParagraph = true;
            foreach (var child in li.ChildNodes)
            {
                if (child.Name is "ul" or "ol") { nested.Add(child); continue; }
                if (child.Name == "p")
                {
                    if (!firstParagraph) content.Add(new Piece(continuation, null));
                    firstParagraph = false;
                    Children(child, content, depth);
                    continue;
                }
                Node(child, content, depth, EscapeContext.Text);
            }

            Block(into, key, content, ("indent", Literal(Indent(depth))), ("n", Literal(n.ToString(CultureInfo.InvariantCulture))));
            foreach (var list in nested) List(list, into, depth + 1);
        }

        private static string Indent(int depth) => new(' ', depth * 2);

        private void Block(List<Piece> into, string key, List<Piece> content, params (string Name, List<Piece> Value)[] values)
        {
            if (output.Blocks.TryGetValue(key, out var template)) Expand(into, template, content, values);
            else into.AddRange(content);
        }

        private void Mark(List<Piece> into, string key, List<Piece> content, params (string Name, List<Piece> Value)[] values) =>
            into.AddRange(MarkInto(key, content, values));

        // Whitespace at the edges moves outside the mark, since Markdown ignores "** bold**"; whitespace-only content
        // gets no mark at all.
        private List<Piece> MarkInto(string key, List<Piece> content, params (string Name, List<Piece> Value)[] values)
        {
            if (!output.Inline.TryGetValue(key, out var template)) return content;

            string all = string.Concat(content.Select(p => p.Text));
            int lead = all.Length - all.TrimStart().Length, trail = all.Length - all.TrimEnd().Length;
            if (lead == all.Length) return content;

            var result = new List<Piece>();
            if (lead > 0) result.Add(new Piece(all[..lead], content[0].Context));
            Expand(result, template, Slice(content, lead, all.Length - trail), values);
            if (trail > 0) result.Add(new Piece(all[^trail..], content[^1].Context));
            return result;
        }

        // The pieces covering characters [from, to) of their concatenated text.
        private static List<Piece> Slice(List<Piece> pieces, int from, int to)
        {
            var result = new List<Piece>();
            int pos = 0;
            foreach (var p in pieces)
            {
                int start = Math.Max(from, pos), end = Math.Min(to, pos + p.Text.Length);
                if (start < end) result.Add(p with { Text = p.Text[(start - pos)..(end - pos)] });
                pos += p.Text.Length;
            }
            return result;
        }

        private static void Expand(List<Piece> into, string template, List<Piece> content, (string Name, List<Piece> Value)[] values)
        {
            int pos = 0;
            foreach (Match m in Placeholder.Matches(template))
            {
                string name = m.Groups[1].Value;
                var value = name == "content" ? content : values.FirstOrDefault(v => v.Name == name).Value;
                if (value is null) continue; // not a placeholder of this key; the loader refuses such files
                if (m.Index > pos) into.Add(new Piece(template[pos..m.Index], null));
                into.AddRange(value);
                pos = m.Index + m.Length;
            }
            if (pos < template.Length) into.Add(new Piece(template[pos..], null));
        }
    }
}
