using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TextTemplateManager.Engine.Profiles;

/// <summary>The files of one profile by their path in the package ('/' between folders). An official one has a
/// manifest.json ({ id, version, files: { path: SHA-256 } }) and a signature.json ({ keyId, signature }) over the
/// manifest's exact bytes.</summary>
public sealed class ProfilePackage(IReadOnlyDictionary<string, byte[]> files)
{
    public const string ProfileFile = "profile.json";
    public const string ManifestFile = "manifest.json";
    public const string SignatureFile = "signature.json";

    /// <summary>A profile as one file, the only way profiles move between PCs: a zip of the package's files.</summary>
    public const string FileExtension = ".ttmprofile";

    // Profiles are small text files; anything far beyond that isn't one.
    private const int MaxFiles = 256;
    private const long MaxFileSize = 4 * 1024 * 1024, MaxTotalSize = 16 * 1024 * 1024;

    private static readonly Regex SafePath = new(@"\A[A-Za-z0-9_-][A-Za-z0-9._-]*(?<!\.)(?:/[A-Za-z0-9_-][A-Za-z0-9._-]*(?<!\.))*\z", RegexOptions.Compiled);

    private sealed record Manifest(string Id, SemVersion Version, IReadOnlyDictionary<string, string> Files);

    public IReadOnlyDictionary<string, byte[]> Files => files;

