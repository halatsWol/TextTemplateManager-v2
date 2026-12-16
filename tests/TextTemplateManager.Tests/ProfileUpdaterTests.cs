using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TextTemplateManager.Engine.Profiles;
using TextTemplateManager.Engine.Tests;
using TextTemplateManager.Helpers;
using TextTemplateManager.Models;
using TextTemplateManager.Services.Pasting;
using Xunit;

namespace TextTemplateManager.Tests;

/// <summary>The official profiles' updates from the catalog: the daily check and what it installs on its own, the
/// catalog kept with its revocations, versions the user went back from, and that nothing goes online while it is
/// off.</summary>
public sealed class ProfileUpdaterTests : IDisposable
{
    private const string Id = ProfileIds.HtmlAtlassian;
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TestSigner Main = new("main"), Backup = new("backup", mayRevokeKeys: true), NextMain = new("main-next");
    private static readonly ProfileTrust Trust = new([Main.Key, Backup.Key, NextMain.Key]);

    private readonly string root = Path.Combine(Path.GetTempPath(), "ttm-tests", "updater-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, byte[]> server = new();
    private readonly List<string> fetched = new(), notices = new();
    private int reloads;

    private AppSettings Settings { get; } = new() { ProfileAutoCheck = true };
    private ProfileLibrary Library { get; set; }
    private ProfileUpdater Updater { get; }

    public ProfileUpdaterTests()
    {
        Library = NewLibrary();
        Updater = new ProfileUpdater(Settings, () => Library, Fetch, () => Now, (_, message) => notices.Add(message),
            () => { reloads++; return Task.CompletedTask; });
    }

    public void Dispose()
    {
        Updater.Dispose();
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private ProfileLibrary NewLibrary() =>
        new(Path.Combine(root, "Official"), Path.Combine(root, "Custom"), new SemVersion(2, 10, 0), Path.Combine(root, "Catalog"), Trust);

    private Task<byte[]> Fetch(Uri uri, long max, CancellationToken ct)
    {
        fetched.Add(uri.ToString());
        return server.TryGetValue(uri.ToString(), out var content) ? Task.FromResult(content) : throw new HttpRequestException("404", null, HttpStatusCode.NotFound);
    }

    private static byte[] Package(string version, TestSigner? signer = null, string id = Id)
    {
        var json = JsonNode.Parse(OfficialProfiles.BundledJson(Id))!.AsObject();
        json["id"] = id;
        json["version"] = version;
        using var zip = new MemoryStream();
        (signer ?? Main).Package(json.ToJsonString()).WriteZip(zip);
        return zip.ToArray();
    }

    // Serves the packages and a catalog listing them, signed by signer. The last version needs app requires; with
    // otherId a second profile is listed with the same versions.
    private void Publish(string[] versions, DateTime? published = null, TestSigner? signer = null, string[]? revoked = null, string[]? revokedKeys = null,
        string requires = "2.10.0", string? otherId = null)
    {
        JsonArray List(string id)
        {
            var list = new JsonArray();
            foreach (string version in versions)
            {
                byte[] package = Package(version, id: id);
                string url = $"https://software.kmarflow.com/TextTemplateManager-v2/profiles/{id}/{version}.ttmprofile";
                server[url] = package;
                list.Add(new JsonObject
                {
                    ["version"] = version, ["formatVersion"] = 1, ["minAppVersion"] = version == versions[^1] ? requires : "2.10.0", ["size"] = package.Length,
                    ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(package)), ["url"] = url,
                });
            }
            return list;
        }
        var profiles = new JsonArray(new JsonObject { ["id"] = Id, ["name"] = "HTML (Atlassian)", ["versions"] = List(Id) });
        if (otherId != null) profiles.Add(new JsonObject { ["id"] = otherId, ["name"] = "Other", ["description"] = "For tests", ["versions"] = List(otherId) });
        var catalog = new JsonObject
        {
            ["formatVersion"] = 1,
            ["published"] = (published ?? Now).ToString("o"),
            ["profiles"] = profiles,
            ["revoked"] = new JsonArray([.. (revoked ?? []).Select(v => (JsonNode)new JsonObject { ["id"] = Id, ["version"] = v })]),
            ["keys"] = new JsonObject { ["revoked"] = new JsonArray([.. (revokedKeys ?? []).Select(k => (JsonNode)k)]) },
        };
        byte[] json = Encoding.UTF8.GetBytes(catalog.ToJsonString());
        server[ProfileUpdater.CatalogUrl] = json;
        server[ProfileUpdater.SignatureUrl] = JsonSerializer.SerializeToUtf8Bytes(new { keyId = (signer ?? Main).Key.Id, signature = (signer ?? Main).Sign(json) });
    }

    private string? Installed() => Library.Official.Load(Id)?.Profile?.Version.ToString();

    [Fact]
    public async Task Nothing_goes_online_while_the_check_is_off_or_not_due()
    {
        Publish(["1.1.0"]);
        Settings.ProfileAutoCheck = false;
        Assert.Null(await Updater.TickAsync());

        Settings.ProfileAutoCheck = true;
        Settings.ProfileLastCheck = Now.AddHours(-5).ToString("o");
        Assert.Null(await Updater.TickAsync());
        Assert.Empty(fetched);
    }

    [Fact]
    public async Task Nothing_goes_online_while_the_policy_turns_downloads_off()
    {
        Publish(["1.0.0", "1.1.0"]);
        var policy = new ProfilePolicy(CustomProfilesMode.Allowed, Downloads: false);
        using var governed = new ProfileUpdater(Settings, () => Library, Fetch, () => Now, (_, message) => notices.Add(message),
            () => { reloads++; return Task.CompletedTask; }, () => policy);
        Settings.ProfileAutoInstall = true;

        Assert.False(governed.DownloadsAllowed);
        Assert.Null(await governed.TickAsync());
        Assert.Equal(Loc.Get("PasteProfiles_DownloadsOffByPolicy"), (await governed.CheckAsync(install: true, notify: true)).Problem);
        var version = new CatalogVersion(new SemVersion(1, 1, 0), 1, new SemVersion(2, 10, 0), 1, "", new Uri("https://example.invalid/p"), null);
        Assert.Equal(Loc.Get("PasteProfiles_DownloadsOffByPolicy"), await governed.InstallAsync(Id, version));
        Assert.Empty(fetched);
        Assert.Null(Installed());
        Assert.Null(Settings.ProfileLastCheck);

        // Read again before every check: lifted, the next tick goes online.
        policy = ProfilePolicy.Default;
        Assert.Equal("1.1.0", Assert.Single((await governed.TickAsync())!.Installed).Offered.Version.ToString());
    }

    [Fact]
    public async Task The_daily_check_installs_a_minor_update_on_its_own_when_allowed()
    {
        Publish(["1.0.0", "1.1.0"]);
        Settings.ProfileAutoInstall = true;

        var result = await Updater.TickAsync();

        Assert.Null(result!.Problem);
        Assert.Equal("1.1.0", Assert.Single(result.Installed).Offered.Version.ToString());
        Assert.Equal("1.1.0", Installed());
        Assert.Equal(1, reloads);
        Assert.Empty(notices);
        Assert.Equal(Now, DateTime.Parse(Settings.ProfileLastCheck!, null, System.Globalization.DateTimeStyles.RoundtripKind));
    }

    [Fact]
    public async Task Without_automatic_download_it_only_tells()
    {
        Publish(["1.1.0"]);

        var result = await Updater.TickAsync();

        Assert.Single(result!.Offered);
        Assert.Empty(result.Installed);
        Assert.Null(Installed());
        Assert.Contains("HTML/Atlassian", Assert.Single(notices));
        Assert.Equal(0, reloads);
    }

    [Fact]
    public async Task A_major_version_is_never_installed_on_its_own_but_can_be_by_hand()
    {
        Publish(["2.0.0"]);
        Settings.ProfileAutoInstall = true;

        var result = await Updater.CheckAsync(install: true, notify: true);
        Assert.False(Assert.Single(result.Offered).Automatic);
        Assert.Null(Installed());
        Assert.Single(notices);

        Assert.Null(await Updater.InstallAsync(Id, result.Offered[0].Offered));
        Assert.Equal("2.0.0", Installed());
    }

    [Fact]
    public async Task A_version_gone_back_from_is_not_installed_again_on_its_own()
    {
        Publish(["1.1.0"]);
        Library.Skip(Id, new SemVersion(1, 1, 0));
        Assert.False(Assert.Single((await Updater.CheckAsync(install: true, notify: false)).Offered).Automatic);
        Assert.Null(Installed());

        Publish(["1.1.0", "1.2.0"], Now.AddDays(1));
        var result = await Updater.CheckAsync(install: true, notify: false);
        Assert.Equal("1.2.0", Assert.Single(result.Installed).Offered.Version.ToString());

        // An update started by hand forgets the version gone back from.
        Library.Skip(Id, new SemVersion(1, 2, 0));
        Assert.Null(await Updater.InstallAsync(Id, result.Offered[0].Offered));
        Assert.Null(NewLibrary().Skipped(Id));
    }

    [Fact]
    public async Task A_failed_check_is_tried_again_at_the_next_tick()
    {
        var result = await Updater.TickAsync();

        Assert.NotNull(result!.Problem);
        Assert.Null(Settings.ProfileLastCheck);
    }

    [Fact]
    public async Task A_missing_catalog_or_file_is_told_as_unavailable_for_now()
    {
        Assert.Equal(Loc.Format("PasteProfiles_CatalogUnavailable", 404), (await Updater.CheckAsync(install: false, notify: false)).Problem);

        Publish(["1.1.0"]);
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);
        server.Remove(server.Keys.Single(k => k.EndsWith("1.1.0.ttmprofile")));
        var offered = ProfileUpdater.Plan(Library, Library.Load()).Single().Offered;
        Assert.Equal(Loc.Format("PasteProfiles_FileUnavailable", 404), await Updater.InstallAsync(Id, offered));
    }

