using System.Text.Json.Nodes;

namespace TextTemplateManager.Engine.Tests;

/// <summary>Profile files the tests start from: the spec's examples and a core profile.</summary>
internal static class Samples
{
    public const string Xurrent = """
        { "id": "my.xurrent", "kind": "single", "name": "Xurrent (4me)",
          "version": "1.0.0", "formatVersion": 1, "minAppVersion": "2.9.0",
          "fallback": "marflow.markdown",
          "output": { "slot": "text", "engine": "rules",
            "escapes": { "extends": "markdown",
              "text": [ { "match": "+", "atLineStart": true, "replace": "\\+" } ] },
            "blankLines": "keep",
            "blocks": { "p": "{content}\n", "p:empty": "\n", "li:ul": "{indent}- {content}\n" },
            "inline": { "strong": "**{content}**", "em": "_{content}_", "a": "[{content}]({href})" } } }
        """;

    public const string Composite = """
        { "id": "my.composite.auto-xurrent", "kind": "composite",
          "name": "Auto (Custom)", "version": "1.0.0", "formatVersion": 1,
          "minAppVersion": "2.9.0", "fallback": "marflow.auto",
          "compose": [
            { "slot": "html", "from": "marflow.html" },
            { "slot": "rtf",  "from": "marflow.rtf" },
            { "slot": "text", "from": "my.xurrent", "fallback": "marflow.markdown" }
          ] }
        """;

    public const string Core = """
        { "id": "marflow.plaintext", "kind": "single", "name": "Plaintext", "version": "1.0.0", "formatVersion": 1,
          "minAppVersion": "2.9.0", "output": { "slot": "text", "engine": "builtin:plaintext", "options": { "blankLines": "merge" } } }
        """;

    // Parses `json`, applies `change` to it and serialises it again, so each test states only what differs.
    public static string Edit(string json, Action<JsonObject> change)
    {
        var node = JsonNode.Parse(json)!.AsObject();
        change(node);
        return node.ToJsonString();
    }

    public static JsonObject Output(JsonObject profile) => profile["output"]!.AsObject();
}
