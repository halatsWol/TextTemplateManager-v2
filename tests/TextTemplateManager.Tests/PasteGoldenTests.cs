using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using TextTemplateManager.Common;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Helpers;
using TextTemplateManager.Services.Pasting;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>Recorded output of every paste mode for the templates in Fixtures/Paste/input: the clipboard
/// payloads of a desktop paste and what the browser connector receives. Any difference fails. Set
/// TTM_UPDATE_GOLDEN=1 to record the current output instead; only do that when a change is intended. The profiles that
/// replace the modes, and Auto, are held to the same recordings and never record.</summary>
public class PasteGoldenTests
{
    static PasteGoldenTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string lpszFormat);

    private const uint CfUnicodeText = 13;
    private static readonly uint CfHtml = RegisterClipboardFormat("HTML Format");
    private static readonly uint CfRtf = RegisterClipboardFormat("Rich Text Format");

    private static readonly bool Update = Environment.GetEnvironmentVariable("TTM_UPDATE_GOLDEN") == "1";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

    private static string Root([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", "Paste");

    public static TheoryData<string, PasteMode> Cases()
    {
        var data = new TheoryData<string, PasteMode>();
        foreach (var file in Directory.GetFiles(Path.Combine(Root(), "input"), "*.html").Order(StringComparer.Ordinal))
            foreach (var mode in Enum.GetValues<PasteMode>())
                data.Add(Path.GetFileNameWithoutExtension(file), mode);
        return data;
    }

    // The profile that replaces each mode; HTML/Jira becomes the official marflow.html-atlassian.
    private static readonly Dictionary<PasteMode, PasteProfile> ProfileFor = new()
    {
        [PasteMode.Plaintext] = CoreProfiles.Bundled[ProfileIds.Plaintext],
        [PasteMode.Markdown] = CoreProfiles.Bundled[ProfileIds.Markdown],
        [PasteMode.RTF] = CoreProfiles.Bundled[ProfileIds.Rtf],
        [PasteMode.HTML] = CoreProfiles.Bundled[ProfileIds.Html],
        [PasteMode.Jira] = ProfileLoader.Parse(OfficialProfiles.BundledJson(ProfileIds.HtmlAtlassian)).Profile!,
    };

    public static TheoryData<string, PasteMode> ProfileCases()
    {
        var data = new TheoryData<string, PasteMode>();
        foreach (var file in Directory.GetFiles(Path.Combine(Root(), "input"), "*.html").Order(StringComparer.Ordinal))
            foreach (var mode in ProfileFor.Keys.Append(PasteMode.Auto))
                data.Add(Path.GetFileNameWithoutExtension(file), mode);
        return data;
    }

    // Auto with its default text format, plain text, as every mode was recorded before profiles.
    private static PasteOutput RenderProfile(string html, PasteMode mode) => mode == PasteMode.Auto
        ? ProfileRenderer.Default.RenderAuto(html, AutoTextFormat.Plaintext)
        : ProfileRenderer.Default.Render(ProfileFor[mode], html);

    private static string Input(string fixture) =>
        File.ReadAllText(Path.Combine(Root(), "input", fixture + ".html"), Encoding.UTF8);

    [Theory]
    [MemberData(nameof(Cases))]
    public void Clipboard_payloads_match_the_recorded_output(string fixture, PasteMode mode)
    {
        var (html, plainText) = PasteService.PrepareContent(Input(fixture));
        Verify(fixture, $"{mode}.clipboard", Decode(PasteService.BuildFormatsForMode(html, plainText, mode)));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Connector_rendering_matches_the_recorded_output(string fixture, PasteMode mode)
    {
        // Same input path as AppConnectorData.Template: sanitized before rendering.
        var (content, contentType) = PasteService.RenderForMode(HtmlSanitizer.Sanitize(Input(fixture)), mode);
        Verify(fixture, $"{mode}.connector", new Dictionary<string, string> { ["type"] = contentType, ["content"] = content });
    }

    [Theory]
    [MemberData(nameof(ProfileCases))]
    public void Profiles_give_the_recorded_clipboard_payloads(string fixture, PasteMode mode)
    {
        var (html, _) = PasteService.PrepareContent(Input(fixture));
        Verify(fixture, $"{mode}.clipboard", Decode(PasteService.BuildFormats(RenderProfile(html, mode))), record: false);
    }

    [Theory]
    [MemberData(nameof(ProfileCases))]
    public void Profiles_give_the_recorded_connector_rendering(string fixture, PasteMode mode)
    {
        var (html, _) = PasteService.PrepareContent(HtmlSanitizer.Sanitize(Input(fixture)));
        var (content, contentType) = RenderProfile(html, mode).ForConnector;
        // The connector never sends RTF: an RTF profile sends what Plaintext was recorded with.
        string recorded = mode == PasteMode.RTF ? nameof(PasteMode.Plaintext) : mode.ToString();
        Verify(fixture, $"{recorded}.connector", new Dictionary<string, string> { ["type"] = contentType, ["content"] = content }, record: false);
    }

    private static Dictionary<string, string> Decode(Dictionary<uint, byte[]> formats)
    {
        var parts = new Dictionary<string, string>();
        foreach (var (format, bytes) in formats)
        {
            if (format == CfUnicodeText) parts["text"] = Decode(bytes, Encoding.Unicode, 2);
            else if (format == CfHtml) parts["html"] = Decode(bytes, Encoding.UTF8, 1);
            else if (format == CfRtf) parts["rtf"] = Decode(bytes, Encoding.GetEncoding(1252), 1);
            else Assert.Fail($"unexpected clipboard format {format}");
        }
        return parts;
    }

    private static string Decode(byte[] bytes, Encoding encoding, int terminatorBytes)
    {
        Assert.True(bytes.Length >= terminatorBytes && bytes[^terminatorBytes..].All(b => b == 0), "payload lacks its null terminator");
        return encoding.GetString(bytes, 0, bytes.Length - terminatorBytes);
    }

    private static void Verify(string fixture, string prefix, Dictionary<string, string> parts, bool record = true)
    {
        string dir = Path.Combine(Root(), "expected", fixture);
        var recorded = Directory.Exists(dir)
            ? Directory.GetFiles(dir, prefix + ".*.txt").Select(f => Path.GetFileName(f)[(prefix.Length + 1)..^4]).ToHashSet()
            : new HashSet<string>();

        if (Update)
        {
            if (!record) return;
            Directory.CreateDirectory(dir);
            foreach (var stale in recorded.Except(parts.Keys))
                File.Delete(Path.Combine(dir, $"{prefix}.{stale}.txt"));
            foreach (var (name, value) in parts)
                File.WriteAllText(Path.Combine(dir, $"{prefix}.{name}.txt"), value, Utf8NoBom);
            return;
        }

        Assert.True(recorded.Count > 0, $"no recorded output for {fixture}/{prefix}; record it with TTM_UPDATE_GOLDEN=1");
        Assert.Equal(recorded.Order(StringComparer.Ordinal), parts.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, value) in parts)
            Assert.Equal(File.ReadAllText(Path.Combine(dir, $"{prefix}.{name}.txt"), Encoding.UTF8), value);
    }
}
