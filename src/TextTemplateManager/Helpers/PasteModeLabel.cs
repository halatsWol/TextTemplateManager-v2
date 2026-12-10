using TextTemplateManager.Common;

namespace TextTemplateManager.Helpers
{
    /// <summary>The paste modes as the browser connector lists them for clients that don't know profiles (before
    /// protocol 4). The app itself shows profiles, see <see cref="PasteOptions"/>.</summary>
    public static class PasteModeLabel
    {
        /// <summary>Most-used first; the enum order is fixed for on-disk compatibility.</summary>
        public static readonly PasteMode[] DisplayOrder =
        {
            PasteMode.Auto, PasteMode.Jira, PasteMode.HTML, PasteMode.RTF, PasteMode.Markdown, PasteMode.Plaintext,
        };

        /// <summary>The English name, which the extension shows in its own UI.</summary>
        public static string Invariant(PasteMode mode) => mode switch
        {
            PasteMode.Jira => "HTML/Jira",
            _ => mode.ToString(),
        };
    }
}
