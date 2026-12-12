namespace TextTemplateManager.Engine.Profiles;

/// <summary>The annotated custom profile Settings ▸ Paste profiles exports as a start for an own one: every rule key
/// with an example, comments on what each does, and one test.</summary>
public static class StarterProfile
{
    public const string Id = "my.starter";

    public static ProfilePackage Package() => CoreProfiles.ResourcePackage("Profiles.Starter/");
}
