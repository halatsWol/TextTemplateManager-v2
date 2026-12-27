using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using TextTemplateManager.Helpers;

namespace TextTemplateManager.Services.Translation;

/// <summary>What model.json in a pair's folder says: the registry name of the model (the engine reads its gemm
/// precision from it), and per file type the file name and the SHA-256 of its content.</summary>
public sealed record ModelInfo(string From, string To, string Name, string Version, string Architecture,
    Dictionary<string, string> Files, Dictionary<string, string> Hashes);

/// <summary>An installed direction: its folder and model.json.</summary>
public sealed record InstalledPair(string Directory, ModelInfo Info, long Size)
{
    public string From => Info.From;
    public string To => Info.To;

    /// <summary>Same files as the catalog's model for this direction (else an update is available).</summary>
    public bool Matches(ModelPair pair) =>
        pair.Version == Info.Version && pair.Files.Count == Info.Hashes.Count
        && pair.Files.All(f => Info.Hashes.TryGetValue(f.Type, out var h) && string.Equals(h, f.DecompressedHash, StringComparison.OrdinalIgnoreCase));
}

/// <summary>The installed translation models: one folder per direction ("en-de") with the model files and a
/// model.json, which the editor's translator reads (src/editor/src/translator/worker.js). Installs download
/// Mozilla's files, check both hashes, unpack them and only then put the folder in place.</summary>
public sealed partial class ModelStore
{
    public const string InfoFileName = "model.json";
    private const string PartialPrefix = ".partial-";
    private const string OldPrefix = ".old-";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string _attachmentBaseUrl;

    // One install at a time in the app: the Settings page and the daily update can ask for the same language.
    private static readonly SemaphoreSlim InstallGate = new(1, 1);

    // Installs running or waiting in the app, so exit can wait for them or stop them.
    private static readonly object ActiveLock = new();
    private static int _active;
    private static long _bytesQueued, _bytesDone;
    private static TaskCompletionSource _idle = Idle();
    private static readonly CancellationTokenSource StopForExit = new();

    private static TaskCompletionSource Idle()
    {
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        idle.SetResult();
        return idle;
    }

    /// <summary>An install is running or waiting somewhere in the app.</summary>
    public static bool Busy { get { lock (ActiveLock) return _active > 0; } }

    /// <summary>How far the running and waiting installs are, 0 to 1, by downloaded bytes.</summary>
    public static double Progress
    {
        get
        {
            lock (ActiveLock)
                return _bytesQueued == 0 ? 0 : Math.Min(1, (double)Interlocked.Read(ref _bytesDone) / _bytesQueued);
        }
    }

    /// <summary>Completes when no install runs any more.</summary>
    public static Task WhenIdle { get { lock (ActiveLock) return _idle.Task; } }

    /// <summary>Exit: stops every install; each leaves the installed version as it was.</summary>
    public static void StopAll() => StopForExit.Cancel();

    public static bool Stopped => StopForExit.IsCancellationRequested;

    /// <summary>Counts as a running install until disposed. For several installs in a row: without it the app is
    /// idle for a moment between two of them, and an exit that waits would quit there.</summary>
    public static IDisposable KeepBusy()
    {
        Enter(0);
        return new BusyScope();
    }

    private sealed class BusyScope : IDisposable
    {
        private int _disposed;
        public void Dispose() { if (Interlocked.Exchange(ref _disposed, 1) == 0) Leave(0); }
    }

    private static void Enter(long bytes)
    {
        lock (ActiveLock)
        {
            if (_active++ == 0)
            {
                _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _bytesQueued = 0;
                Interlocked.Exchange(ref _bytesDone, 0);
            }
            _bytesQueued += bytes;
        }
    }

    private static void Leave(long bytesLeft)
    {
        lock (ActiveLock)
        {
            // A failed or stopped install counts as done, so the others' progress still reaches 100 %.
            Interlocked.Add(ref _bytesDone, bytesLeft);
            if (--_active == 0) _idle.TrySetResult();
        }
    }