    public static TheoryData<Exception, string> Failures => new()
    {
        { new HttpRequestException("x", null, HttpStatusCode.ServiceUnavailable), "PasteProfiles_CatalogUnavailable" },
        { new HttpRequestException("x", null, HttpStatusCode.Forbidden), "PasteProfiles_CatalogUnavailable" },
        { new HttpRequestException("No such host is known."), "PasteProfiles_NoConnection" },
        { new TaskCanceledException(), "PasteProfiles_TimedOut" },
        { new InvalidDataException("too large"), "PasteProfiles_TooLarge" },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void A_failed_request_is_told_in_plain_words(Exception failure, string key) =>
        Assert.Equal(Loc.Format(key, (int?)(failure as HttpRequestException)?.StatusCode), ProfileUpdater.Describe(failure, catalog: true));

    [Fact]
    public async Task A_download_that_does_not_match_the_catalog_is_not_installed()
    {
        Publish(["1.1.0"]);
        server[server.Keys.Single(k => k.EndsWith("1.1.0.ttmprofile"))] = Package("1.1.0", new TestSigner("main"));
        Settings.ProfileAutoInstall = true;

        var result = await Updater.CheckAsync(install: true, notify: false);

        Assert.Empty(result.Installed);
        Assert.NotNull(result.Problem);
        Assert.Null(Installed());
    }

    [Fact]
    public async Task The_catalog_and_its_revocations_are_kept_for_the_next_start()
    {
        Publish(["1.0.0", "1.1.0"], revoked: ["1.1.0"]);
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);

        Library = NewLibrary();
        Assert.Equal(Now, Library.Catalog?.Published.UtcDateTime);
        Assert.True(Library.Trust.IsRevoked(Id, new SemVersion(1, 1, 0)));
        Assert.Equal("1.0.0", Library.Catalog!.Installable(Id, Library.AppVersion, Library.Trust)?.Version.ToString());

        Publish(["1.1.0"], Now.AddDays(-1));
        Assert.Contains(nameof(ProfileErrorCode.OutdatedCatalog), (await Updater.CheckAsync(install: false, notify: false)).Problem);
        Assert.Equal(Now, Library.Catalog?.Published.UtcDateTime);
    }

