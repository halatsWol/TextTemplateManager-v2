using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using TextTemplateManager.Common;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Translation;

namespace TextTemplateManager.Services.Pasting;

/// <summary>A newer version of an official profile that is in use. <see cref="Automatic"/>: one the daily check may
/// install on its own, not a major version and not one the user went back from.</summary>
public sealed record ProfileUpdate(string Id, string Name, SemVersion Installed, CatalogVersion Offered, bool Automatic);

/// <summary>What the catalog has for an official profile, for Settings: <see cref="Installable"/> is newer than
/// <see cref="Installed"/> (null when it isn't installed), <see cref="TooNew"/> a newer one this app can't install
/// yet.</summary>
public sealed record ProfileOffer(string Id, string Name, string? Description, IReadOnlyList<string> Targets, SemVersion? Installed,
    CatalogVersion? Installable, CatalogVersion? TooNew);

/// <summary>What one check found and did; <see cref="Problem"/> is a sentence for the user.</summary>
public sealed record ProfileUpdateResult(IReadOnlyList<ProfileUpdate> Offered, IReadOnlyList<ProfileUpdate> Installed, string? Problem);

/// <summary>Updates the official profiles from the signed catalog: once a day when the option is on (an hourly tick
/// asks whether a day has passed since the last check), or when asked. With automatic download on it installs the
/// updates it may; anything else is told to the user. Off by default; nothing goes online while it is off, nor while
/// the PasteProfileDownloads policy turns downloads off (read again before every check and download).</summary>
public sealed class ProfileUpdater : IDisposable
{
    public const string CatalogUrl = SupportLinks.WebsiteUrl + "profiles/" + ProfileCatalog.FileName;
    public const string SignatureUrl = SupportLinks.WebsiteUrl + "profiles/" + ProfileCatalog.SignatureFileName;

    private const long MaxCatalogSize = 4 * 1024 * 1024, MaxSignatureSize = 4096;
    private static readonly TimeSpan FirstTick = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan TickInterval = TimeSpan.FromHours(1);

    private readonly AppSettings _settings;
    private readonly Func<ProfileLibrary?> _library;
    private readonly Func<Uri, long, CancellationToken, Task<byte[]>> _fetch;
    private readonly Func<DateTime> _now;
    private readonly Action<string, string>? _notify;
    private readonly Func<Task> _reload;
    private readonly Func<ProfilePolicy> _readPolicy;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _loop;
    private PeriodicTimer? _timer;

    public ProfileUpdater(AppSettings settings, Func<ProfileLibrary?> library, Func<Task> reload, Action<string, string>? notify = null)
        : this(settings, library, (uri, max, ct) => FetchAsync(Http, uri, max, ct), () => DateTime.UtcNow, notify, reload, ProfilePolicy.Read) { }

    internal ProfileUpdater(AppSettings settings, Func<ProfileLibrary?> library, Func<Uri, long, CancellationToken, Task<byte[]>> fetch,
        Func<DateTime> now, Action<string, string>? notify, Func<Task> reload, Func<ProfilePolicy>? readPolicy = null)
    {
        _readPolicy = readPolicy ?? (() => ProfilePolicy.Default);
        _settings = settings;
        _library = library;
        _fetch = fetch;
        _now = now;
        _notify = notify;
        _reload = reload;
    }

