using System.Text.Json.Nodes;
using TextTemplateManager.Engine.Profiles;
using Xunit;
using static TextTemplateManager.Engine.Tests.Samples;

namespace TextTemplateManager.Engine.Tests;

/// <summary>Reading profile.json: the spec's examples load, and every rule on kind, id, fields, fallbacks, outputs,
/// escapes and composites refuses what it should, naming the field.</summary>
public class ProfileLoaderTests
{
    private static void AssertRefused(string json, ProfileErrorCode code, string path)
    {
        var result = ProfileLoader.Parse(json);
        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Code == code && e.Path == path);
    }

    private static PasteProfile AssertLoads(string json)
    {
        var result = ProfileLoader.Parse(json);
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return result.Profile!;
    }

    [Fact]
    public void The_spec_example_single_profile_loads_with_every_field()
    {
        var p = AssertLoads(Xurrent);

        Assert.Equal("my.xurrent", p.Id);
        Assert.Equal(ProfileKind.Single, p.Kind);
        Assert.Equal("Xurrent (4me)", p.Name);
        Assert.Equal(new SemVersion(1, 0, 0), p.Version);
        Assert.Equal(new SemVersion(2, 9, 0), p.MinAppVersion);
        Assert.Equal(ProfileIds.Markdown, p.Fallback);
        Assert.Empty(p.Compose);

        var o = p.Output!;
        Assert.Equal(ProfileSlot.Text, o.Slot);
        Assert.Equal(OutputEngine.Rules, o.Engine);
        Assert.Equal(BlankLines.Keep, o.BlankLines);
        Assert.Equal("{indent}- {content}\n", o.Blocks["li:ul"]);
        Assert.Equal("[{content}]({href})", o.Inline["a"]);
        Assert.Equal("markdown", o.Escapes!.Extends);
        Assert.Equal(new EscapeRule("+", "\\+", true), Assert.Single(o.Escapes.Text));
    }

    [Fact]
    public void The_spec_example_composite_loads()
    {
        var p = AssertLoads(Composite);

        Assert.Equal(ProfileKind.Composite, p.Kind);
        Assert.Null(p.Output);
        Assert.Equal(ProfileIds.Auto, p.Fallback);
        Assert.Equal(
            [new ComposePart(ProfileSlot.Html, "marflow.html", null), new ComposePart(ProfileSlot.Rtf, "marflow.rtf", null),
             new ComposePart(ProfileSlot.Text, "my.xurrent", "marflow.markdown")],
            p.Compose);
    }

    [Fact]
    public void A_core_profile_needs_no_fallback_and_keeps_its_blank_line_mode()
    {
        var p = AssertLoads(Core);

        Assert.Null(p.Fallback);
        Assert.Equal(OutputEngine.Builtin, p.Output!.Engine);
        Assert.Equal("plaintext", p.Output.BuiltinName);
        Assert.Equal(BlankLines.Merge, p.Output.BlankLines);
        Assert.Null(p.Output.Options);
    }

    [Fact]
    public void Comments_and_trailing_commas_are_accepted()
    {
        string json = """
            // Xurrent
            { "id": "my.x", "kind": "single", "name": "X", /* own */ "version": "1.0.0", "formatVersion": 1,
              "minAppVersion": "2.9.0", "fallback": "marflow.plaintext",
              "output": { "slot": "text", "engine": "rules", }, }
            """;
        AssertLoads(json);
    }

    [Fact]
    public void Optional_fields_are_read()
    {
        var p = AssertLoads(Edit(Xurrent, j =>
        {
            j["$schema"] = "https://software.kmarflow.com/TextTemplateManager-v2/profiles/profile.schema.json";
            j["description"] = "Markdown for the Xurrent ticket editor";
            j["targets"] = new JsonArray("Xurrent", "4me");
            j["basedOn"] = new JsonObject { ["id"] = "marflow.markdown", ["version"] = "1.2.0" };
        }));

        Assert.Equal("Markdown for the Xurrent ticket editor", p.Description);
        Assert.Equal(["Xurrent", "4me"], p.Targets);
        Assert.Equal(new ProfileBasis("marflow.markdown", new SemVersion(1, 2, 0)), p.BasedOn);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{ \"id\": ")]
    public void Broken_json_is_refused(string json) =>
        Assert.Equal(ProfileErrorCode.InvalidJson, Assert.Single(ProfileLoader.Parse(json).Errors).Code);

    [Fact]
    public void A_file_that_is_not_an_object_is_refused() =>
        Assert.Equal(ProfileErrorCode.WrongType, Assert.Single(ProfileLoader.Parse("[1, 2]").Errors).Code);

    [Theory]
    [InlineData("id")]
    [InlineData("kind")]
    [InlineData("name")]
    [InlineData("version")]
    [InlineData("formatVersion")]
    [InlineData("minAppVersion")]
    [InlineData("fallback")]
    [InlineData("output")]
    public void Required_fields_are_required(string field) =>
        AssertRefused(Edit(Xurrent, j => j.Remove(field)), ProfileErrorCode.MissingField, field);

    [Fact]
    public void A_composite_needs_compose() =>
        AssertRefused(Edit(Composite, j => j.Remove("compose")), ProfileErrorCode.MissingField, "compose");

    [Fact]
    public void Unknown_fields_are_refused_at_any_depth()
    {
        AssertRefused(Edit(Xurrent, j => j["outputs"] = new JsonObject()), ProfileErrorCode.UnknownField, "outputs");
        AssertRefused(Edit(Xurrent, j => Output(j)["colour"] = "red"), ProfileErrorCode.UnknownField, "output.colour");
    }

    [Fact]
    public void A_repeated_field_is_refused()
    {
        string json = Xurrent.Replace("\"name\": \"Xurrent (4me)\",", "\"name\": \"Xurrent (4me)\", \"name\": \"Other\",");
        AssertRefused(json, ProfileErrorCode.DuplicateField, "name");
    }

    [Fact]
    public void A_wrong_type_names_the_field()
    {
        AssertRefused(Edit(Xurrent, j => j["name"] = 5), ProfileErrorCode.WrongType, "name");
        AssertRefused(Edit(Xurrent, j => j["targets"] = new JsonArray("Jira", 3)), ProfileErrorCode.WrongType, "targets[1]");
        AssertRefused(Edit(Xurrent, j => j["formatVersion"] = "1"), ProfileErrorCode.WrongType, "formatVersion");
    }

    [Theory]
    [InlineData("My.xurrent")]
    [InlineData("xurrent")]
    [InlineData("my..xurrent")]
    [InlineData("my.xurrent.")]
    [InlineData("my.x_urrent")]
    [InlineData("my.xurrent.extra")]
    public void Malformed_ids_are_refused(string id) =>
        AssertRefused(Edit(Xurrent, j => j["id"] = id), ProfileErrorCode.InvalidId, "id");

    [Fact]
    public void The_auto_id_is_reserved() =>
        AssertRefused(Edit(Composite, j => j["id"] = "marflow.auto"), ProfileErrorCode.ReservedId, "id");

    [Fact]
    public void Kind_and_id_form_must_agree()
    {
        AssertRefused(Edit(Xurrent, j => j["id"] = "my.composite.xurrent"), ProfileErrorCode.KindMismatch, "id");
        AssertRefused(Edit(Composite, j => j["id"] = "my.auto-xurrent"), ProfileErrorCode.KindMismatch, "id");
    }

    [Fact]
    public void A_single_id_can_not_be_just_the_composite_segment() =>
        AssertRefused(Edit(Xurrent, j => j["id"] = "my.composite"), ProfileErrorCode.InvalidId, "id");

    [Fact]
    public void Kind_and_fields_must_agree()
    {
        AssertRefused(Edit(Xurrent, j => j["compose"] = JsonNode.Parse(Composite)!["compose"]!.DeepClone()),
            ProfileErrorCode.KindMismatch, "compose");
        AssertRefused(Edit(Composite, j => j["output"] = JsonNode.Parse(Xurrent)!["output"]!.DeepClone()),
            ProfileErrorCode.KindMismatch, "output");
    }

    [Fact]
    public void An_unknown_kind_is_refused() =>
        AssertRefused(Edit(Xurrent, j => j["kind"] = "multi"), ProfileErrorCode.InvalidValue, "kind");

    [Theory]
    [InlineData("Auto")]
    [InlineData(" auto ")]
    [InlineData("AUTO")]
    [InlineData("Automatisch")]
    [InlineData("AUTOMÁTICO")]
    [InlineData("automatique")]
    [InlineData("Automatikus")]
    [InlineData("Automatica")]
    public void Auto_in_any_ui_language_is_no_name(string name) =>
        AssertRefused(Edit(Composite, j => j["name"] = name), ProfileErrorCode.ReservedName, "name");

    [Theory]
    [InlineData("Auto (Custom)")]
    [InlineData("Auto Xurrent")]
    public void Names_that_only_start_with_auto_are_fine(string name) =>
        AssertLoads(Edit(Composite, j => j["name"] = name));

    [Fact]
    public void A_blank_name_is_refused() =>
        AssertRefused(Edit(Xurrent, j => j["name"] = "  "), ProfileErrorCode.InvalidValue, "name");

    [Theory]
    [InlineData("1.0")]
    [InlineData("v1.0.0")]
    [InlineData("1.0.0-beta")]
    [InlineData("01.0.0")]
    [InlineData("1.0.0.0")]
    public void Versions_are_plain_semver(string version)
    {
        AssertRefused(Edit(Xurrent, j => j["version"] = version), ProfileErrorCode.InvalidVersion, "version");
        AssertRefused(Edit(Xurrent, j => j["minAppVersion"] = version), ProfileErrorCode.InvalidVersion, "minAppVersion");
    }

    [Fact]
    public void A_newer_format_is_refused_with_only_that_reason()
    {
        var result = ProfileLoader.Parse(Edit(Xurrent, j => { j["formatVersion"] = 2; j["newField"] = true; }));

        var error = Assert.Single(result.Errors);
        Assert.Equal(new ProfileError(ProfileErrorCode.FormatTooNew, "formatVersion", "2"), error);
        Assert.Equal("my.xurrent", result.Id);
    }

    [Fact]
    public void Format_version_zero_is_invalid() =>
        AssertRefused(Edit(Xurrent, j => j["formatVersion"] = 0), ProfileErrorCode.InvalidValue, "formatVersion");

    [Fact]
    public void A_profile_for_a_newer_app_is_refused_with_only_that_reason()
    {
        string json = Edit(Xurrent, j => j["minAppVersion"] = "2.10.0");

        var error = Assert.Single(ProfileLoader.Parse(json, new SemVersion(2, 9, 5)).Errors);
        Assert.Equal(new ProfileError(ProfileErrorCode.AppTooOld, "minAppVersion", "2.10.0"), error);
        Assert.True(ProfileLoader.Parse(json, new SemVersion(2, 10, 0)).Success);
        Assert.True(ProfileLoader.Parse(json).Success);
    }

    [Theory]
    [InlineData("marflow.plaintext")]
    [InlineData("marflow.markdown")]
    [InlineData("marflow.rtf")]
    [InlineData("marflow.html")]
    public void A_single_profile_falls_back_to_a_core_profile(string fallback) =>
        AssertLoads(Edit(Xurrent, j => j["fallback"] = fallback));

    [Theory]
    [InlineData("marflow.auto")]
    [InlineData("marflow.html-atlassian")]
    [InlineData("my.other")]
    [InlineData("my.composite.other")]
    public void A_single_profile_can_not_fall_back_elsewhere(string fallback) =>
        AssertRefused(Edit(Xurrent, j => j["fallback"] = fallback), ProfileErrorCode.FallbackNotAllowed, "fallback");

    [Fact]
    public void A_composite_may_fall_back_to_auto_or_a_core_profile_only()
    {
        AssertLoads(Edit(Composite, j => j["fallback"] = "marflow.html"));
        AssertRefused(Edit(Composite, j => j["fallback"] = "my.composite.other"), ProfileErrorCode.FallbackNotAllowed, "fallback");
    }

    [Fact]
    public void A_core_profile_has_no_fallback() =>
        AssertRefused(Edit(Core, j => j["fallback"] = "marflow.markdown"), ProfileErrorCode.FallbackNotAllowed, "fallback");

    [Fact]
    public void Html_atlassian_is_an_ordinary_official_profile_with_a_fallback()
    {
        string json = Edit(Core, j => { j["id"] = ProfileIds.HtmlAtlassian; j["name"] = "HTML/Atlassian"; });
        AssertRefused(json, ProfileErrorCode.MissingField, "fallback");
        AssertLoads(Edit(json, j => { j["fallback"] = "marflow.html"; Output(j)["slot"] = "html"; Output(j)["engine"] = "builtin:html"; Output(j).Remove("blankLines"); }));
    }

    [Theory]
    [InlineData("slot", "json")]
    [InlineData("engine", "regex")]
    [InlineData("engine", "builtin:")]
    [InlineData("engine", "builtin:Plain")]
    [InlineData("engine", "builtin:a.b")]
    [InlineData("blankLines", "collapse")]
    public void Output_values_outside_their_set_are_refused(string field, string value) =>
        AssertRefused(Edit(Xurrent, j => Output(j)[field] = value), ProfileErrorCode.InvalidValue, $"output.{field}");

    [Fact]
    public void The_html_engine_fills_the_html_slot()
    {
        AssertRefused(Edit(Xurrent, j => Output(j)["engine"] = "html"), ProfileErrorCode.SlotMismatch, "output.engine");
        AssertLoads(Edit(Xurrent, j => { Output(j)["engine"] = "html"; Output(j)["slot"] = "html"; Output(j).Remove("escapes"); Output(j).Remove("blankLines"); }));
    }

    private static string HtmlOutput(Action<JsonObject> change) =>
        Edit(Xurrent, j => { Output(j)["engine"] = "html"; Output(j)["slot"] = "html"; Output(j).Remove("escapes"); Output(j).Remove("blankLines"); change(Output(j)); });

    [Fact]
    public void The_html_engine_takes_no_escapes_blank_lines_or_line_prefixes()
    {
        AssertRefused(HtmlOutput(o => o["escapes"] = new JsonObject()), ProfileErrorCode.NotAllowedHere, "output.escapes");
        AssertRefused(HtmlOutput(o => o["blankLines"] = "keep"), ProfileErrorCode.NotAllowedHere, "output.blankLines");
        AssertRefused(HtmlOutput(o => o["blocks"]!["blockquote:line"] = "> "), ProfileErrorCode.NotAllowedHere, "output.blocks.blockquote:line");
        AssertRefused(HtmlOutput(o => o["blocks"]!["panel:line"] = "| "), ProfileErrorCode.NotAllowedHere, "output.blocks.panel:line");
        AssertLoads(HtmlOutput(o => { o["header"] = "<div>"; o["footer"] = "</div>"; }));
    }

    [Fact]
    public void The_closed_slice_is_only_for_the_html_engine()
    {
        Assert.Equal(ClosedSlice.WithPanels, AssertLoads(HtmlOutput(o => o["closedSlice"] = "withPanels")).Output!.ClosedSlice);
        Assert.Equal(ClosedSlice.Never, AssertLoads(HtmlOutput(_ => { })).Output!.ClosedSlice);
        AssertRefused(HtmlOutput(o => o["closedSlice"] = "sometimes"), ProfileErrorCode.InvalidValue, "output.closedSlice");
        AssertRefused(Edit(Xurrent, j => Output(j)["closedSlice"] = "always"), ProfileErrorCode.NotAllowedHere, "output.closedSlice");
        AssertRefused(Edit(Core, j => Output(j)["closedSlice"] = "always"), ProfileErrorCode.NotAllowedHere, "output.closedSlice");
    }

    [Fact]
    public void A_panel_lead_is_only_for_the_html_engine()
    {
        AssertLoads(HtmlOutput(o => { o["blocks"]!["panel"] = "<div>{content}</div>"; o["blocks"]!["panel:lead"] = "{emoji} {type} {background} {accent}"; }));
        AssertRefused(Edit(Xurrent, j => Output(j)["blocks"]!["panel:lead"] = "{emoji} "), ProfileErrorCode.NotAllowedHere, "output.blocks.panel:lead");
        AssertRefused(HtmlOutput(o => o["blocks"]!["panel:lead"] = "{content}"), ProfileErrorCode.UnknownPlaceholder, "output.blocks.panel:lead");
    }

    [Fact]
    public void Text_colours_need_a_palette_of_hex_colours()
    {
        var colors = AssertLoads(Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["#abc", "#A0B1C2"], "neutral": ["#000000"] }"""))).Output!.TextColors!;
        Assert.Equal(["#abc", "#A0B1C2"], colors.Palette);
        Assert.Equal(["#000000"], colors.Neutral);
        Assert.Empty(AssertLoads(HtmlOutput(o => o["textColors"] = JsonNode.Parse("""{ "palette": ["#fff"] }"""))).Output!.TextColors!.Neutral);

        AssertRefused(Edit(Xurrent, j => Output(j)["textColors"] = new JsonObject()), ProfileErrorCode.MissingField, "output.textColors.palette");
        AssertRefused(Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": [] }""")), ProfileErrorCode.InvalidValue, "output.textColors.palette");
        AssertRefused(Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["red"] }""")), ProfileErrorCode.InvalidValue, "output.textColors.palette[0]");
        AssertRefused(Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["#fff"], "neutral": ["#12345"] }""")), ProfileErrorCode.InvalidValue, "output.textColors.neutral[0]");
        AssertRefused(Edit(Xurrent, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["#fff"], "grey": [] }""")), ProfileErrorCode.UnknownField, "output.textColors.grey");
        AssertRefused(Edit(Core, j => Output(j)["textColors"] = JsonNode.Parse("""{ "palette": ["#fff"] }""")), ProfileErrorCode.NotAllowedHere, "output.textColors");
    }

    [Fact]
    public void The_bundled_html_atlassian_is_an_official_html_engine_profile()
    {
        var p = AssertLoads(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian));
        Assert.Equal(ProfileIds.HtmlAtlassian, p.Id);
        Assert.Equal(ProfileIds.Html, p.Fallback);
        Assert.Equal(["Atlassian Jira Cloud"], p.Targets);
        Assert.Equal(OutputEngine.Html, p.Output!.Engine);
        Assert.Equal(ClosedSlice.WithPanels, p.Output.ClosedSlice);
        Assert.Equal(20, p.Output.TextColors!.Palette.Count);
    }

    [Fact]
    public void Templates_are_not_for_builtin_engines_and_options_only_for_them()
    {
        AssertRefused(Edit(Xurrent, j => Output(j)["engine"] = "builtin:markdown"), ProfileErrorCode.NotAllowedHere, "output.blocks");
        AssertRefused(Edit(Xurrent, j => Output(j)["options"] = new JsonObject()), ProfileErrorCode.NotAllowedHere, "output.options");
        AssertRefused(Edit(Core, j => Output(j)["options"] = "merge"), ProfileErrorCode.WrongType, "output.options");
    }

    [Fact]
    public void Unknown_block_and_inline_keys_are_refused()
    {
        AssertRefused(Edit(Xurrent, j => Output(j)["blocks"]!["h7"] = "{content}"), ProfileErrorCode.UnknownKey, "output.blocks.h7");
        AssertRefused(Edit(Xurrent, j => Output(j)["inline"]!["b"] = "{content}"), ProfileErrorCode.UnknownKey, "output.inline.b");
    }

    [Theory]
    [InlineData("blocks", "h", "{hashes} {content} ({level})")]
    [InlineData("blocks", "li:ol", "{indent}{n}. {content}")]
    [InlineData("blocks", "panel", "{emoji} {type}: {content}")]
    [InlineData("blocks", "hr", "---")]
    [InlineData("blocks", "blockquote:line", "> ")]
    [InlineData("blocks", "panel:line", "| ")]
    [InlineData("inline", "color", "<span style=\"color:{color}\">{content}</span>")]
    [InlineData("inline", "background", "{content} [{color}]")]
    public void Each_key_takes_its_own_placeholders(string group, string key, string template) =>
        AssertLoads(Edit(Xurrent, j => Output(j)[group]![key] = template));

    [Theory]
    [InlineData("blocks", "p", "{level} {content}")]
    [InlineData("blocks", "hr", "{content}")]
    [InlineData("blocks", "p:empty", "{content}")]
    [InlineData("blocks", "blockquote:line", "> {content}")]
    [InlineData("blocks", "panel:line", "{type} ")]
    [InlineData("inline", "strong", "[{content}]({href})")]
    [InlineData("inline", "a", "{text}")]
    public void A_placeholder_the_key_does_not_have_is_refused(string group, string key, string template) =>
        AssertRefused(Edit(Xurrent, j => Output(j)[group]![key] = template), ProfileErrorCode.UnknownPlaceholder, $"output.{group}.{key}");

    [Fact]
    public void A_builtin_must_exist_and_fill_its_own_slot()
    {
        AssertRefused(Edit(Core, j => Output(j)["engine"] = "builtin:pdf"), ProfileErrorCode.InvalidValue, "output.engine");
        AssertRefused(Edit(Core, j => Output(j)["slot"] = "rtf"), ProfileErrorCode.SlotMismatch, "output.engine");
        AssertLoads(Edit(Core, j => { Output(j)["engine"] = "builtin:rtf"; Output(j)["slot"] = "rtf"; Output(j).Remove("blankLines"); }));
    }

    [Theory]
    [InlineData("escapes", "{}")]
    [InlineData("blocks", "{}")]
    [InlineData("inline", "{}")]
    public void A_builtin_takes_no_templates_or_escapes(string field, string value) =>
        AssertRefused(Edit(Core, j => Output(j)[field] = JsonNode.Parse(value)), ProfileErrorCode.NotAllowedHere, $"output.{field}");

    [Theory]
    [InlineData("plaintext", "text", "header,footer,blankLines", "")]
    [InlineData("markdown", "text", "header,footer,blankLines", "")]
    [InlineData("html", "html", "header,footer", "blankLines")]
    [InlineData("rtf", "rtf", "", "header,footer,blankLines")]
    public void A_builtin_takes_header_footer_and_blank_lines_where_they_work(string builtin, string slot, string allowed, string refused)
    {
        string For(string field) => Edit(Core, j =>
        {
            Output(j).Remove("blankLines");
            Output(j)["engine"] = "builtin:" + builtin;
            Output(j)["slot"] = slot;
            Output(j)[field] = field == "blankLines" ? "keep" : "x";
        });

        foreach (var field in allowed.Split(',', StringSplitOptions.RemoveEmptyEntries)) AssertLoads(For(field));
        foreach (var field in refused.Split(',', StringSplitOptions.RemoveEmptyEntries))
            AssertRefused(For(field), ProfileErrorCode.NotAllowedHere, $"output.{field}");
    }

    [Fact]
    public void A_builtin_takes_only_its_own_options()
    {
        AssertLoads(Edit(Core, j => Output(j)["options"] = new JsonObject()));
        AssertRefused(Edit(Core, j => Output(j)["options"] = new JsonObject { ["wrap"] = "80" }), ProfileErrorCode.UnknownKey, "output.options.wrap");
        AssertRefused(Edit(Core, j => Output(j)["options"] = new JsonObject { ["blankLines"] = "merge" }), ProfileErrorCode.UnknownKey, "output.options.blankLines");
    }

    [Fact]
    public void Header_and_footer_are_plain_text()
    {
        var p = AssertLoads(Edit(Xurrent, j => { Output(j)["header"] = "---\n"; Output(j)["footer"] = ""; }));
        Assert.Equal("---\n", p.Output!.Header);
        Assert.Equal("", p.Output.Footer);
        AssertRefused(Edit(Xurrent, j => Output(j)["header"] = "{content}"), ProfileErrorCode.UnknownPlaceholder, "output.header");
    }

    [Fact]
    public void All_escape_parts_are_read()
    {
        var p = AssertLoads(Edit(Xurrent, j => Output(j)["escapes"] = JsonNode.Parse("""
            { "extends": "markdown", "remove": ["_"],
              "text": [ { "match": "|", "replace": "\\|" } ],
              "url": [ { "match": " ", "replace": "%20" } ],
              "attribute": [ { "match": "\"", "replace": "&quot;" } ],
              "code": [],
              "codepoints": [ { "range": "U+0080-U+FFFF", "format": "\\u{dec}?" } ] }
            """)));

        var e = p.Output!.Escapes!;
        Assert.Equal(["_"], e.Remove);
        Assert.Equal(new EscapeRule("|", "\\|", false), Assert.Single(e.Text));
        Assert.Equal(new EscapeRule(" ", "%20", false), Assert.Single(e.Url));
        Assert.Single(e.Attribute);
        Assert.Empty(e.Code);
        Assert.Equal(new CodepointRule(0x80, 0xFFFF, "\\u{dec}?"), Assert.Single(e.Codepoints));
    }

    [Fact]
    public void Escapes_without_a_base_extend_none() =>
        Assert.Equal("none", AssertLoads(Edit(Xurrent, j => Output(j)["escapes"] = new JsonObject())).Output!.Escapes!.Extends);

    [Fact]
    public void Escape_rules_are_checked()
    {
        AssertRefused(Edit(Xurrent, j => Output(j)["escapes"]!["extends"] = "latex"), ProfileErrorCode.InvalidValue, "output.escapes.extends");
        AssertRefused(Edit(Xurrent, j => Output(j)["escapes"]!["text"] = JsonNode.Parse("""[ { "match": "", "replace": "x" } ]""")),
            ProfileErrorCode.InvalidValue, "output.escapes.text[0].match");
        AssertRefused(Edit(Xurrent, j => Output(j)["escapes"]!["text"] = JsonNode.Parse("""[ { "match": "x" } ]""")),
            ProfileErrorCode.MissingField, "output.escapes.text[0].replace");
        AssertRefused(Edit(Xurrent, j => Output(j)["escapes"]!["text"] = JsonNode.Parse("""[ { "match": "x", "replace": "", "atLineStart": "yes" } ]""")),
            ProfileErrorCode.WrongType, "output.escapes.text[0].atLineStart");
        AssertRefused(Edit(Xurrent, j => Output(j)["escapes"]!["regex"] = new JsonArray()), ProfileErrorCode.UnknownField, "output.escapes.regex");
    }

    [Theory]
    [InlineData("0080-FFFF")]
    [InlineData("U+FFFF-U+0080")]
    [InlineData("U+0080-U+110000")]
    [InlineData("U+12345678-U+12345679")]
    public void Codepoint_ranges_are_checked(string range) =>
        AssertRefused(Edit(Xurrent, j => Output(j)["escapes"]!["codepoints"] = new JsonArray(new JsonObject { ["range"] = range, ["format"] = "{hex}" })),
            ProfileErrorCode.InvalidValue, "output.escapes.codepoints[0].range");

    [Fact]
    public void A_codepoint_format_takes_only_its_placeholders() =>
        AssertRefused(Edit(Xurrent, j => Output(j)["escapes"]!["codepoints"] = new JsonArray(new JsonObject { ["range"] = "U+0080-U+00FF", ["format"] = "{oct}" })),
            ProfileErrorCode.UnknownPlaceholder, "output.escapes.codepoints[0].format");

    [Fact]
    public void A_composite_fills_each_slot_once() =>
        AssertRefused(Edit(Composite, j => j["compose"]!.AsArray().Add(new JsonObject { ["slot"] = "html", ["from"] = "my.html" })),
            ProfileErrorCode.DuplicateSlot, "compose[3].slot");

    [Fact]
    public void A_composite_needs_at_least_one_part() =>
        AssertRefused(Edit(Composite, j => j["compose"] = new JsonArray()), ProfileErrorCode.InvalidValue, "compose");

    [Theory]
    [InlineData("my.composite.other", ProfileErrorCode.KindMismatch)]
    [InlineData("my.composite", ProfileErrorCode.KindMismatch)]
    [InlineData("marflow.auto", ProfileErrorCode.ReservedId)]
    [InlineData("My.Xurrent", ProfileErrorCode.InvalidId)]
    [InlineData("marflow.html", ProfileErrorCode.SlotMismatch)]
    public void A_part_must_be_a_single_profile_for_its_slot(string from, ProfileErrorCode code) =>
        AssertRefused(Edit(Composite, j => j["compose"]![2]!["from"] = from), code, "compose[2].from");

    [Theory]
    [InlineData("text", "marflow.plaintext", true)]
    [InlineData("text", "marflow.markdown", true)]
    [InlineData("text", "marflow.html", false)]
    [InlineData("html", "marflow.html", true)]
    [InlineData("html", "marflow.auto", false)]
    [InlineData("rtf", "marflow.rtf", true)]
    [InlineData("rtf", "my.rtf", false)]
    public void A_part_fallback_must_produce_the_slot_format(string slot, string fallback, bool fits)
    {
        string json = Edit(Composite, j => j["compose"] = new JsonArray(
            new JsonObject { ["slot"] = slot, ["from"] = "my.part", ["fallback"] = fallback }));
        if (fits) AssertLoads(json);
        else AssertRefused(json, ProfileErrorCode.FallbackNotAllowed, "compose[0].fallback");
    }

    [Fact]
    public void Every_problem_is_reported_not_only_the_first()
    {
        var result = ProfileLoader.Parse(Edit(Xurrent, j => { j["name"] = "Auto"; j["version"] = "1"; Output(j)["slot"] = "pdf"; }));

        Assert.Equal(
            [ProfileErrorCode.ReservedName, ProfileErrorCode.InvalidVersion, ProfileErrorCode.InvalidValue],
            result.Errors.Select(e => e.Code));
        Assert.Equal("my.xurrent", result.Id);
    }

    [Fact]
    public void Semver_compares_by_number_not_text()
    {
        Assert.True(SemVersion.TryParse("2.10.0", out var a));
        Assert.True(SemVersion.TryParse("2.9.12", out var b));
        Assert.True(a > b);
        Assert.Equal("2.10.0", a.ToString());
    }
}