    /// <summary>Reads a package from a folder.</summary>
    public static ProfilePackage Read(string folder) => new(
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(folder, f).Replace('\\', '/'), File.ReadAllBytes, StringComparer.Ordinal));

    /// <summary>Reads a .ttmprofile. Throws <see cref="InvalidDataException"/> for anything that isn't one: not a zip,
    /// a path that isn't plain and relative, a name twice, or far too large.</summary>
    public static ProfilePackage ReadZip(Stream stream)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.EndsWith('/')) continue;
            if (files.Count == MaxFiles) throw new InvalidDataException($"more than {MaxFiles} files");
            if (!SafePath.IsMatch(entry.FullName)) throw new InvalidDataException($"{entry.FullName}: file name not allowed");
            if (entry.Length > MaxFileSize || (total += entry.Length) > MaxTotalSize) throw new InvalidDataException($"{entry.FullName}: too large");

            // The sizes in the zip's directory can lie, so the reading itself stops at the limit too.
            using var input = entry.Open();
            using var content = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer)) > 0)
            {
                if (content.Length + read > MaxFileSize) throw new InvalidDataException($"{entry.FullName}: too large");
                content.Write(buffer, 0, read);
            }
            if (!files.TryAdd(entry.FullName, content.ToArray())) throw new InvalidDataException($"{entry.FullName}: twice");
        }
        return new(files);
    }

    /// <summary>Writes the package as a .ttmprofile, the files in path order.</summary>
    public void WriteZip(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var (path, content) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            using var output = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
            output.Write(content);
        }
    }

    /// <summary>Whether it carries a signature, and so must load as official or not at all.</summary>
    public bool IsSigned => files.ContainsKey(ManifestFile) || files.ContainsKey(SignatureFile);

    /// <summary>Loads the package as a custom profile: unsigned, plain paths, and never a marflow id.</summary>
    public ProfileLoadResult LoadCustom(SemVersion? appVersion = null)
    {
        if (IsSigned) return Refused(null, ProfileErrorCode.InvalidPackage, files.ContainsKey(ManifestFile) ? ManifestFile : SignatureFile);
        if (files.Keys.FirstOrDefault(p => !SafePath.IsMatch(p)) is { } unsafePath) return Refused(null, ProfileErrorCode.InvalidPackage, unsafePath);
        if (!files.TryGetValue(ProfileFile, out var json)) return Refused(null, ProfileErrorCode.InvalidPackage, ProfileFile);

        var result = ProfileLoader.Parse(Text(json), appVersion);
        if (result.Profile is { } profile && profile.Id.StartsWith(ProfileIds.OfficialPrefix + ".", StringComparison.Ordinal))
            return Refused(profile.Id, ProfileErrorCode.ReservedId, "id", profile.Id);
        return result;
    }

    /// <summary>Whether both have the same files with the same bytes.</summary>
    public bool SameContent(ProfilePackage other) =>
        files.Count == other.Files.Count
        && files.All(f => other.Files.TryGetValue(f.Key, out var content) && content.AsSpan().SequenceEqual(f.Value));

    /// <summary>A copy whose profile.json has another id, changed in place so the rest of the file (comments, layout)
    /// stays as it was. Only for custom profiles: a signed one would no longer load.</summary>
    public ProfilePackage WithId(string id) => WithProfileJson(SetField(files[ProfileFile], "id", JsonSerializer.SerializeToUtf8Bytes(id)));

    /// <summary>An official profile as a custom one under <paramref name="id"/>: without its signature, with basedOn
    /// naming the original, and with <paramref name="fallback"/> when the original has none (a core profile). The
    /// rest of profile.json and every other file stay as they were.</summary>
    public ProfilePackage AsCustomCopy(string id, ProfileBasis basis, string? fallback)
    {
        byte[] json = SetField(files[ProfileFile], "id", JsonSerializer.SerializeToUtf8Bytes(id));
        string based = $"{{ \"id\": {JsonSerializer.Serialize(basis.Id)}, \"version\": \"{basis.Version}\" }}";
        json = SetField(json, "basedOn", Encoding.UTF8.GetBytes(based));
        if (fallback is not null) json = SetField(json, "fallback", JsonSerializer.SerializeToUtf8Bytes(fallback));
        var copy = WithProfileJson(json).Files.Where(f => f.Key is not (ManifestFile or SignatureFile)).ToDictionary(StringComparer.Ordinal);
        return new(copy);
    }

    private ProfilePackage WithProfileJson(byte[] json) => new(new Dictionary<string, byte[]>(files, StringComparer.Ordinal) { [ProfileFile] = json });

    // Replaces a top-level field's value, or adds the field after the last one; comments and layout stay. An added
    // field goes right after the last value, so it never lands inside a comment that follows it.
    private static byte[] SetField(byte[] json, string name, byte[] value)
    {
        int bom = json.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var reader = new Utf8JsonReader(json.AsSpan(bom), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        int lastValueEnd = -1;
        while (reader.Read())
        {
            if (reader.CurrentDepth != 1) continue;
            if (reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals(name))
            {
                if (!reader.Read()) break;
                int start = bom + (int)reader.TokenStartIndex;
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) reader.Skip();
                int end = bom + (int)reader.BytesConsumed;
                return [.. json.AsSpan(0, start), .. value, .. json.AsSpan(end)];
            }
            if (reader.TokenType is not (JsonTokenType.PropertyName or JsonTokenType.StartObject or JsonTokenType.StartArray))
                lastValueEnd = bom + (int)reader.BytesConsumed;
        }
        if (lastValueEnd < 0) throw new InvalidDataException("profile.json has no fields");
        string newline = json.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
        byte[] field = [.. Encoding.UTF8.GetBytes($",{newline}  {JsonSerializer.Serialize(name)}: "), .. value];
        return [.. json.AsSpan(0, lastValueEnd), .. field, .. json.AsSpan(lastValueEnd)];
    }

    /// <summary>Loads the package as an official profile: signed by a trusted key, every file as the manifest lists
    /// it, a marflow id, and manifest and profile naming the same id and version. What is parsed is the bytes that
    /// were checked. Revoked versions are only refused by an install.</summary>
    public ProfileLoadResult LoadOfficial(ProfileTrust trust, SemVersion? appVersion = null)
    {
        if (!files.TryGetValue(ManifestFile, out var manifestBytes) || !files.TryGetValue(SignatureFile, out var signatureBytes))
            return Refused(null, ProfileErrorCode.NotSigned, "");

        // Nothing in the manifest is looked at before its signature is good.
        if (ReadSignature(signatureBytes) is not { } signature) return Refused(null, ProfileErrorCode.BadSignature, SignatureFile);
        if (trust.Verify(signature.KeyId, manifestBytes, signature.Bytes) is { } code) return Refused(null, code, SignatureFile, signature.KeyId);

        if (ReadManifest(manifestBytes) is not { } manifest) return Refused(null, ProfileErrorCode.InvalidManifest, ManifestFile);
        if (!manifest.Id.StartsWith(ProfileIds.OfficialPrefix + ".", StringComparison.Ordinal))
            return Refused(manifest.Id, ProfileErrorCode.InvalidId, "id", manifest.Id);

        foreach (var path in files.Keys.Where(p => p is not (ManifestFile or SignatureFile)).Union(manifest.Files.Keys).Order(StringComparer.Ordinal))
            if (!files.TryGetValue(path, out var content) || !manifest.Files.TryGetValue(path, out var hash)
                || !Convert.ToHexStringLower(SHA256.HashData(content)).Equals(hash, StringComparison.Ordinal))
                return Refused(manifest.Id, ProfileErrorCode.FileMismatch, path);

        var result = ProfileLoader.Parse(Text(files[ProfileFile]), appVersion);
        if (result.Profile is { } profile && (profile.Id != manifest.Id || profile.Version != manifest.Version))
            return Refused(manifest.Id, ProfileErrorCode.InvalidManifest, ManifestFile, $"{profile.Id} {profile.Version}");
        return result;
    }

    /// <summary>Checks what is inside, signed or not, against the id the package should have: it loads, and every
    /// tests/NAME.html renders to its tests/NAME.expected.(html, txt or rtf). Gives the problems found.</summary>
    public IReadOnlyList<string> CheckContent(string id)
    {
        if (!files.TryGetValue(ProfileFile, out var json)) return [$"no {ProfileFile}"];
        var result = ProfileLoader.Parse(Text(json));
        if (result.Profile is not { } profile) return [.. result.Errors.Select(e => e.ToString())];

        var problems = new List<string>();
        if (profile.Id != id) problems.Add($"the id is {profile.Id}, expected {id}");
        if (!profile.Id.StartsWith(ProfileIds.OfficialPrefix + ".", StringComparison.Ordinal)) problems.Add($"{profile.Id} is not an official id");
        problems.AddRange(files.Keys.Where(p => !SafePath.IsMatch(p)).Select(p => $"{p}: file name not allowed"));

        problems.AddRange(RunTests(profile, ProfileSet.Bundled, "not bundled"));
        return problems;
    }

    /// <summary>How many tests the package carries (tests/NAME.html inputs).</summary>
    public int TestCount => files.Keys.Count(p => p.StartsWith("tests/", StringComparison.Ordinal) && !p.Contains(".expected.", StringComparison.Ordinal));

    /// <summary>Runs the package's tests for <paramref name="profile"/>, read from it; a composite's parts come from
    /// <paramref name="parts"/>. Gives the problems found; a part that isn't there stops the tests, named with
    /// <paramref name="missingReason"/>.</summary>
    public IReadOnlyList<string> RunTests(PasteProfile profile, ProfileSet parts, string missingReason = "not installed")
    {
        var problems = new List<string>();
        string[] tests = [.. files.Keys.Where(p => p.StartsWith("tests/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

        // A single profile is tested on its one slot; a composite on any slot it fills.
        ProfileSlot[] slots = profile.Output is { } single ? [single.Slot] : [.. profile.Compose.Select(p => p.Slot).Append(ProfileSlot.Text).Distinct()];
        var set = parts.With(profile);
        IReadOnlyList<ComposePart> missing = tests.Length > 0 ? set.MissingParts(profile.Id) : [];
        if (missing.Count > 0) return [.. missing.Select(p => $"{p.From}: {missingReason}, so the tests can't run with it")];

        var expected = tests.Where(p => slots.Any(s => p.EndsWith(".expected" + Extension(s), StringComparison.Ordinal))).ToHashSet();
        foreach (string input in tests.Except(expected).ToList())
        {
            // Every other file is an input; one without an expected output would be a test that never runs.
            string stem = Path.ChangeExtension(input, null) + ".expected";
            var outputs = slots.Where(s => expected.Contains(stem + Extension(s))).ToList();
            if (!input.EndsWith(".html", StringComparison.Ordinal) || outputs.Count == 0)
            {
                problems.Add($"{input}: no {string.Join(" or ", slots.Select(s => stem + Extension(s)))}");
                continue;
            }
            string source = Lines(Text(files[input]));
            var rendered = profile.Output is null ? set.Render(profile.Id, source, AutoTextFormat.Plaintext) : ProfileRenderer.Default.Render(profile, source);
            foreach (var slot in outputs)
            {
                string output = stem + Extension(slot);
                expected.Remove(output);
                string want = Lines(Text(files[output])), got = Lines(rendered[slot]);
                if (want != got) problems.Add($"{input}: expected\n{want}\ngot\n{got}");
            }
        }
        problems.AddRange(expected.Select(p => $"{p}: no input"));
        return problems;
    }

    private static string Extension(ProfileSlot slot) => slot switch { ProfileSlot.Html => ".html", ProfileSlot.Rtf => ".rtf", _ => ".txt" };

    // Line endings and the last line break depend on the editor, not on the profile.
    private static string Lines(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n');

    internal static (string KeyId, byte[] Bytes)? ReadSignature(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return Fields(doc.RootElement, "keyId", "signature") is { } f && f["keyId"].GetString() is { } keyId
                ? (keyId, f["signature"].GetBytesFromBase64())
                : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { return null; }
    }

    private static Manifest? ReadManifest(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (Fields(doc.RootElement, "id", "version", "files") is not { } f) return null;
            if (f["id"].GetString() is not { } id || !ProfileIds.IsWellFormed(id) || !SemVersion.TryParse(f["version"].GetString(), out var version)) return null;

            // Paths become file names, so only plain relative ones, and none twice on a case-insensitive disk.
            var listed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in f["files"].EnumerateObject())
                if (!SafePath.IsMatch(file.Name) || file.Name is ManifestFile or SignatureFile || !listed.TryAdd(file.Name, file.Value.GetString() ?? ""))
                    return null;
            return listed.ContainsKey(ProfileFile) ? new Manifest(id, version, listed.ToDictionary(StringComparer.Ordinal)) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    // Exactly these fields, each once.
    private static Dictionary<string, JsonElement>? Fields(JsonElement element, params string[] names)
    {
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var p in element.EnumerateObject())
            if (!names.Contains(p.Name) || !fields.TryAdd(p.Name, p.Value)) return null;
        return fields.Count == names.Length ? fields : null;
    }

    private static string Text(byte[] utf8) => Encoding.UTF8.GetString(utf8).TrimStart('\uFEFF');

    private static ProfileLoadResult Refused(string? id, ProfileErrorCode code, string path, string? detail = null) =>
        new(null, id, [new ProfileError(code, path, detail)]);
}
