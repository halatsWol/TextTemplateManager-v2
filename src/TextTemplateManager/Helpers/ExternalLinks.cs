using System;
using System.Diagnostics;

namespace TextTemplateManager.Helpers
{
    public static class ExternalLinks
    {
        /// <summary>Opens a URL or local file with the shell's default handler.</summary>
        public static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { Debug.WriteLine($"[Links] open failed: {ex.Message}"); }
        }

        /// <summary>Windows Settings ▸ Apps ▸ Default apps, on this app's own page (its file types) when it runs from its
        /// package, else the list of all apps.</summary>
        public static string DefaultAppsUri(string? aumid) => aumid is null ? "ms-settings:defaultapps"
            : "ms-settings:defaultapps?registeredAUMID=" + Uri.EscapeDataString(aumid);

        /// <summary>Opens a link from template content in the system browser. Restricted to web/mail/tel
        /// schemes so a template can't launch file:// or a custom protocol handler via a click.</summary>
        public static void OpenWebLink(string? href)
        {
            if (string.IsNullOrWhiteSpace(href)) return;
            if (!Uri.TryCreate(href, UriKind.Absolute, out var uri)) return;
            if (uri.Scheme is "http" or "https" or "mailto" or "tel" or "ftp" or "ftps")
                Open(uri.AbsoluteUri);
        }
    }
}
