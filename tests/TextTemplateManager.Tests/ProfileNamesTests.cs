using System.Runtime.CompilerServices;
using System.Xml.Linq;
using TextTemplateManager.Engine.Profiles;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>No paste profile may be called "Auto" in any UI language: the engine's list has to name exactly the
/// app's PasteMode_Auto texts.</summary>
public class ProfileNamesTests
{
    private static string StringsDir([CallerFilePath] string self = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(self)!, "..", "..", "src", "TextTemplateManager", "Strings"));

    [Fact]
    public void The_reserved_names_are_the_auto_label_in_every_ui_language()
    {
        var labels = Directory.GetDirectories(StringsDir())
            .Select(dir => XDocument.Load(Path.Combine(dir, "Resources.resw")).Root!.Elements("data")
                .Single(d => (string?)d.Attribute("name") == "PasteMode_Auto").Element("value")!.Value)
            .Order(StringComparer.Ordinal);

        Assert.Equal(labels, ProfileIds.ReservedNames.Order(StringComparer.Ordinal));
    }
}