    [Fact]
    public async Task A_catalog_that_revokes_the_key_of_the_kept_one_replaces_it_even_when_dated_earlier()
    {
        // A stolen main key signed a catalog dated far ahead.
        Publish(["1.1.0"], Now.AddYears(5));
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);

        Publish(["1.1.0"], Now, Backup, revokedKeys: ["main"]);
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);
        Assert.Equal("backup", Library.Catalog?.SignedBy);
        Assert.True(NewLibrary().Trust.IsRevokedKey("main"));

        // Main may not do the same to the backup key.
        Publish(["1.1.0"], Now.AddYears(6), Main, revokedKeys: ["backup"]);
        Assert.Contains(nameof(ProfileErrorCode.RevokedKey), (await Updater.CheckAsync(install: false, notify: false)).Problem);
    }

    [Fact]
    public async Task A_revoked_key_stays_revoked_after_a_catalog_signed_by_another_main_key()
    {
        Publish(["1.1.0"], Now, Backup, revokedKeys: ["main"]);
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);

        Publish(["1.1.0"], Now.AddDays(1), NextMain, revokedKeys: ["main"]);
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);

        Library = NewLibrary();
        Assert.Equal("main-next", Library.Catalog?.SignedBy);
        Assert.True(Library.Trust.IsRevokedKey("main"));
        Publish(["1.2.0"], Now.AddDays(2), Main);
        Assert.Contains(nameof(ProfileErrorCode.RevokedKey), (await Updater.CheckAsync(install: false, notify: false)).Problem);
    }

    [Fact]
    public async Task Settings_is_offered_updates_downloads_and_what_needs_a_newer_app()
    {
        const string other = "marflow.other";
        Publish(["1.0.0", "1.1.0", "1.2.0"], requires: "2.11.0", otherId: other);
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);

        var offers = ProfileUpdater.Offers(Library, Library.Load());

        var update = offers.Single(o => o.Id == Id);
        Assert.Equal("1.0.0", update.Installed?.ToString());
        Assert.Equal("1.1.0", update.Installable?.Version.ToString());
        Assert.Equal("1.2.0", update.TooNew?.Version.ToString());
        Assert.Equal("2.11.0", update.TooNew?.MinAppVersion.ToString());

        var download = offers.Single(o => o.Id == other);
        Assert.Null(download.Installed);
        Assert.Equal("1.1.0", download.Installable?.Version.ToString());
        Assert.Equal("For tests", download.Description);

        Assert.Null(await Updater.InstallAsync(other, download.Installable!));
        var after = ProfileUpdater.Offers(Library, Library.Load()).Single(o => o.Id == other);
        Assert.Equal("1.1.0", after.Installed?.ToString());
        Assert.Null(after.Installable);
        Assert.Equal("1.2.0", after.TooNew?.Version.ToString());
    }

    [Fact]
    public async Task Nothing_is_offered_without_a_catalog_or_when_all_is_current()
    {
        Assert.Empty(ProfileUpdater.Offers(Library, Library.Load()));

        Publish(["1.0.0", "1.1.0"], revoked: ["1.1.0"]);
        Assert.Null((await Updater.CheckAsync(install: false, notify: false)).Problem);
        Assert.Empty(ProfileUpdater.Offers(Library, Library.Load()));
    }

    [Theory]
    [InlineData("1.0.0", "1.9.3", false)]
    [InlineData("1.4.0", "2.0.0", true)]
    [InlineData("0.3.0", "0.3.5", false)]
    [InlineData("0.3.0", "0.4.0", true)]
    [InlineData("0.9.0", "1.0.0", true)]
    public void A_new_major_version_or_a_minor_one_below_1_is_a_major_step(string from, string to, bool major) =>
        Assert.Equal(major, ProfileUpdater.IsMajorStep(V(from), V(to)));

    private static SemVersion V(string text) => SemVersion.TryParse(text, out var version) ? version : throw new FormatException(text);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_response_longer_than_allowed_is_refused_with_or_without_its_length(bool withLength)
    {
        using var http = new HttpClient(new FixedHandler(new byte[5000], withLength));
        await Assert.ThrowsAsync<InvalidDataException>(() => ProfileUpdater.FetchAsync(http, new Uri("https://example.test/x"), 4096, default));
        Assert.Equal(5000, (await ProfileUpdater.FetchAsync(http, new Uri("https://example.test/x"), 5000, default)).Length);
    }

    private sealed class FixedHandler(byte[] content, bool withLength) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = withLength ? new ByteArrayContent(content) : new UnknownLength(content) });
    }

    // Like a chunked response: no Content-Length, so only the reading itself can stop it.
    private sealed class UnknownLength(byte[] content) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(content).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
