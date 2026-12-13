using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The outcome of reading one profile.json: the profile, or every reason it was refused. <see cref="Id"/> is
/// the file's id as written (when it has one), so a refused file can still be named.</summary>
public sealed record ProfileLoadResult(PasteProfile? Profile, string? Id, IReadOnlyList<ProfileError> Errors)
{
    public bool Success => Profile is not null;
}

/// <summary>Reads and validates a profile.json. Strict: unknown or repeated fields, unknown block or inline keys and
/// unknown placeholders are refused, and kind, id form and fields must agree. Comments and trailing commas are
/// accepted. A file for a newer format or a newer app is refused with only that reason. Signatures are checked by
/// the caller.</summary>
public static class ProfileLoader
{
    public const int SupportedFormatVersion = 1;

    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    internal static readonly string[] TopFields =
        ["$schema", "id", "kind", "name", "description", "targets", "version", "formatVersion", "minAppVersion", "fallback", "output", "compose", "basedOn"];
    internal static readonly string[] OutputFields =
        ["slot", "engine", "escapes", "blocks", "inline", "blankLines", "header", "footer", "options", "textColors", "closedSlice"];
    internal static readonly string[] TextColorFields = ["palette", "neutral"];
    internal static readonly string[] EscapeFields = ["extends", "remove", "text", "url", "attribute", "code", "codepoints"];
    internal static readonly string[] RuleFields = ["match", "replace", "atLineStart"];
    internal static readonly string[] CodepointFields = ["range", "format"];
    internal static readonly string[] PartFields = ["slot", "from", "fallback"];
    internal static readonly string[] BasisFields = ["id", "version"];
    internal static readonly string[] BuiltinExcluded = ["blocks", "inline", "escapes", "textColors", "closedSlice"];
    internal static readonly string[] HtmlEngineExcluded = ["escapes", "blankLines"];
    internal static readonly string[] LinePrefixKeys = ["blockquote:line", "panel:line"];
    internal static readonly string[] HtmlEngineOnlyKeys = ["panel:lead"];
    internal static readonly string[] EscapeContexts = ["text", "url", "attribute", "code"];
    internal static readonly string[] EscapeBases = ["none", "markdown", "html", "xml", "rtf"];

    private static readonly Dictionary<string, ProfileKind> Kinds = new() { ["single"] = ProfileKind.Single, ["composite"] = ProfileKind.Composite };
    private static readonly Dictionary<string, ProfileSlot> Slots = new() { ["text"] = ProfileSlot.Text, ["html"] = ProfileSlot.Html, ["rtf"] = ProfileSlot.Rtf };
    private static readonly Dictionary<string, BlankLines> BlankLineModes = new() { ["keep"] = Profiles.BlankLines.Keep, ["merge"] = Profiles.BlankLines.Merge };
    internal static readonly Dictionary<string, ClosedSlice> ClosedSlices = new()
        { ["never"] = Profiles.ClosedSlice.Never, ["withPanels"] = Profiles.ClosedSlice.WithPanels, ["always"] = Profiles.ClosedSlice.Always };
    private static readonly Regex HexColor = new(@"\A#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})\z", RegexOptions.Compiled);

    // Placeholders each template key may use; {content} is the converted inner content. A ":line" key is the prefix the
    // engine writes at the start of every line of that element's content.
    internal static readonly Dictionary<string, string[]> BlockPlaceholders = new()
    {
        ["p"] = ["content"],
        ["p:empty"] = [],
        ["h"] = ["content", "level", "hashes"],
        ["li:ul"] = ["content", "indent", "n"],
        ["li:ol"] = ["content", "indent", "n"],
        ["blockquote"] = ["content"],
        ["blockquote:line"] = [],
        ["pre"] = ["content"],
        ["table"] = ["content"],
        ["tr"] = ["content"],
        ["td"] = ["content"],
        ["th"] = ["content"],
        ["hr"] = [],
        ["br"] = [],
        ["panel"] = ["content", "type", "emoji", "background", "accent"],
        ["panel:line"] = [],
        ["panel:lead"] = ["type", "emoji", "background", "accent"],
    };
    internal static readonly Dictionary<string, string[]> InlinePlaceholders = new()
    {
        ["strong"] = ["content"],
        ["em"] = ["content"],
        ["u"] = ["content"],
        ["s"] = ["content"],
        ["code"] = ["content"],
        ["a"] = ["content", "href"],
        ["color"] = ["content", "color"],
        ["background"] = ["content", "color"],
    };
    private static readonly string[] CodepointPlaceholders = ["dec", "hex", "char"];

