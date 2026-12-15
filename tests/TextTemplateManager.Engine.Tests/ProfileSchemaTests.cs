using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>profile.schema.json, the schema editors use for autocomplete, stays in step with the loader: the same
/// fields everywhere, every profile the loader accepts passes it, and what it forbids the loader refuses too. The
/// loader checks more than a schema can (placeholders per key, names reserved for Auto, part slots of core ids).</summary>
public class ProfileSchemaTests
{
    private static string SchemaPath([CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", "..", "src", "TextTemplateManager.Engine", "Profiles", "profile.schema.json"));

    private static readonly string SchemaText = File.ReadAllText(SchemaPath());
    private static readonly JsonSchema Schema = JsonSchema.FromText(SchemaText);
    private static readonly JsonNode SchemaNode = JsonNode.Parse(SchemaText)!;

    private static EvaluationResults Evaluate(string json)
    {
        // Editors that read a profile's $schema allow its comments, like the loader.
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        return Schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
    }

    private static string Describe(EvaluationResults results) =>
        string.Join("; ", (results.Details ?? []).Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")));

    private static string[] Fields(string pointer) => Sorted(Resolve(pointer)["properties"]!.AsObject().Select(p => p.Key));

    private static JsonNode Resolve(string pointer)
    {
        JsonNode node = SchemaNode;
        foreach (var part in pointer.Split('/', StringSplitOptions.RemoveEmptyEntries)) node = node[part]!;
        return node;
    }

    private static string[] Sorted(IEnumerable<string> fields) => fields.Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void The_schema_is_a_valid_draft_2020_12_schema()
    {
        using var doc = JsonDocument.Parse(SchemaText);
        Assert.True(MetaSchemas.Draft202012.Evaluate(doc.RootElement).IsValid);
    }

    [Fact]
    public void The_schema_names_the_same_fields_as_the_loader()
    {
        Assert.Equal(Sorted(ProfileLoader.TopFields), Fields(""));
        Assert.Equal(Sorted(ProfileLoader.OutputFields), Fields("$defs/output"));
        Assert.Equal(Sorted(ProfileLoader.TextColorFields), Fields("$defs/output/properties/textColors"));
        Assert.Equal(ProfileLoader.ClosedSlices.Keys, Resolve("$defs/output/properties/closedSlice/enum")!.AsArray().Select(n => (string)n!));
        Assert.Equal(Sorted(ProfileLoader.EscapeFields), Fields("$defs/escapes"));
        Assert.Equal(Sorted(ProfileLoader.RuleFields), Fields("$defs/rules/items"));
        Assert.Equal(Sorted(ProfileLoader.CodepointFields), Fields("$defs/escapes/properties/codepoints/items"));
        Assert.Equal(Sorted(ProfileLoader.PartFields), Fields("$defs/part"));
        Assert.Equal(Sorted(ProfileLoader.BasisFields), Fields("properties/basedOn"));
        Assert.Equal(Sorted(ProfileLoader.BlockPlaceholders.Keys), Fields("$defs/output/properties/blocks"));
        Assert.Equal(Sorted(ProfileLoader.InlinePlaceholders.Keys), Fields("$defs/output/properties/inline"));
        Assert.Equal(ProfileLoader.EscapeBases, Resolve("$defs/escapes/properties/extends/enum")!.AsArray().Select(n => (string)n!));
        Assert.Equal([ProfileLoader.SupportedFormatVersion], Resolve("properties/formatVersion/enum")!.AsArray().Select(n => (int)n!));
    }

    [Fact]
    public void The_schema_knows_the_same_builtin_converters_and_options_as_the_engine()
    {
        var engines = Resolve("$defs/output/properties/engine/enum")!.AsArray().Select(n => (string)n!).Where(e => e.StartsWith("builtin:"));
        Assert.Equal(Sorted(BuiltinConverters.All.Keys.Select(k => "builtin:" + k)), Sorted(engines));

        var rules = Resolve("$defs/output/allOf")!.AsArray()
            .Where(r => ((string?)r!["if"]?["properties"]?["engine"]?["const"])?.StartsWith("builtin:") == true)
            .ToDictionary(r => ((string)r!["if"]!["properties"]!["engine"]!["const"]!)["builtin:".Length..], r => r!["then"]!["properties"]!);
        foreach (var (name, builtin) in BuiltinConverters.All)
        {
            Assert.Equal(builtin.Slot.ToString().ToLowerInvariant(), (string)rules[name]["slot"]!["const"]!);
            var options = rules[name]["options"]!["properties"]?.AsObject() ?? new JsonObject();
            Assert.Equal(Sorted(builtin.Options.Keys), Sorted(options.Select(o => o.Key)));
            foreach (var (option, values) in builtin.Options)
                Assert.Equal(values, options[option]!["enum"]!.AsArray().Select(n => (string)n!));
        }
    }

    [Fact]
    public void The_block_and_inline_descriptions_list_their_placeholders()
    {
        foreach (var (group, keys) in new[] { ("blocks", ProfileLoader.BlockPlaceholders), ("inline", ProfileLoader.InlinePlaceholders) })
            foreach (var (key, placeholders) in keys)
            {
                string description = (string)Resolve($"$defs/output/properties/{group}/properties/{key}/description")!;
                Assert.All(placeholders, p => Assert.Contains("{" + p + "}", description));
            }
    }

    public static TheoryData<string> Accepted() =>
    [
        Xurrent,
        Composite,
        Core,
        CoreProfiles.BundledJson(ProfileIds.Plaintext),
        CoreProfiles.BundledJson(ProfileIds.Markdown),
        CoreProfiles.BundledJson(ProfileIds.Rtf),
        CoreProfiles.BundledJson(ProfileIds.Html),
        OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian),
        .. Enum.GetValues<StarterKind>().Select(k => Encoding.UTF8.GetString(StarterProfile.Package(k).Files[ProfilePackage.ProfileFile])),
        Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["#abc", "#A0B1C2"], "neutral": ["#000000"] }""")),
        Edit(Core, j => { j["id"] = ProfileIds.HtmlAtlassian; j["name"] = "HTML/Atlassian"; j["fallback"] = "marflow.html"; Output(j)["slot"] = "html"; Output(j)["engine"] = "builtin:html"; Output(j).Remove("blankLines"); }),
        Edit(Core, j => Output(j)["blankLines"] = "keep"),
        Edit(Core, j => { Output(j)["header"] = "Hi\n"; Output(j)["footer"] = "\n--"; }),
        Edit(Core, j => { Output(j).Remove("blankLines"); Output(j)["engine"] = "builtin:html"; Output(j)["slot"] = "html"; Output(j)["header"] = "<p>Hi</p>"; }),
        Edit(Xurrent, j =>
        {
            j["$schema"] = "https://software.kmarflow.com/TextTemplateManager-v2/profiles/profile.schema.json";
            j["description"] = "Markdown for the Xurrent ticket editor";
            j["targets"] = new JsonArray("Xurrent");
            j["basedOn"] = new JsonObject { ["id"] = "marflow.markdown", ["version"] = "1.2.0" };
            Output(j)["header"] = "";
            Output(j)["escapes"] = JsonNode.Parse("""
                { "extends": "markdown", "remove": ["_"], "text": [ { "match": "|", "replace": "\\|" } ],
                  "url": [ { "match": " ", "replace": "%20" } ], "attribute": [], "code": [],
                  "codepoints": [ { "range": "U+0080-U+FFFF", "format": "\\u{dec}?" } ] }
                """);
        }),
        Edit(Xurrent, j => { Output(j)["engine"] = "html"; Output(j)["slot"] = "html"; Output(j).Remove("escapes"); Output(j).Remove("blankLines"); Output(j)["closedSlice"] = "withPanels"; }),
        Edit(Composite, j => j["compose"] = JsonNode.Parse("""
            [ { "slot": "text", "from": "my.part", "fallback": "marflow.plaintext" },
              { "slot": "html", "from": "my.html", "fallback": "marflow.html" },
              { "slot": "rtf", "from": "my.rtf", "fallback": "marflow.rtf" } ]
            """)),
    ];

    [Theory]
    [MemberData(nameof(Accepted))]
    public void Every_profile_the_loader_accepts_passes_the_schema(string json)
    {
        Assert.True(ProfileLoader.Parse(json).Success);
        var results = Evaluate(json);
        Assert.True(results.IsValid, Describe(results));
    }

    public static TheoryData<string, string> Forbidden() => new()
    {
        { "unknown field", Edit(Xurrent, j => j["outputs"] = new JsonObject()) },
        { "unknown output field", Edit(Xurrent, j => Output(j)["colour"] = "red") },
        { "missing name", Edit(Xurrent, j => j.Remove("name")) },
        { "missing fallback", Edit(Xurrent, j => j.Remove("fallback")) },
        { "missing output", Edit(Xurrent, j => j.Remove("output")) },
        { "missing compose", Edit(Composite, j => j.Remove("compose")) },
        { "uppercase id", Edit(Xurrent, j => j["id"] = "My.xurrent") },
        { "one-segment id", Edit(Xurrent, j => j["id"] = "xurrent") },
        { "three-segment single id", Edit(Xurrent, j => j["id"] = "my.xurrent.extra") },
        { "composite id on a single", Edit(Xurrent, j => j["id"] = "my.composite.xurrent") },
        { "composite segment as a single's name", Edit(Xurrent, j => j["id"] = "my.composite") },
        { "composite segment as a part's name", Edit(Composite, j => j["compose"]![2]!["from"] = "my.composite") },
        { "single id on a composite", Edit(Composite, j => j["id"] = "my.auto-xurrent") },
        { "auto id", Edit(Composite, j => j["id"] = "marflow.auto") },
        { "compose on a single", Edit(Xurrent, j => j["compose"] = JsonNode.Parse(Composite)!["compose"]!.DeepClone()) },
        { "output on a composite", Edit(Composite, j => j["output"] = JsonNode.Parse(Xurrent)!["output"]!.DeepClone()) },
        { "unknown kind", Edit(Xurrent, j => j["kind"] = "multi") },
        { "blank name", Edit(Xurrent, j => j["name"] = "  ") },
        { "two-part version", Edit(Xurrent, j => j["version"] = "1.0") },
        { "prerelease app version", Edit(Xurrent, j => j["minAppVersion"] = "2.9.0-beta") },
        { "format 0", Edit(Xurrent, j => j["formatVersion"] = 0) },
        { "format as text", Edit(Xurrent, j => j["formatVersion"] = "1") },
        { "single falls back to auto", Edit(Xurrent, j => j["fallback"] = "marflow.auto") },
        { "fallback to a custom profile", Edit(Xurrent, j => j["fallback"] = "my.other") },
        { "core with fallback", Edit(Core, j => j["fallback"] = "marflow.markdown") },
        { "unknown slot", Edit(Xurrent, j => Output(j)["slot"] = "pdf") },
        { "unknown engine", Edit(Xurrent, j => Output(j)["engine"] = "regex") },
        { "builtin without name", Edit(Xurrent, j => Output(j)["engine"] = "builtin:") },
        { "html engine in the text slot", Edit(Xurrent, j => Output(j)["engine"] = "html") },
        { "templates on a builtin", Edit(Xurrent, j => Output(j)["engine"] = "builtin:markdown") },
        { "options on rules", Edit(Xurrent, j => Output(j)["options"] = new JsonObject()) },
        { "options not an object", Edit(Core, j => Output(j)["options"] = "merge") },
        { "unknown block key", Edit(Xurrent, j => Output(j)["blocks"]!["h7"] = "{content}") },
        { "unknown inline key", Edit(Xurrent, j => Output(j)["inline"]!["b"] = "{content}") },
        { "unknown blank-line mode", Edit(Xurrent, j => Output(j)["blankLines"] = "collapse") },
        { "unknown escape base", Edit(Xurrent, j => Output(j)["escapes"]!["extends"] = "latex") },
        { "empty match", Edit(Xurrent, j => Output(j)["escapes"]!["text"] = JsonNode.Parse("""[ { "match": "", "replace": "x" } ]""")) },
        { "rule without replace", Edit(Xurrent, j => Output(j)["escapes"]!["text"] = JsonNode.Parse("""[ { "match": "x" } ]""")) },
        { "atLineStart as text", Edit(Xurrent, j => Output(j)["escapes"]!["text"] = JsonNode.Parse("""[ { "match": "x", "replace": "", "atLineStart": "yes" } ]""")) },
        { "malformed codepoint range", Edit(Xurrent, j => Output(j)["escapes"]!["codepoints"] = JsonNode.Parse("""[ { "range": "0080-FFFF", "format": "{hex}" } ]""")) },
        { "no parts", Edit(Composite, j => j["compose"] = new JsonArray()) },
        { "composite part", Edit(Composite, j => j["compose"]![2]!["from"] = "my.composite.other") },
        { "auto part", Edit(Composite, j => j["compose"]![2]!["from"] = "marflow.auto") },
        { "text part falls back to html", Edit(Composite, j => j["compose"]![2]!["fallback"] = "marflow.html") },
        { "html part falls back to auto", Edit(Composite, j => j["compose"]![0]!["fallback"] = "marflow.auto") },
        { "unknown builtin", Edit(Core, j => Output(j)["engine"] = "builtin:pdf") },
        { "builtin in another slot", Edit(Core, j => Output(j)["slot"] = "html") },
        { "unknown builtin option", Edit(Core, j => Output(j)["options"] = new JsonObject { ["wrap"] = "80" }) },
        { "blank lines as a builtin option", Edit(Core, j => Output(j)["options"] = new JsonObject { ["blankLines"] = "merge" }) },
        { "escapes on a builtin", Edit(Core, j => Output(j)["escapes"] = new JsonObject()) },
        { "blank lines on the html builtin", Edit(Core, j => { Output(j)["engine"] = "builtin:html"; Output(j)["slot"] = "html"; }) },
        { "blank lines on the rtf builtin", Edit(Core, j => { Output(j)["engine"] = "builtin:rtf"; Output(j)["slot"] = "rtf"; }) },
        { "escapes on the html engine", Edit(Xurrent, j => { Output(j)["engine"] = "html"; Output(j)["slot"] = "html"; Output(j).Remove("blankLines"); }) },
        { "blank lines on the html engine", Edit(Xurrent, j => { Output(j)["engine"] = "html"; Output(j)["slot"] = "html"; Output(j).Remove("escapes"); }) },
        { "line prefix on the html engine", Edit(Xurrent, j => { Output(j)["engine"] = "html"; Output(j)["slot"] = "html"; Output(j).Remove("escapes"); Output(j).Remove("blankLines"); Output(j)["blocks"]!["panel:line"] = "| "; }) },
        { "closed slice on rules", Edit(Xurrent, j => Output(j)["closedSlice"] = "always") },
        { "panel lead on rules", Edit(Xurrent, j => Output(j)["blocks"]!["panel:lead"] = "{emoji} ") },
        { "closed slice on a builtin", Edit(Core, j => Output(j)["closedSlice"] = "always") },
        { "unknown closed slice mode", Edit(Xurrent, j => { Output(j)["engine"] = "html"; Output(j)["slot"] = "html"; Output(j).Remove("escapes"); Output(j).Remove("blankLines"); Output(j)["closedSlice"] = "sometimes"; }) },
        { "text colours without palette", Edit(Xurrent, j => Output(j)["textColors"] = new JsonObject()) },
        { "empty palette", Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": [] }""")) },
        { "colour name in the palette", Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["red"] }""")) },
        { "five-digit neutral", Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["#fff"], "neutral": ["#12345"] }""")) },
        { "text colours on a builtin", Edit(Core, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["#fff"] }""")) },
        { "header on the rtf builtin", Edit(Core, j => { Output(j).Remove("blankLines"); Output(j)["engine"] = "builtin:rtf"; Output(j)["slot"] = "rtf"; Output(j)["header"] = ""; }) },
        { "footer on the rtf builtin", Edit(Core, j => { Output(j).Remove("blankLines"); Output(j)["engine"] = "builtin:rtf"; Output(j)["slot"] = "rtf"; Output(j)["footer"] = "x"; }) },
        { "basedOn without version", Edit(Xurrent, j => j["basedOn"] = new JsonObject { ["id"] = "marflow.markdown" }) },
    };

    [Theory]
    [MemberData(nameof(Forbidden))]
    public void What_the_schema_forbids_the_loader_refuses(string why, string json)
    {
        Assert.False(Evaluate(json).IsValid, $"schema accepts: {why}");
        Assert.False(ProfileLoader.Parse(json).Success, $"loader accepts: {why}");
    }
}
