using System.Collections.Generic;
using System.Text.Json;

namespace TextTemplateManager.Engine.Profiles;

public enum ProfileKind { Single, Composite }

/// <summary>A clipboard slot. Every paste fills the text slot; HTML and RTF are optional.</summary>
public enum ProfileSlot { Text, Html, Rtf }

public enum OutputEngine { Rules, Html, Builtin }

public enum BlankLines { Keep, Merge }

/// <summary>A paste profile as read from its profile.json: one output (single) or several slots filled from other
/// profiles (composite). Only validated files become one, see <see cref="ProfileLoader"/>.</summary>
public sealed record PasteProfile(
    string Id,
    ProfileKind Kind,
    string Name,
    string? Description,
    IReadOnlyList<string> Targets,
    SemVersion Version,
    int FormatVersion,
    SemVersion MinAppVersion,
    string? Fallback,
    ProfileOutput? Output,
    IReadOnlyList<ComposePart> Compose,
    ProfileBasis? BasedOn);

/// <summary>The one output of a single profile. <see cref="BuiltinName"/> is set for <see cref="OutputEngine.Builtin"/>,
/// <see cref="Options"/> only there.</summary>
public sealed record ProfileOutput(
    ProfileSlot Slot,
    OutputEngine Engine,
    string? BuiltinName,
    EscapeRules? Escapes,
    IReadOnlyDictionary<string, string> Blocks,
    IReadOnlyDictionary<string, string> Inline,
    BlankLines? BlankLines,
    string? Header,
    string? Footer,
    JsonElement? Options);

public sealed record EscapeRules(
    string Extends,
    IReadOnlyList<string> Remove,
    IReadOnlyList<EscapeRule> Text,
    IReadOnlyList<EscapeRule> Url,
    IReadOnlyList<EscapeRule> Attribute,
    IReadOnlyList<EscapeRule> Code,
    IReadOnlyList<CodepointRule> Codepoints);

public sealed record EscapeRule(string Match, string Replace, bool AtLineStart);

public sealed record CodepointRule(int First, int Last, string Format);

public sealed record ComposePart(ProfileSlot Slot, string From, string? Fallback);

/// <summary>The official profile a custom one was duplicated from.</summary>
public sealed record ProfileBasis(string Id, SemVersion Version);