    /// <summary>The app's one client for Mozilla's servers.</summary>
    public static HttpClient Http { get; } = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"TextTemplateManager/{TextTemplateManager.Common.AppInfo.Version}");
        return http;
    }

    public ModelStore(string directory, string attachmentBaseUrl = ModelCatalog.AttachmentBaseUrl)
    {
        Directory = directory;
        _attachmentBaseUrl = attachmentBaseUrl;
    }

    public string Directory { get; }

    public static string FolderName(string from, string to) => $"{from}-{to}";

    /// <summary>The installed directions; folders without a readable model.json or with files missing are left out.</summary>
    public IReadOnlyList<InstalledPair> Installed()
    {
        var result = new List<InstalledPair>();
        if (!System.IO.Directory.Exists(Directory)) return result;
        foreach (var dir in System.IO.Directory.GetDirectories(Directory))
        {
            if (Path.GetFileName(dir).StartsWith('.')) continue;
            if (ReadInfo(dir) is not { } info || Path.GetFileName(dir) != FolderName(info.From, info.To)) continue;
            long size = 0;
            bool complete = true;
            foreach (var file in info.Files.Values)
            {
                var fi = new FileInfo(Path.Combine(dir, file));
                if (!fi.Exists) { complete = false; break; }
                size += fi.Length;
            }
            if (complete) result.Add(new InstalledPair(dir, info, size));
        }
        return result.OrderBy(p => FolderName(p.From, p.To), StringComparer.Ordinal).ToList();
    }

    /// <summary>Downloads and installs one direction, replacing an installed one. Reports the downloaded bytes.
    /// Nothing changes unless every file arrives with the published hashes.</summary>
    public Task InstallAsync(HttpClient http, ModelPair pair, IProgress<long>? downloaded = null, CancellationToken cancel = default) =>
        InstallAsync(http, [pair], downloaded, cancel);

    /// <summary>The same for several directions, one after the other, as one download: exit waits for all of them.
    /// Reports the bytes of all together; the first one that fails ends it, those before it stay installed.</summary>
    public async Task InstallAsync(HttpClient http, IReadOnlyList<ModelPair> pairs, IProgress<long>? downloaded = null, CancellationToken cancel = default)
    {
        foreach (var pair in pairs)
            if (!FolderPattern().IsMatch(FolderName(pair.From, pair.To)) || !AreSafe(pair.Files.Select(f => f.Name)))
                throw new InvalidDataException($"{pair.Key}: name not allowed");
        System.IO.Directory.CreateDirectory(Directory);
        long total = pairs.Sum(p => p.DownloadSize);
        Enter(total);
        long counted = 0;
        void Count(long n)
        {
            counted += n;
            Interlocked.Add(ref _bytesDone, n);
        }
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel, StopForExit.Token);
            var token = linked.Token;
            long before = 0;
            foreach (var pair in pairs)
            {
                await InstallGate.WaitAsync(token);
                // Off the UI thread: reading, hashing and unpacking ran there between awaits and froze the window.
                try { await Task.Run(() => InstallUnguardedAsync(http, pair, before, downloaded, Count, token), token); }
                finally { InstallGate.Release(); }
                before += pair.DownloadSize;
            }
        }
        finally { Leave(total - counted); }
    }

    private async Task InstallUnguardedAsync(HttpClient http, ModelPair pair, long before, IProgress<long>? downloaded,
        Action<long> count, CancellationToken cancel)
    {
        string partial = Path.Combine(Directory, PartialPrefix + FolderName(pair.From, pair.To));
        DeleteQuietly(partial);
        System.IO.Directory.CreateDirectory(partial);
        try
        {
            long total = before;
            // Every report is posted to the UI thread; one per chunk from a fast server starves its input.
            var sinceReport = System.Diagnostics.Stopwatch.StartNew();
            void Read(long n)
            {
                total += n;
                count(n);
                if (sinceReport.ElapsedMilliseconds < 100) return;
                sinceReport.Restart();
                downloaded?.Report(total);
            }
            foreach (var file in pair.Files)
            {
                string packed = Path.Combine(partial, file.Name + ".zst");
                await DownloadAsync(http, file, packed, Read, cancel);
                downloaded?.Report(total);
                await UnpackAsync(file, packed, Path.Combine(partial, file.Name), cancel);
                File.Delete(packed);
            }
            WriteInfo(partial, new ModelInfo(pair.From, pair.To, pair.ModelName, pair.Version, pair.Architecture,
                pair.Files.ToDictionary(f => f.Type, f => f.Name),
                pair.Files.ToDictionary(f => f.Type, f => f.DecompressedHash.ToLowerInvariant())));
            PutInPlace(partial, FolderName(pair.From, pair.To));
        }
        catch
        {
            DeleteQuietly(partial);
            throw;
        }
    }

    public void Remove(string from, string to) => DeleteQuietly(Path.Combine(Directory, FolderName(from, to)));

    /// <summary>Writes the given installed directions to a zip, to be imported on a PC without internet access.</summary>
    public void Export(IEnumerable<InstalledPair> pairs, string zipPath)
    {
        string temp = zipPath + ".tmp";
        File.Delete(temp);
        using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
        {
            foreach (var pair in pairs)
            {
                string folder = FolderName(pair.From, pair.To);
                zip.CreateEntryFromFile(Path.Combine(pair.Directory, InfoFileName), $"{folder}/{InfoFileName}", CompressionLevel.Optimal);
                foreach (var file in pair.Info.Files.Values)
                    zip.CreateEntryFromFile(Path.Combine(pair.Directory, file), $"{folder}/{file}", CompressionLevel.Optimal);
            }
        }
        File.Move(temp, zipPath, overwrite: true);
    }

    /// <summary>Installs the directions in an exported zip, each only if all its files match the hashes in its
    /// model.json. Returns the imported directions; throws <see cref="InvalidDataException"/> when the zip holds none.</summary>
    public IReadOnlyList<ModelInfo> Import(string zipPath)
    {
        var imported = new List<ModelInfo>();
        using var zip = ZipFile.OpenRead(zipPath);
        var folders = zip.Entries.Where(e => e.FullName.EndsWith("/" + InfoFileName, StringComparison.Ordinal))
            .Select(e => e.FullName[..^(InfoFileName.Length + 1)]).Where(f => !f.Contains('/')).ToList();
        // Checked before the first folder is touched: a name with "..\" or a root would delete and write outside the store.
        if (folders.FirstOrDefault(f => !FolderPattern().IsMatch(f)) is { } unsafeFolder)
            throw new InvalidDataException($"{unsafeFolder}: folder name not allowed");
        foreach (var folder in folders)
        {
            string partial = Path.Combine(Directory, PartialPrefix + folder);
            DeleteQuietly(partial);
            System.IO.Directory.CreateDirectory(partial);
            try
            {
                zip.GetEntry($"{folder}/{InfoFileName}")!.ExtractToFile(Path.Combine(partial, InfoFileName));
                if (ReadInfo(partial) is not { } info || folder != FolderName(info.From, info.To) || !AreSafe(info.Files.Values))
                    throw new InvalidDataException($"{folder}: model.json is not valid");
                foreach (var (type, file) in info.Files)
                {
                    var entry = zip.GetEntry($"{folder}/{file}") ?? throw new InvalidDataException($"{folder}: {file} is missing");
                    string target = Path.Combine(partial, file);
                    entry.ExtractToFile(target);
                    if (!info.Hashes.TryGetValue(type, out var expected) || !string.Equals(HashOf(target), expected, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"{folder}: {file} is damaged");
                }
                PutInPlace(partial, folder);
                imported.Add(info);
            }
            catch
            {
                DeleteQuietly(partial);
                throw;
            }
        }
        if (imported.Count == 0) throw new InvalidDataException(Loc.Get("Translation_ImportEmpty"));
        return imported;
    }

    private async Task DownloadAsync(HttpClient http, ModelFile file, string path, Action<long> read, CancellationToken cancel)
    {
        using var response = await http.GetAsync(_attachmentBaseUrl + file.Location, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var input = await response.Content.ReadAsStreamAsync(cancel))
        await using (var output = File.Create(path))
        {
            var buffer = new byte[81920];
            int n;
            while ((n = await input.ReadAsync(buffer, cancel)) > 0)
            {
                hash.AppendData(buffer, 0, n);
                await output.WriteAsync(buffer.AsMemory(0, n), cancel);
                read(n);
            }
        }
        if (!string.Equals(Convert.ToHexString(hash.GetHashAndReset()), file.Hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Loc.Format("Translation_DownloadDamaged", file.Name));
    }

    private static async Task UnpackAsync(ModelFile file, string packed, string path, CancellationToken cancel)
    {
        await using (var source = File.OpenRead(packed))
        await using (var input = new ZstdSharp.DecompressionStream(source))
        await using (var output = File.Create(path))
            await input.CopyToAsync(output, cancel);
        if (!string.Equals(HashOf(path), file.DecompressedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{file.Name} couldn't be unpacked.");
    }

    // Swaps the finished folder in, so the translator never sees half a model.
    private void PutInPlace(string partial, string folder)
    {
        string target = Path.Combine(Directory, folder);
        string old = Path.Combine(Directory, OldPrefix + folder);
        DeleteQuietly(old);
        if (System.IO.Directory.Exists(target)) System.IO.Directory.Move(target, old);
        System.IO.Directory.Move(partial, target);
        DeleteQuietly(old);
    }

    // Names from a zip or the online list end up in paths: a folder is language codes ("en-zh-Hans") only, a file
    // a plain name.
    [GeneratedRegex(@"\A[A-Za-z0-9]+(?:-[A-Za-z0-9]+)+\z")]
    private static partial Regex FolderPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*\z")]
    private static partial Regex FilePattern();

    private static bool AreSafe(IEnumerable<string> files) =>
        files.Any() && files.All(f => FilePattern().IsMatch(f) && !f.Equals(InfoFileName, StringComparison.OrdinalIgnoreCase));

    private static ModelInfo? ReadInfo(string dir)
    {
        try
        {
            var info = JsonSerializer.Deserialize<ModelInfo>(File.ReadAllText(Path.Combine(dir, InfoFileName)), Json);
            return info is { From.Length: > 0, To.Length: > 0, Name.Length: > 0, Files: not null, Hashes: not null } ? info : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static void WriteInfo(string dir, ModelInfo info) =>
        File.WriteAllText(Path.Combine(dir, InfoFileName), JsonSerializer.Serialize(info, Json));

    private static string HashOf(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void DeleteQuietly(string dir)
    {
        try { if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
