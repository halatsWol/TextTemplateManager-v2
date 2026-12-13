using HtmlAgilityPack;
using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The "html" engine: keeps the editor's HTML as it is and replaces only the elements that have a block or
/// inline template. {content} is the element's inner HTML, already written through; the other placeholders are
/// attribute-encoded.</summary>
public static class HtmlEngine
{
    private const string ClosedSliceStart = "<div data-pm-slice=\"0 0 []\">";

    public static string Render(string? html, ProfileOutput output)
    {
        if (output.Engine != OutputEngine.Html) throw new ArgumentException("not an html output", nameof(output));

        string content = html ?? string.Empty;
        bool panels = false;
        if (!string.IsNullOrWhiteSpace(html))
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(html);
            var writer = new Writer(output);
            writer.Children(doc.DocumentNode);
            // Untouched HTML goes out as it came in, not as HtmlAgilityPack writes it again.
            if (writer.Changed) content = doc.DocumentNode.OuterHtml;
            panels = writer.SawPanel;
        }

        content = (output.Header ?? "") + content + (output.Footer ?? "");
        bool wrap = output.ClosedSlice == ClosedSlice.Always || (output.ClosedSlice == ClosedSlice.WithPanels && panels);
        return wrap ? ClosedSliceStart + content + "</div>" : content;
    }

    private sealed class Writer(ProfileOutput output)
    {
        public bool Changed { get; private set; }
        public bool SawPanel { get; private set; }

        public void Children(HtmlNode node)
        {
            foreach (var child in node.ChildNodes.ToList()) Element(child);
        }

        private void Element(HtmlNode node)
        {
            if (node.NodeType != HtmlNodeType.Element) return;
            Children(node);
            if (Replacement(node, node.Name.ToLowerInvariant()) is not { } replacement) return;

            var fragment = new HtmlDocument();
            fragment.LoadHtml(replacement);
            foreach (var n in fragment.DocumentNode.ChildNodes.ToList()) node.ParentNode!.InsertBefore(n, node);
            node.Remove();
            Changed = true;
        }

        private string? Replacement(HtmlNode node, string name)
        {
            switch (name)
            {
                case "p":
                    bool empty = WebUtility.HtmlDecode(node.InnerText).Length == 0 && output.Blocks.ContainsKey("p:empty");
                    return Block(empty ? "p:empty" : "p", node.InnerHtml);

                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    int level = name[1] - '0';
                    return Block("h", node.InnerHtml, ("level", level.ToString(CultureInfo.InvariantCulture)), ("hashes", new string('#', level)));

                case "li":
                    return Item(node);

                case "pre" or "blockquote" or "table" or "tr" or "td" or "th" or "hr" or "br":
                    return Block(name, node.InnerHtml);

                case "div" when node.GetAttributeValue("data-panel-type", "") is { Length: > 0 } panelType:
                    SawPanel = true;
                    string type = RulesEngine.PanelTypes.Contains(panelType.ToLowerInvariant()) ? panelType.ToLowerInvariant() : "info";
                    var style = PanelHtml.StyleFor(type);
                    (string, string)[] values = [("type", type), ("emoji", style.Emoji), ("background", style.Bg), ("accent", style.Accent)];
                    // The lead goes where HTML mode puts the panel's icon: at the start of its first paragraph.
                    if (output.Blocks.TryGetValue("panel:lead", out var lead) && output.Blocks.ContainsKey("panel"))
                    {
                        string text = Expand(lead, "", values);
                        if (node.SelectSingleNode(".//p") is { } first) first.InnerHtml = text + first.InnerHtml;
                        else node.InnerHtml = text + node.InnerHtml;
                    }
                    // A panel holds blocks; bare inline content gets a paragraph.
                    string inner = node.ChildNodes.Any(n => n.NodeType == HtmlNodeType.Element) ? node.InnerHtml : "<p>" + node.InnerHtml + "</p>";
                    return Block("panel", inner, values);

                case "strong" or "b": return Mark("strong", node.InnerHtml);
                case "em" or "i": return Mark("em", node.InnerHtml);
                case "u": return Mark("u", node.InnerHtml);
                case "s" or "del" or "strike": return Mark("s", node.InnerHtml);
                case "code": return Mark("code", node.InnerHtml);
                case "a": return Mark("a", node.InnerHtml, ("href", WebUtility.HtmlDecode(node.GetAttributeValue("href", ""))));
                case "span" or "mark": return Colored(node);
                default: return null;
            }
        }

        private string? Item(HtmlNode li)
        {
            var list = li.ParentNode!;
            bool inList = list.Name is "ul" or "ol";
            bool ordered = list.Name == "ol";
            int first = ordered && int.TryParse(list.GetAttributeValue("start", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int start) ? start : 1;
            int n = inList ? first + list.ChildNodes.Where(c => c.Name == "li").TakeWhile(c => c != li).Count() : 1;
            int depth = Math.Max(0, li.Ancestors().Count(a => a.Name is "ul" or "ol") - 1);
            return Block(ordered ? "li:ol" : "li:ul", li.InnerHtml, ("indent", new string(' ', depth * 2)), ("n", n.ToString(CultureInfo.InvariantCulture)));
        }

        // Background outside, text colour inside, as in the rules engine. A colour without a template is dropped
        // when the other one replaces the element.
        private string? Colored(HtmlNode node)
        {
            string style = node.GetAttributeValue("style", "");
            string? background = RulesEngine.BackgroundProperty.Match(style) is { Success: true } b ? b.Groups[1].Value
                : node.Name == "mark" && node.GetAttributeValue("data-color", "") is { Length: > 0 } d && d.StartsWith('#') ? d : null;
            string? color = RulesEngine.ColorProperty.Match(style) is { Success: true } c ? c.Groups[1].Value : null;
            if (color is not null && output.TextColors is { } palette) color = ColorPalette.Snap(color, palette);

            string? colorTemplate = color is not null && output.Inline.TryGetValue("color", out var ct) ? ct : null;
            string? backgroundTemplate = background is not null && output.Inline.TryGetValue("background", out var bt) ? bt : null;
            if (colorTemplate is null && backgroundTemplate is null) return null;

            string content = node.InnerHtml;
            if (colorTemplate is not null) content = Expand(colorTemplate, content, [("color", color!)]);
            if (backgroundTemplate is not null) content = Expand(backgroundTemplate, content, [("color", background!)]);
            return content;
        }

        private string? Block(string key, string content, params (string Name, string Value)[] values) =>
            output.Blocks.TryGetValue(key, out var template) ? Expand(template, content, values) : null;

        private string? Mark(string key, string content, params (string Name, string Value)[] values) =>
            output.Inline.TryGetValue(key, out var template) ? Expand(template, content, values) : null;

        private static string Expand(string template, string content, (string Name, string Value)[] values) =>
            RulesEngine.Placeholder.Replace(template, m =>
            {
                string name = m.Groups[1].Value;
                if (name == "content") return content;
                return values.FirstOrDefault(v => v.Name == name).Value is { } value ? Attribute(value) : m.Value;
            });

        private static string Attribute(string value) =>
            value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    }
}