    /// <summary>The app's one client for the profile catalog.</summary>
    public static HttpClient Http { get; } = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"TextTemplateManager/{AppInfo.Version}");
        return http;
    }

    /// <summary>Reads a response of at most <paramref name="max"/> bytes; a longer one is refused before it is all
    /// read.</summary>
    public static async Task<byte[]> FetchAsync(HttpClient http, Uri uri, long max, CancellationToken ct)
    {
        using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > max) throw new InvalidDataException($"{uri}: too large");
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        using var content = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            if (content.Length + read > max) throw new InvalidDataException($"{uri}: too large");
            content.Write(buffer, 0, read);
        }
        return content.ToArray();
    }

    /// <summary>The updates the catalog offers for the official profiles in <paramref name="set"/>: the newest version
    /// this app can install when it is newer than the one in use. Automatic only within the same major version (the
    /// same minor one for 0.x) and above a version the user went back from.</summary>
    public static IReadOnlyList<ProfileUpdate> Plan(ProfileLibrary library, ProfileSet set)
    {
        if (library.Catalog is not { } catalog) return [];
        var updates = new List<ProfileUpdate>();
        foreach (var profile in set.All.Where(p => !set.IsCustom(p.Id)))
        {
            if (catalog.Installable(profile.Id, library.AppVersion, library.Trust) is not { } offered || offered.Version <= profile.Version) continue;
            bool skipped = library.Skipped(profile.Id) is { } s && offered.Version <= s;
            updates.Add(new(profile.Id, profile.Name, profile.Version, offered, !IsMajorStep(profile.Version, offered.Version) && !skipped));
        }
        return updates;
    }

    /// <summary>A new major version, or a new minor one below 1.0; neither is installed on its own.</summary>
    public static bool IsMajorStep(SemVersion from, SemVersion to) => from.Major != to.Major || (from.Major == 0 && from.Minor != to.Minor);

    /// <summary>Every catalog profile with something to offer against <paramref name="set"/>: an update or a download
    /// this app can install, or a newer version that needs a newer app.</summary>
    public static IReadOnlyList<ProfileOffer> Offers(ProfileLibrary library, ProfileSet set)
    {
        if (library.Catalog is not { } catalog) return [];
        var offers = new List<ProfileOffer>();
        foreach (var entry in catalog.Profiles)
        {
            var installed = set.All.FirstOrDefault(p => p.Id == entry.Id && !set.IsCustom(p.Id))?.Version;
            var installable = catalog.Installable(entry.Id, library.AppVersion, library.Trust);
            if (installable is not null && installed is { } i && installable.Version <= i) installable = null;
            var newest = catalog.Newest(entry.Id, library.Trust);
            var floor = installable?.Version ?? installed;
            var tooNew = newest is not null && newest != installable && (floor is null || newest.Version > floor) ? newest : null;
            if (installable is not null || tooNew is not null) offers.Add(new(entry.Id, entry.Name, entry.Description, entry.Targets, installed, installable, tooNew));
        }
        return offers;
    }

    public static bool IsDue(DateTime? lastUtc, DateTime nowUtc) => TranslationUpdater.IsDue(lastUtc, nowUtc);

    /// <summary>False while the PasteProfileDownloads policy turns catalog checks and downloads off.</summary>
    public bool DownloadsAllowed => _readPolicy().Downloads;

    public void Start()
    {
        _loop = new CancellationTokenSource();
        var ct = _loop.Token;
        _ = Task.Run(async () =>
        {
            await Task.Delay(FirstTick, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var timer = _timer = new PeriodicTimer(TickInterval);
            if (ct.IsCancellationRequested) { timer.Dispose(); return; }
            try
            {
                do { await TickAsync(ct); } while (!ct.IsCancellationRequested && await timer.WaitForNextTickAsync());
            }
            catch (OperationCanceledException) { }
            finally { timer.Dispose(); }
        });
    }

    /// <summary>Checks when the option is on and a check is due.</summary>
    public async Task<ProfileUpdateResult?> TickAsync(CancellationToken ct = default)
    {
        if (!_settings.ProfileAutoCheck || !DownloadsAllowed || !IsDue(TranslationUpdater.ParseLastCheck(_settings.ProfileLastCheck), _now())) return null;
        var result = await CheckAsync(_settings.ProfileAutoInstall, notify: true, ct);
        if (result.Problem == null) _settings.ProfileLastCheck = _now().ToString("o", CultureInfo.InvariantCulture);
        return result;
    }

    /// <summary>Loads the catalog and, with <paramref name="install"/>, installs the automatic updates. With
    /// <paramref name="notify"/> the user is told about the ones left.</summary>
    public async Task<ProfileUpdateResult> CheckAsync(bool install, bool notify, CancellationToken ct = default)
    {
        if (_library() is not { } library) return new([], [], null);
        if (!DownloadsAllowed) return new([], [], Loc.Get("PasteProfiles_DownloadsOffByPolicy"));
        await _gate.WaitAsync(ct);
        try
        {
            try
            {
                byte[] signature = await _fetch(new Uri(SignatureUrl), MaxSignatureSize, ct);
                byte[] json = await _fetch(new Uri(CatalogUrl), MaxCatalogSize, ct);
                if (library.AcceptCatalog(json, signature) is { } refused) return new([], [], Loc.Format("PasteProfiles_CatalogRefused", refused));
            }
            catch (Exception ex) when (IsDownloadProblem(ex)) { return new([], [], Describe(ex, catalog: true)); }

            var offered = Plan(library, library.Load());
            var installed = new List<ProfileUpdate>();
            string? problem = null;
            if (install)
                foreach (var update in offered.Where(u => u.Automatic))
                {
                    if (await InstallCoreAsync(library, update.Id, update.Offered, ct) is { } error)
                        problem = Loc.Format("PasteProfiles_DownloadFailed", update.Name, error);
                    else installed.Add(update);
                }

            if (installed.Count > 0) await _reload();
            var left = offered.Except(installed).ToList();
            if (notify && left.Count > 0)
                _notify?.Invoke(Loc.Get("PasteProfiles_UpdatesTitle"), Loc.Format("PasteProfiles_UpdatesText", string.Join(", ", left.Select(u => u.Name))));
            return new(offered, installed, problem);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Downloads and installs one catalog version, as Settings' Download and Update do; it also forgets a
    /// version the user went back from. Gives the problem, null when it is installed.</summary>
    public async Task<string?> InstallAsync(string id, CatalogVersion version, CancellationToken ct = default)
    {
        if (_library() is not { } library) return null;
        if (!DownloadsAllowed) return Loc.Get("PasteProfiles_DownloadsOffByPolicy");
        await _gate.WaitAsync(ct);
        try
        {
            if (await InstallCoreAsync(library, id, version, ct) is { } problem) return problem;
            library.Skip(id, null);
        }
        finally { _gate.Release(); }
        await _reload();
        return null;
    }

    private async Task<string?> InstallCoreAsync(ProfileLibrary library, string id, CatalogVersion version, CancellationToken ct)
    {
        byte[] download;
        try { download = await _fetch(version.Url, version.Size, ct); }
        catch (Exception ex) when (IsDownloadProblem(ex)) { return Describe(ex, catalog: false); }

        var checkedDownload = ProfileCatalog.CheckDownload(id, version, download, library.Trust, library.AppVersion);
        if (checkedDownload.Package is not { } package) return checkedDownload.Error?.ToString();
        var result = library.Official.Install(package);
        return result.Success ? null : string.Join("; ", result.Errors);
    }

    private static bool IsDownloadProblem(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or InvalidDataException or IOException or UnauthorizedAccessException;

    /// <summary>A failed request as the user is told it: any answer from the server means the file isn't there for now,
    /// no answer a connection problem. The raw message goes to the debug log.</summary>
    internal static string Describe(Exception ex, bool catalog)
    {
        System.Diagnostics.Debug.WriteLine($"[PROFILES] {ex.GetType().Name}: {ex.Message}");
        return ex switch
        {
            HttpRequestException { StatusCode: { } status } => catalog
                ? Loc.Format("PasteProfiles_CatalogUnavailable", (int)status) : Loc.Format("PasteProfiles_FileUnavailable", (int)status),
            HttpRequestException => Loc.Get("PasteProfiles_NoConnection"),
            TaskCanceledException => Loc.Get("PasteProfiles_TimedOut"),
            InvalidDataException => Loc.Get("PasteProfiles_TooLarge"),
            _ => ex.Message,
        };
    }

    public void Dispose()
    {
        _loop?.Cancel();
        _timer?.Dispose();
        _loop?.Dispose();
        _gate.Dispose();
    }
}