    private static readonly Regex Placeholder = new(@"\{([A-Za-z0-9_]+)\}", RegexOptions.Compiled);
    private static readonly Regex CodepointRange = new(@"\AU\+([0-9A-Fa-f]{1,6})-U\+([0-9A-Fa-f]{1,6})\z", RegexOptions.Compiled);

    /// <param name="appVersion">The running app's version, checked against minAppVersion; null skips that check.</param>
    public static ProfileLoadResult Parse(string json, SemVersion? appVersion = null)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json, JsonOptions); }
        catch (JsonException e) { return Refused(null, new ProfileError(ProfileErrorCode.InvalidJson, "", e.Message)); }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Refused(null, new ProfileError(ProfileErrorCode.WrongType, "", "object"));

            string? id = root.TryGetProperty("id", out var idElement) && idElement.ValueKind == JsonValueKind.String ? idElement.GetString() : null;
            if (Gate(root, appVersion) is { } gate) return Refused(id, gate);

            var errors = new List<ProfileError>();
            var profile = Read(new Obj(root, "", errors, TopFields), id);
            return errors.Count == 0 ? new ProfileLoadResult(profile, id, []) : new ProfileLoadResult(null, id, errors);
        }
    }

    private static ProfileLoadResult Refused(string? id, ProfileError error) => new(null, id, [error]);

    // A newer file may use fields this version doesn't know; listing those would only bury the real reason.
    private static ProfileError? Gate(JsonElement root, SemVersion? appVersion)
    {
        if (root.TryGetProperty("formatVersion", out var f) && f.ValueKind == JsonValueKind.Number
            && f.TryGetInt32(out int format) && format > SupportedFormatVersion)
            return new ProfileError(ProfileErrorCode.FormatTooNew, "formatVersion", format.ToString(CultureInfo.InvariantCulture));
        if (appVersion is { } app && root.TryGetProperty("minAppVersion", out var m) && m.ValueKind == JsonValueKind.String
            && SemVersion.TryParse(m.GetString(), out var min) && min > app)
            return new ProfileError(ProfileErrorCode.AppTooOld, "minAppVersion", min.ToString());
        return null;
    }

    private static PasteProfile? Read(Obj top, string? id)
    {
        top.String("$schema", emptyOk: true);
        var kind = top.Enum("kind", Kinds, required: true);
        top.String("id", required: true);
        if (id is not null) CheckId(top, id, kind);

        string? name = top.String("name", required: true);
        if (name is not null && ProfileIds.IsReservedName(name))
            top.Error(ProfileErrorCode.ReservedName, "name", name);
        string? description = top.String("description");
        var targets = top.Array("targets")?.Select(e => e.String()).OfType<string>().ToList() ?? [];

        var version = top.Version("version");
        int? format = top.Int("formatVersion", required: true);
        if (format < 1) top.Error(ProfileErrorCode.InvalidValue, "formatVersion", format.ToString());
        var minApp = top.Version("minAppVersion");

        bool core = id is not null && ProfileIds.IsCore(id);
        string? fallback = top.String("fallback", required: !core);
        if (fallback is not null) CheckFallback(top, fallback, kind, core);

        bool hasOutput = top.Has("output"), hasCompose = top.Has("compose");
        ProfileOutput? output = null;
        List<ComposePart> compose = [];
        if (kind == ProfileKind.Single)
        {
            if (hasCompose) top.Error(ProfileErrorCode.KindMismatch, "compose", "a single profile has an output, no compose");
            if (top.Object("output", OutputFields, required: true) is { } o) output = ReadOutput(o);
        }
        else if (kind == ProfileKind.Composite)
        {
            if (hasOutput) top.Error(ProfileErrorCode.KindMismatch, "output", "a composite has compose, no output");
            compose = ReadCompose(top);
        }

        ProfileBasis? basedOn = null;
        if (top.Object("basedOn", BasisFields) is { } b)
        {
            string? baseId = b.String("id", required: true);
            if (baseId is not null && !ProfileIds.IsWellFormed(baseId)) b.Error(ProfileErrorCode.InvalidId, "id", baseId);
            if (b.Version("version") is { } baseVersion && baseId is not null) basedOn = new ProfileBasis(baseId, baseVersion);
        }

        if (top.Failed || id is null || kind is null || name is null || version is null || format is null || minApp is null)
            return null;
        return new PasteProfile(id, kind.Value, name, description, targets, version.Value, format.Value, minApp.Value,
            fallback, output, compose, basedOn);
    }

    private static void CheckId(Obj top, string id, ProfileKind? kind)
    {
        if (!ProfileIds.IsWellFormed(id)) { top.Error(ProfileErrorCode.InvalidId, "id", id); return; }
        if (id == ProfileIds.Auto) { top.Error(ProfileErrorCode.ReservedId, "id", id); return; }

        var segments = id.Split('.');
        bool compositeForm = segments.Length == 3 && segments[1] == ProfileIds.CompositeSegment;
        bool singleForm = segments.Length == 2 && segments[1] != ProfileIds.CompositeSegment;
        if (!compositeForm && !singleForm)
            top.Error(ProfileErrorCode.InvalidId, "id", id);
        else if (kind is not null && compositeForm != (kind == ProfileKind.Composite))
            top.Error(ProfileErrorCode.KindMismatch, "id", compositeForm ? "composite id on a single profile" : "single-profile id on a composite");
    }

    private static void CheckFallback(Obj top, string fallback, ProfileKind? kind, bool core)
    {
        if (core) { top.Error(ProfileErrorCode.FallbackNotAllowed, "fallback", "core profiles have no fallback"); return; }
        bool allowed = ProfileIds.IsCore(fallback) || (fallback == ProfileIds.Auto && kind != ProfileKind.Single);
        if (!allowed) top.Error(ProfileErrorCode.FallbackNotAllowed, "fallback", fallback);
    }

    private static ProfileOutput? ReadOutput(Obj o)
    {
        var slot = o.Enum("slot", Slots, required: true);

        OutputEngine? engine = null;
        string? builtin = null;
        string? engineText = o.String("engine", required: true);
        if (engineText == "rules") engine = OutputEngine.Rules;
        else if (engineText == "html") engine = OutputEngine.Html;
        else if (engineText?.StartsWith("builtin:", StringComparison.Ordinal) == true && IsSegment(engineText["builtin:".Length..]))
            (engine, builtin) = (OutputEngine.Builtin, engineText["builtin:".Length..]);
        else if (engineText is not null) o.Error(ProfileErrorCode.InvalidValue, "engine", engineText);

        if (engine == OutputEngine.Html && slot is not null && slot != ProfileSlot.Html)
            o.Error(ProfileErrorCode.SlotMismatch, "engine", "the html engine fills the html slot");

        var escapes = o.Object("escapes", EscapeFields) is { } e ? ReadEscapes(e) : null;

        BuiltinConverters.Builtin? converter = null;
        if (engine == OutputEngine.Builtin)
        {
            if (!BuiltinConverters.All.TryGetValue(builtin!, out converter))
                o.Error(ProfileErrorCode.InvalidValue, "engine", engineText);
            else if (slot is not null && slot != converter.Slot)
                o.Error(ProfileErrorCode.SlotMismatch, "engine", $"{engineText} fills the {converter.Slot.ToString().ToLowerInvariant()} slot");

            // Templates and escapes would be silently ignored by a converter. Blank lines only change text, and text
            // around the rtf converter's output would break the RTF document it writes.
            foreach (var field in BuiltinExcluded)
                if (o.Has(field)) o.Error(ProfileErrorCode.NotAllowedHere, field, "not with a builtin engine");
            if (converter is not null && converter.Slot != ProfileSlot.Text && o.Has("blankLines"))
                o.Error(ProfileErrorCode.NotAllowedHere, "blankLines", "only with a text builtin");
            if (converter is not null && converter.Slot == ProfileSlot.Rtf)
                foreach (var field in new[] { "header", "footer" })
                    if (o.Has(field)) o.Error(ProfileErrorCode.NotAllowedHere, field, "not with the rtf builtin");
        }
        else if (engine is not null && o.Has("options"))
            o.Error(ProfileErrorCode.NotAllowedHere, "options", "only with a builtin engine");

        // The html engine writes HTML as it is: nothing to escape, blank lines and line prefixes mean nothing there.
        if (engine == OutputEngine.Html)
            foreach (var field in HtmlEngineExcluded)
                if (o.Has(field)) o.Error(ProfileErrorCode.NotAllowedHere, field, "not with the html engine");
        if (engine == OutputEngine.Rules && o.Has("closedSlice"))
            o.Error(ProfileErrorCode.NotAllowedHere, "closedSlice", "only with the html engine");

        var blocks = ReadTemplates(o, "blocks", BlockPlaceholders);
        var inline = ReadTemplates(o, "inline", InlinePlaceholders);
        if (engine == OutputEngine.Html)
            foreach (var key in LinePrefixKeys.Where(blocks.ContainsKey))
                o.Error(ProfileErrorCode.NotAllowedHere, "blocks." + key, "not with the html engine");
        if (engine == OutputEngine.Rules)
            foreach (var key in HtmlEngineOnlyKeys.Where(blocks.ContainsKey))
                o.Error(ProfileErrorCode.NotAllowedHere, "blocks." + key, "only with the html engine");
        var blankLines = o.Enum("blankLines", BlankLineModes);
        string? header = o.String("header", emptyOk: true);
        string? footer = o.String("footer", emptyOk: true);
        if (header is not null) CheckPlaceholders(o, "header", header, []);
        if (footer is not null) CheckPlaceholders(o, "footer", footer, []);

        JsonElement? options = null;
        if (o.Get("options") is { } opt)
        {
            if (opt.ValueKind != JsonValueKind.Object) o.Error(ProfileErrorCode.WrongType, "options", "object");
            else
            {
                options = opt.Clone();
                if (converter is not null && o.Object("options", converter.Options.Keys.ToArray(), unknown: ProfileErrorCode.UnknownKey) is { } set)
                    foreach (var (name, allowed) in converter.Options)
                        if (set.String(name) is { } value && !allowed.Contains(value))
                            set.Error(ProfileErrorCode.InvalidValue, name, value);
            }
        }

        var textColors = o.Object("textColors", TextColorFields) is { } tc ? ReadTextColors(tc) : null;
        var closedSlice = o.Enum("closedSlice", ClosedSlices) ?? Profiles.ClosedSlice.Never;

        if (slot is null || engine is null) return null;
        return new ProfileOutput(slot.Value, engine.Value, builtin, escapes, blocks, inline, blankLines, header, footer, options, textColors, closedSlice);
    }

    private static TextColors ReadTextColors(Obj tc)
    {
        List<string> Colors(string field, bool required)
        {
            var colors = new List<string>();
            foreach (var item in tc.Array(field, required) ?? [])
                if (item.String() is { } color)
                {
                    if (HexColor.IsMatch(color)) colors.Add(color);
                    else item.Errors.Add(new(ProfileErrorCode.InvalidValue, item.Path, color));
                }
            return colors;
        }

        var palette = Colors("palette", required: true);
        if (palette.Count == 0 && tc.Has("palette") && !tc.Failed) tc.Error(ProfileErrorCode.InvalidValue, "palette", "empty");
        return new TextColors(palette, Colors("neutral", required: false));
    }

    private static Dictionary<string, string> ReadTemplates(Obj o, string field, Dictionary<string, string[]> keys)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (o.Object(field, keys.Keys.ToArray(), unknown: ProfileErrorCode.UnknownKey) is not { } t) return result;
        foreach (var key in keys.Keys)
        {
            if (t.String(key, emptyOk: true) is not { } template) continue;
            CheckPlaceholders(t, key, template, keys[key]);
            result[key] = template;
        }
        return result;
    }

    private static void CheckPlaceholders(Obj o, string field, string text, string[] allowed)
    {
        foreach (Match m in Placeholder.Matches(text))
            if (!allowed.Contains(m.Groups[1].Value))
                o.Error(ProfileErrorCode.UnknownPlaceholder, field, m.Value);
    }

    private static EscapeRules ReadEscapes(Obj e)
    {
        string extends = e.String("extends") ?? "none";
        if (!EscapeBases.Contains(extends)) e.Error(ProfileErrorCode.InvalidValue, "extends", extends);

        var remove = e.Array("remove")?.Select(x => x.String(blankOk: true)).OfType<string>().ToList() ?? [];

        var contexts = new Dictionary<string, List<EscapeRule>>();
        foreach (var context in EscapeContexts)
        {
            var rules = new List<EscapeRule>();
            foreach (var item in e.Array(context) ?? [])
            {
                if (item.Object(RuleFields) is not { } r) continue;
                string? match = r.String("match", required: true, blankOk: true);
                string? replace = r.String("replace", required: true, emptyOk: true);
                bool atLineStart = r.Bool("atLineStart") ?? false;
                if (match is not null && replace is not null) rules.Add(new EscapeRule(match, replace, atLineStart));
            }
            contexts[context] = rules;
        }

        var codepoints = new List<CodepointRule>();
        foreach (var item in e.Array("codepoints") ?? [])
        {
            if (item.Object(CodepointFields) is not { } c) continue;
            string? range = c.String("range", required: true);
            string? format = c.String("format", required: true);
            if (format is not null) CheckPlaceholders(c, "format", format, CodepointPlaceholders);
            if (range is null || format is null) continue;

            var m = CodepointRange.Match(range);
            int first = 0, last = -1;
            if (m.Success)
            {
                first = int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                last = int.Parse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            if (!m.Success || first > last || last > 0x10FFFF) c.Error(ProfileErrorCode.InvalidValue, "range", range);
            else codepoints.Add(new CodepointRule(first, last, format));
        }

        return new EscapeRules(extends, remove, contexts["text"], contexts["url"], contexts["attribute"], contexts["code"], codepoints);
    }

    private static List<ComposePart> ReadCompose(Obj top)
    {
        var parts = new List<ComposePart>();
        var items = top.Array("compose", required: true);
        if (items is null) return parts;
        if (items.Count == 0) top.Error(ProfileErrorCode.InvalidValue, "compose", "no parts");

        var seen = new HashSet<ProfileSlot>();
        foreach (var item in items)
        {
            if (item.Object(PartFields) is not { } p) continue;
            var slot = p.Enum("slot", Slots, required: true);
            if (slot is not null && !seen.Add(slot.Value)) p.Error(ProfileErrorCode.DuplicateSlot, "slot", slot.Value.ToString().ToLowerInvariant());

            string? from = p.String("from", required: true);
            if (from is not null)
            {
                if (!ProfileIds.IsWellFormed(from)) p.Error(ProfileErrorCode.InvalidId, "from", from);
                else if (from == ProfileIds.Auto) p.Error(ProfileErrorCode.ReservedId, "from", from);
                else if (ProfileIds.LooksComposite(from)) p.Error(ProfileErrorCode.KindMismatch, "from", "a composite can't be a part");
                else if (slot is not null && ProfileIds.IsCore(from) && ProfileIds.CoreSlot(from) != slot)
                    p.Error(ProfileErrorCode.SlotMismatch, "from", from);
            }

            string? fallback = p.String("fallback");
            if (fallback is not null && slot is not null && !PartFallbackFits(fallback, slot.Value))
                p.Error(ProfileErrorCode.FallbackNotAllowed, "fallback", fallback);

            if (slot is not null && from is not null) parts.Add(new ComposePart(slot.Value, from, fallback));
        }
        return parts;
    }

    private static bool PartFallbackFits(string fallback, ProfileSlot slot) =>
        ProfileIds.IsCore(fallback) && ProfileIds.CoreSlot(fallback) == slot;

    private static bool IsSegment(string s) => s.Length > 0 && ProfileIds.IsWellFormed("x." + s) && !s.Contains('.');

    /// <summary>One JSON object being read: reports unknown and repeated fields up front, then hands out typed values,
    /// recording an error (with the field's path) for anything missing or of the wrong type.</summary>
    private sealed class Obj
    {
        private readonly JsonElement element;
        private readonly string path;
        private readonly List<ProfileError> errors;
        private readonly int errorsBefore;

        public Obj(JsonElement element, string path, List<ProfileError> errors, IReadOnlyCollection<string> fields,
            ProfileErrorCode unknown = ProfileErrorCode.UnknownField)
        {
            this.element = element;
            this.path = path;
            this.errors = errors;
            errorsBefore = errors.Count;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject())
            {
                if (!seen.Add(p.Name)) Error(ProfileErrorCode.DuplicateField, p.Name);
                else if (!fields.Contains(p.Name)) Error(unknown, p.Name);
            }
        }

        public bool Failed => errors.Count > errorsBefore;

        public bool Has(string name) => element.TryGetProperty(name, out _);

        public void Error(ProfileErrorCode code, string field, string? detail = null) =>
            errors.Add(new ProfileError(code, Join(path, field), detail));

        public JsonElement? Get(string name, bool required = false)
        {
            if (element.TryGetProperty(name, out var value)) return value;
            if (required) Error(ProfileErrorCode.MissingField, name);
            return null;
        }

        public string? String(string name, bool required = false, bool emptyOk = false, bool blankOk = false) =>
            Get(name, required) is { } v ? new Item(v, Join(path, name), errors).String(emptyOk, blankOk) : null;

        public bool? Bool(string name)
        {
            if (Get(name) is not { } v) return null;
            if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean();
            Error(ProfileErrorCode.WrongType, name, "boolean");
            return null;
        }

        public int? Int(string name, bool required = false)
        {
            if (Get(name, required) is not { } v) return null;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n)) return n;
            Error(ProfileErrorCode.WrongType, name, "integer");
            return null;
        }

        public SemVersion? Version(string name)
        {
            if (String(name, required: true) is not { } text) return null;
            if (SemVersion.TryParse(text, out var v)) return v;
            Error(ProfileErrorCode.InvalidVersion, name, text);
            return null;
        }

        public T? Enum<T>(string name, Dictionary<string, T> values, bool required = false) where T : struct
        {
            if (String(name, required) is not { } text) return null;
            if (values.TryGetValue(text, out var value)) return value;
            Error(ProfileErrorCode.InvalidValue, name, text);
            return null;
        }

        public Obj? Object(string name, IReadOnlyCollection<string> fields, bool required = false,
            ProfileErrorCode unknown = ProfileErrorCode.UnknownField) =>
            Get(name, required) is { } v ? new Item(v, Join(path, name), errors).Object(fields, unknown) : null;

        public List<Item>? Array(string name, bool required = false)
        {
            if (Get(name, required) is not { } v) return null;
            if (v.ValueKind != JsonValueKind.Array) { Error(ProfileErrorCode.WrongType, name, "array"); return null; }
            string at = Join(path, name);
            return v.EnumerateArray().Select((e, i) => new Item(e, $"{at}[{i}]", errors)).ToList();
        }
    }

    /// <summary>A value at a known path, typed on request.</summary>
    private readonly record struct Item(JsonElement Element, string Path, List<ProfileError> Errors)
    {
        public string? String(bool emptyOk = false, bool blankOk = false)
        {
            if (Element.ValueKind != JsonValueKind.String) { Errors.Add(new(ProfileErrorCode.WrongType, Path, "string")); return null; }
            string s = Element.GetString()!;
            bool empty = s.Length == 0 || (!blankOk && s.Trim().Length == 0);
            if (empty && !emptyOk) { Errors.Add(new(ProfileErrorCode.InvalidValue, Path, "empty")); return null; }
            return s;
        }

        public Obj? Object(IReadOnlyCollection<string> fields, ProfileErrorCode unknown = ProfileErrorCode.UnknownField)
        {
            if (Element.ValueKind == JsonValueKind.Object) return new Obj(Element, Path, Errors, fields, unknown);
            Errors.Add(new(ProfileErrorCode.WrongType, Path, "object"));
            return null;
        }
    }

    private static string Join(string path, string field) => path.Length == 0 ? field : $"{path}.{field}";
}
