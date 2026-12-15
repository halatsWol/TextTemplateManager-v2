namespace TextTemplateManager.Engine.Profiles;

/// <summary>The kinds of starter profile Settings ▸ Paste profiles exports.</summary>
public enum StarterKind { Plaintext, Markdown, Html, Rtf, Composite }

/// <summary>The annotated custom profiles Settings ▸ Paste profiles exports as a start for an own one, one per kind:
/// the keys its engine takes with examples, comments on what each does, and one test. The Markdown one shows every key
/// of the rules engine.</summary>
public static class StarterProfile
{
    public static string Id(StarterKind kind) => kind switch
    {
        StarterKind.Composite => "my.composite.starter",
        _ => "my.starter-" + Folder(kind),
    };

    public static ProfilePackage Package(StarterKind kind) => CoreProfiles.ResourcePackage($"Profiles.Starter/{Folder(kind)}/");

    private static string Folder(StarterKind kind) => kind.ToString().ToLowerInvariant();
}
