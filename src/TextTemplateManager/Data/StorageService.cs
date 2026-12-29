using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Platform;


namespace TextTemplateManager.Data;

/// <summary>All file IO for one data folder: the app's own files (data, settings, sync settings),
/// exports and the shared sync files. Every write goes through one per-path lock, which also feeds
/// the write-activity signals.</summary>
public sealed class StorageService
{
    /// <summary>Env var that redirects the whole data root. Set by the test suite and by dev/UI test runs
    /// so they can never touch real templates or settings; unset everywhere else.</summary>
    public const string DataDirOverrideVariable = "TTM_DATA_DIR";

    private const string DataFileName = "data.ttmdata";
    private const string SettingsFileName = "settings.ttmsettings";
    private const string SyncSettingsFileName = "sync.ttmsettings";

    private static readonly StorageJsonContext Json = new(new JsonSerializerOptions
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Relaxed escaping keeps '<' '>' '&' literal — readable, and safe for a local file.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    private readonly string _baseDirectory;

    /// <summary>Storage rooted at <paramref name="baseDirectory"/>, backups in <paramref name="backupDirectory"/>
    /// (default: a Backups folder inside it), the 1.x data read from <paramref name="legacyDirectory"/> (default: a
    /// TTM1 folder inside it), translation models in <paramref name="translationModelDirectory"/> (default: a
    /// TranslationModels folder inside it). Touches no files; the folder must exist before the first write
    /// (see <see cref="CreateDefault"/>).</summary>
    public StorageService(string baseDirectory, string? backupDirectory = null, string? legacyDirectory = null,
        string? translationModelDirectory = null)
    {
        _baseDirectory = baseDirectory;
        BackupDirectory = backupDirectory ?? Path.Combine(baseDirectory, "Backups");
        LegacyDirectory = legacyDirectory ?? Path.Combine(baseDirectory, "TTM1");
        TranslationModelDirectory = translationModelDirectory ?? Path.Combine(baseDirectory, "TranslationModels");
    }

    /// <summary>The app's storage: the environment's data folder, or the one <see cref="DataDirOverrideVariable"/>
    /// points to (backups and the 1.x data are then looked for inside it too). Creates the data folder.</summary>
    public static StorageService CreateDefault(IAppEnvironment environment)
    {
        string? overridden = Environment.GetEnvironmentVariable(DataDirOverrideVariable);
        bool redirected = !string.IsNullOrWhiteSpace(overridden);
        string baseDirectory = redirected ? Path.GetFullPath(overridden!) : environment.DataDirectory;
        Directory.CreateDirectory(baseDirectory);
        if (redirected) return new StorageService(baseDirectory);
        // Models can be downloaded again, so the installed app keeps them in LocalCache (not backed up or roamed).
        string? models = environment.IsPackaged
            ? Path.Combine(Windows.Storage.ApplicationData.Current.LocalCacheFolder.Path, "TranslationModels")
            : null;
        return new StorageService(baseDirectory, environment.BackupDirectory, AppEnvironment.LegacyDataDirectory, models);
    }

    /// <summary>Where automatic backups are written. Created on the first backup.</summary>
    public string BackupDirectory { get; }

    /// <summary>The 1.x data folder. Only ever read.</summary>
    public string LegacyDirectory { get; }

    /// <summary>The installed translation models, one folder per language pair. Created by the editor on first
    /// start.</summary>
    public string TranslationModelDirectory { get; }

    /// <summary>The installed official paste profiles, one folder per id. Created by the first install.</summary>
    public string OfficialProfileDirectory => Path.Combine(_baseDirectory, "PasteProfiles", "Official");

    /// <summary>The user's own paste profiles, one folder per id. Created by the first import.</summary>
    public string CustomProfileDirectory => Path.Combine(_baseDirectory, "PasteProfiles", "Custom");

    /// <summary>The last profile catalog accepted and the versions the user went back from. Created by the first
    /// check.</summary>
    public string ProfileCatalogDirectory => Path.Combine(_baseDirectory, "PasteProfiles", "Catalog");

    /// <summary>True when <paramref name="content"/> loads as a file of the given kind with the app's own
    /// loaders (backups only keep files that do).</summary>
    internal static bool Parses(BackupFileKind kind, byte[] content)
    {
        try
        {
            var reader = JsonReaderFor(content);
            return kind switch
            {
                BackupFileKind.Data or BackupFileKind.SyncFile => JsonSerializer.Deserialize(ref reader, Json.Folder) != null,
                BackupFileKind.Settings => JsonSerializer.Deserialize(ref reader, Json.AppSettings) != null,
                BackupFileKind.SyncSettings => JsonSerializer.Deserialize(ref reader, Json.SyncSettings) != null,
                _ => false,
            };
        }
        catch { return false; }
    }

    // Files from older versions may start with a UTF-8 BOM, which the reader doesn't skip by itself.
    private static Utf8JsonReader JsonReaderFor(byte[] content) =>
        new(content.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? content.AsSpan(3) : content);

    /// <summary>Settings as <see cref="SaveSettingsAsync"/> writes them.</summary>
    internal static byte[] SerializeSettings(AppSettings settings) => Utf8NoBom.GetBytes(JsonSerializer.Serialize(settings, Json.AppSettings));

    internal static AppSettings? ParseSettings(byte[] content)
    {
        try { var reader = JsonReaderFor(content); return JsonSerializer.Deserialize(ref reader, Json.AppSettings); }
        catch { return null; }
    }

    /// <summary>The JSON object in a file's content (a leading BOM skipped), or null.</summary>
    internal static System.Text.Json.Nodes.JsonObject? ParseObject(byte[] content)
    {
        try { var reader = JsonReaderFor(content); return System.Text.Json.Nodes.JsonNode.Parse(ref reader) as System.Text.Json.Nodes.JsonObject; }
        catch { return null; }
    }

    internal static SyncSettings? ParseSyncSettings(byte[] content)
    {
        try { var reader = JsonReaderFor(content); return JsonSerializer.Deserialize(ref reader, Json.SyncSettings); }
        catch { return null; }
    }

    /// <summary>Sync settings as <see cref="SaveSyncSettingsAsync"/> writes them.</summary>
    internal static byte[] SerializeSyncSettings(SyncSettings settings) => Utf8NoBom.GetBytes(JsonSerializer.Serialize(settings, Json.SyncSettings));

    internal static byte[] SerializeManifest(BackupManifest manifest) => JsonSerializer.SerializeToUtf8Bytes(manifest, Json.BackupManifest);

    internal static Folder? ParseTree(byte[] content)
    {
        try { var reader = JsonReaderFor(content); return TemplateLanguages.Repair(UnknownFields.Clean(JsonSerializer.Deserialize(ref reader, Json.Folder))); }
        catch { return null; }
    }

    /// <summary>A tree as the data file stores it (same text as <see cref="SaveAsync"/> writes).</summary>
    internal static byte[] SerializeTree(Folder root) => Utf8NoBom.GetBytes(JsonSerializer.Serialize(root, Json.Folder));

    internal static byte[] SerializeJournal(RestoreJournal journal) => JsonSerializer.SerializeToUtf8Bytes(journal, Json.RestoreJournal);

    internal static RestoreJournal? ParseJournal(byte[] content)
    {
        try { var reader = JsonReaderFor(content); return JsonSerializer.Deserialize(ref reader, Json.RestoreJournal); }
        catch { return null; }
    }

    internal static BackupManifest? ParseManifest(byte[] content)
    {
        try { var reader = JsonReaderFor(content); return JsonSerializer.Deserialize(ref reader, Json.BackupManifest); }
        catch { return null; }
    }

    // Serialize writes per file path so concurrent saves (e.g. rapid Sync-settings edits, which fire
    // two writes per click) can't open the same file at once -> ERROR_SHARING_VIOLATION. Single-
    // instance app, so an in-process lock per path suffices, and it isolates a slow/locked file (a
    // retrying OneDrive source) from unrelated writes the way one global lock would not.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _writeLocks =
        new(StringComparer.OrdinalIgnoreCase);

    private int _writesInFlight;
    private long _lastWriteTicks;

    /// <summary>True while any persisted write is queued or running. Every write goes through the lock
    /// below, so this covers sync files, templates and settings alike.</summary>
    public bool WritesInFlight => Volatile.Read(ref _writesInFlight) > 0;

    /// <summary>True when nothing has been written for <paramref name="quietMs"/>. Anything that copies the
    /// files (a backup) waits for this: a sync write caught partway is exactly how a copy ends up truncated
    /// or as a cloud conflict copy. A single idle instant isn't enough —
    /// the sync poll writes without any user input, so the quiet period is what makes it meaningful.</summary>
    private long _writeCount;

    /// <summary>Counts writes that changed a file (a save skipped as unchanged doesn't count), so a watcher can
    /// tell that something was saved since it last looked (the last-write time can't: two writes inside one
    /// clock tick look the same).</summary>
    public long WriteCount => Interlocked.Read(ref _writeCount);

    public bool WritesQuiet(int quietMs = 2000) =>
        !WritesInFlight && Environment.TickCount64 - Interlocked.Read(ref _lastWriteTicks) >= quietMs;

    /// <summary>Completes once no write is queued or running.</summary>
    public async Task WaitForWritesAsync()
    {
        while (WritesInFlight) await Task.Delay(50);
    }

    private volatile bool _writesSuspended;

    /// <summary>From now on every save is dropped (until the app restarts or <see cref="ResumeWrites"/>): a restore
    /// swaps in other files, and nothing the running app still holds may be written over them.</summary>
    public async Task SuspendWritesAsync()
    {
        _writesSuspended = true;
        await WaitForWritesAsync();
    }

    /// <summary>Saves are written again (a restore that failed changed nothing).</summary>
    public void ResumeWrites() => _writesSuspended = false;

    internal async Task WithWriteLock(string path, Func<Task> write)
    {
        if (_writesSuspended) return;
        if (_protectedPaths.ContainsKey(path)) return;   // unreadable and couldn't be set aside — never overwrite

        // Counted before the wait, so a write queued behind a slow one (a retrying OneDrive target)
        // still reads as work in progress.
        Interlocked.Increment(ref _writesInFlight);
        try
        {
            var gate = _writeLocks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try { await write(); }
            finally { gate.Release(); }
        }
        finally
        {
            Interlocked.Exchange(ref _lastWriteTicks, Environment.TickCount64);
            Interlocked.Decrement(ref _writesInFlight);
        }
    }

    /// <summary>One of the app's own files that existed but couldn't be read at load. <c>KeptAs</c> is where
    /// the original was moved; null when it couldn't be moved either (then it is never written this session).</summary>
    public sealed record UnreadableFile(string Path, string? KeptAs);

    private readonly ConcurrentQueue<UnreadableFile> _unreadable = new();
    private readonly ConcurrentDictionary<string, byte> _protectedPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns and clears the files reported unreadable since the last call.</summary>
    public IReadOnlyList<UnreadableFile> TakeUnreadableFiles()
    {
        var files = new List<UnreadableFile>();
        while (_unreadable.TryDequeue(out var f)) files.Add(f);
        return files;
    }

    /// <summary>Loads one of the app's own files (data, settings, sync settings). One that exists but can't
    /// be read or parsed is moved aside and reported, so the next save can't overwrite it with an empty
    /// tree or defaults. Returns null when the file is missing or was set aside.</summary>
    internal async Task<T?> LoadOwnFileAsync<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        var typeInfo = (JsonTypeInfo<T>)Json.GetTypeInfo(typeof(T))!;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                var value = JsonSerializer.Deserialize(await File.ReadAllTextAsync(path), typeInfo);
                if (value != null) return TemplateLanguages.Repair(UnknownFields.Clean(LegacyRtf.ConvertTree(value)));
                break;
            }
            catch (IOException) when (attempt < 2) { await Task.Delay(200); }   // briefly locked (antivirus, backup tool)
            catch (Exception) { break; }
        }
        SetAside(path);
        return null;
    }

    private void SetAside(string path)
    {
        string keptAs = $"{path}.broken-{DateTime.Now:yyyyMMdd-HHmmss}";
        try
        {
            File.Move(path, keptAs);
            _unreadable.Enqueue(new UnreadableFile(path, keptAs));
        }
        catch
        {
            _protectedPaths[path] = 0;
            _unreadable.Enqueue(new UnreadableFile(path, null));
        }
    }

    /// <summary>The live data folder.</summary>
    public string DataDirectory => _baseDirectory;

    public string GetDataPath() => Path.Combine(_baseDirectory, DataFileName);
    public string GetSettingsPath() => Path.Combine(_baseDirectory, SettingsFileName);
    public string GetSyncSettingsPath() => Path.Combine(_baseDirectory, SyncSettingsFileName);

    /// <summary>Per sync source, its file as last read or written here, what the sync merge compares both sides
    /// with. Only for this PC: not synced and not in backups.</summary>
    public string SyncStateDirectory => Path.Combine(_baseDirectory, "SyncState");

    /// <summary>The last synced copy of a source's file, named by the source and its path, so a source pointed at
    /// another file doesn't find the old one's.</summary>
    public string GetSyncStatePath(Guid sourceId, string sourcePath)
    {
        byte[] hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(sourcePath.ToUpperInvariant()));
        return Path.Combine(SyncStateDirectory, $"{sourceId:N}-{Convert.ToHexString(hash, 0, 8)}.json");
    }

    /// <summary>A source's last synced copy, or null when there is none or it doesn't load (it is then just
    /// written again).</summary>
    public async Task<Folder?> LoadSyncStateAsync(Guid sourceId, string sourcePath)
    {
        string path = GetSyncStatePath(sourceId, sourcePath);
        try { return File.Exists(path) ? ParseTree(await File.ReadAllBytesAsync(path)) : null; }
        catch { return null; }
    }

    public async Task SaveSyncStateAsync(Guid sourceId, string sourcePath, Folder root)
    {
        if (_writesSuspended) return;
        Directory.CreateDirectory(SyncStateDirectory);
        await SaveAsync(GetSyncStatePath(sourceId, sourcePath), root);
    }

    /// <summary>Deletes the last synced copies other than <paramref name="keep"/> (removed or inactive sources,
    /// old paths).</summary>
    public void DeleteSyncStatesExcept(IEnumerable<string> keep)
    {
        if (_writesSuspended || !Directory.Exists(SyncStateDirectory)) return;
        var kept = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(SyncStateDirectory))
            if (!kept.Contains(file))
                try { File.Delete(file); } catch { /* tried again at the next change of sources */ }
    }

    /// <summary>Append-only log for otherwise-fatal unhandled exceptions.</summary>
    public string GetCrashLogPath() => Path.Combine(_baseDirectory, "crash.log");

    /// <summary>Load the sync config, or a new empty one if none exists (or it was unreadable and set aside).</summary>
    public async Task<SyncSettings> LoadSyncSettingsAsync() =>
        await LoadOwnFileAsync<SyncSettings>(GetSyncSettingsPath()) ?? new SyncSettings();

    public async Task SaveSyncSettingsAsync(SyncSettings settings)
    {
        string json = JsonSerializer.Serialize(settings, Json.SyncSettings);
        string path = GetSyncSettingsPath();
        await WithWriteLock(path, () => WriteAtomicAsync(path, json));
    }

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    // Flushed to disk before the swap, so a crash or power loss leaves either the old file or the new
    // one in place, never a truncated mix.
    private static async Task WriteTempAsync(string tmpPath, string content)
    {
        await using var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None,
            bufferSize: 4096, FileOptions.Asynchronous);
        await fs.WriteAsync(Utf8NoBom.GetBytes(content));
        fs.Flush(flushToDisk: true);
    }

    private async Task WriteAtomicAsync(string path, string content)
    {
        string tmp = path + ".tmp";
        try
        {
            await WriteTempAsync(tmp, content);
            await MoveOverAsync(tmp, path);
        }
        catch
        {
            try { File.Delete(tmp); } catch { }
            throw;
        }
    }

    /// <summary>Moves a written temp file over its target, trying again for about a second while another program has
    /// the target open. False, with the temp file deleted, when <paramref name="stillWanted"/> says no before a new
    /// attempt.</summary>
    private async Task<bool> MoveOverAsync(string tmp, string path, Func<bool>? stillWanted = null)
    {
        for (int attempt = 0; ; attempt++)
        {
            if (attempt > 0 && stillWanted?.Invoke() == false)
            {
                File.Delete(tmp);
                return false;
            }
            try
            {
                File.Move(tmp, path, overwrite: true);
                Interlocked.Increment(ref _writeCount);
                return true;
            }
            // Windows answers "access denied", not a sharing violation, when another program has the target open.
            catch (Exception ex) when (attempt < 5 && (ex is IOException || ex is UnauthorizedAccessException && !IsReadOnly(path)))
            {
                await Task.Delay(200);
            }
        }
    }

    private static bool IsReadOnly(string path)
    {
        try { return File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly); }
        catch { return false; }
    }

    /// <summary>Save the root Folder to path (local or sync location).</summary>
    public async Task SaveAsync(string path, Folder root)
    {
        string json = JsonSerializer.Serialize(root, Json.Folder);
        await WithWriteLock(path, async () =>
        {
            // Skip the write if the file already matches, so its modified-time doesn't churn.
            if (File.Exists(path))
            {
                string? existing = await ReadAllTextSharedAsync(path);   // null while another program locks it
                if (string.Equals(existing, json, StringComparison.Ordinal))
                    return;
            }

            await WriteAtomicAsync(path, json);
        });
    }

    public static async Task<Folder?> LoadRootAsync(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            string json = await File.ReadAllTextAsync(filePath);
            return TemplateLanguages.Repair(UnknownFields.Clean(LegacyRtf.ConvertTree(JsonSerializer.Deserialize(json, Json.Folder))));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Storage Error: {ex.Message}");
            return null;
        }
    }

    // ---- Shared (non-locking) IO for sync files, which may live on OneDrive ----

    /// <summary>Read a root Folder without locking the file, retrying transient locks (OneDrive).</summary>
    public static async Task<Folder?> LoadRootSharedAsync(string filePath) => (await ReadRootSharedAsync(filePath)).Root;

    /// <summary>A sync file read: its tree, or null; <paramref name="Locked"/> when the file is there but stayed
    /// locked through the retries (worth reading again later, unlike a file that doesn't load).</summary>
    public sealed record SharedRead(Folder? Root, bool Locked);

    public static async Task<SharedRead> ReadRootSharedAsync(string filePath)
    {
        if (!File.Exists(filePath)) return new(null, false);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                return new(TemplateLanguages.Repair(UnknownFields.Clean(LegacyRtf.ConvertTree(await JsonSerializer.DeserializeAsync(fs, Json.Folder)))), false);
            }
            catch (IOException) { await Task.Delay(150); }        // transient lock -> retry
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Sync read error: {ex.Message}");
                return new(null, false);
            }
        }
        return new(null, File.Exists(filePath));
    }

    private static async Task<string?> ReadAllTextSharedAsync(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            return await r.ReadToEndAsync();
        }
        catch { return null; }
    }

    /// <summary>Write a sync file: skip if unchanged, else temp-then-atomic-move, retrying if the
    /// target is briefly locked (OneDrive). Returns why it couldn't be written (read-only file, a share
    /// refusing writes, a lock that outlasts the retries), or null; a failed write leaves no temp file.</summary>
    public async Task<string?> SaveSharedAsync(string path, Folder root) => (await SaveSharedCoreAsync(path, root, null)).Problem;

    /// <summary>A sync file write's outcome: why it failed, or null; <paramref name="SeenWriteUtc"/> is the file's
    /// write time when it now holds the tree (written, or already equal), null when nothing was written;
    /// <paramref name="WriteProtected"/> is null when that wasn't looked at.</summary>
    public sealed record SharedWrite(string? Problem, DateTime? SeenWriteUtc, bool? WriteProtected = null);

    /// <summary>Like <see cref="SaveSharedAsync"/>, but writes only while the file still has the write time
    /// <paramref name="lastSeenWriteUtc"/> (when it was last read or written here). A file changed since then holds
    /// another device's edit that isn't merged yet: it is left alone, and the next merge picks it up.</summary>
    public Task<SharedWrite> SaveSharedIfUnchangedAsync(string path, Folder root, DateTime lastSeenWriteUtc) =>
        SaveSharedCoreAsync(path, root, lastSeenWriteUtc);

    /// <summary>The file's last write time, or default when it's missing or can't be checked.</summary>
    public static DateTime LastWriteUtc(string path)
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default; }
        catch { return default; }
    }

    /// <summary>Whether the path names a .ttmdata file. Paths of sync files also come from restored backups, so nothing
    /// is written under another name (a script, another program's file). A colon would name a stream of another file.</summary>
    public static bool IsDataFileName(string path)
    {
        string name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        return !name.Contains(':') && Path.GetExtension(name).Equals(".ttmdata", StringComparison.OrdinalIgnoreCase);
    }

    // Whether the file differs from the tree only in how it is written (by another version, by hand): it is taken
    // through the same way in and out as the app's copy.
    private static bool SameTree(string? fileText, string json)
    {
        if (fileText == null || ParseTree(Encoding.UTF8.GetBytes(fileText)) is not { } tree) return false;
        var read = new Folder();
        SyncEngine.Merge(read, tree, "", Guid.Empty, allowSave: false);
        return string.Equals(JsonSerializer.Serialize(DataNode.BuildFileTree(read), Json.Folder), json, StringComparison.Ordinal);
    }

    private async Task<SharedWrite> SaveSharedCoreAsync(string path, Folder root, DateTime? lastSeenWriteUtc)
    {
        if (!IsDataFileName(path)) return new(Loc.Get("Sync_NotADataFile"), null);
        string json = JsonSerializer.Serialize(root, Json.Folder);
        var result = new SharedWrite(null, null);
        await WithWriteLock(path, async () =>
        {
            DateTime before = LastWriteUtc(path);
            string? existing = File.Exists(path) ? await ReadAllTextSharedAsync(path) : null;
            DateTime after = LastWriteUtc(path);
            if (lastSeenWriteUtc != null && before != after) return;   // written to while being read
            if (string.Equals(existing, json, StringComparison.Ordinal)) { result = new(null, after); return; }
            if (lastSeenWriteUtc != null && after != lastSeenWriteUtc) return;
            // Checked here too: with full access to the folder, the move would replace a file the user may only read.
            if (WriteProtection.Check(path) == true)
            {
                result = SameTree(existing, json) ? new(null, after, true) : new(Loc.Get("Sync_WriteProtected"), null, true);
                return;
            }

            string tmp = path + ".tmp";
            try
            {
                await WriteTempAsync(tmp, json);
                // Whatever had it open may have written to it.
                if (await MoveOverAsync(tmp, path, () => lastSeenWriteUtc == null || LastWriteUtc(path) == lastSeenWriteUtc))
                    result = new(null, LastWriteUtc(path), false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result = new(ex.Message, null);
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* leave temp if even delete fails */ }
            }
        });
        return result;
    }

    public async Task<AppSettings> LoadSettingsAsync() =>
        await LoadOwnFileAsync<AppSettings>(GetSettingsPath()) ?? new AppSettings();

    public async Task SaveSettingsAsync(AppSettings settings)
    {
        string path = GetSettingsPath();
        string json = JsonSerializer.Serialize(settings, Json.AppSettings);
        await WithWriteLock(path, () => WriteAtomicAsync(path, json));
    }
}
