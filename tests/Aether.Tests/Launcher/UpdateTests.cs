using System.Security.Cryptography;
using Aether.Launcher.Core.Updates;
using Aether.Shared;
using Aether.Shared.Models;

namespace Aether.Tests.Launcher;

public class DownloaderTests : IDisposable
{
    private readonly TempDir _t = new();
    private readonly TestServer _server = new();
    private readonly HttpClient _http = new();
    private readonly byte[] _data;
    private readonly ReleaseFile _file;

    public DownloaderTests()
    {
        _data = new byte[300_000]; new Random(7).NextBytes(_data);
        _file = new ReleaseFile { Path = "a.bin", Url = _server.Add("a.bin", _data), Size = _data.Length, Sha256 = Convert.ToHexString(SHA256.HashData(_data)).ToLowerInvariant() };
    }

    public void Dispose() { _http.Dispose(); _server.Dispose(); _t.Dispose(); }

    [Fact]
    public async Task Full_download_verifies_and_reports_progress()
    {
        var dest = _t.File("out", "a.bin"); var last = new DownloadProgress(0, 0);
        await new Downloader(_http).DownloadAsync(_file, dest, new SyncProgress(p => last = p), default);
        Assert.Equal(_data, File.ReadAllBytes(dest));
        Assert.False(File.Exists(dest + ".part"));
        Assert.Equal(_data.Length, last.Received);
        Assert.Equal(_data.Length, last.Total);
    }

    [Fact]
    public async Task Interrupted_download_keeps_part_file_and_next_call_resumes_with_range()
    {
        var dest = _t.File("a.bin");
        _server.DropAfterBytesOnce = 100_000;
        await Assert.ThrowsAsync<DownloadFailedException>(() => new Downloader(_http).DownloadAsync(_file, dest, null, default));
        Assert.False(File.Exists(dest));
        var partial = new FileInfo(dest + ".part").Length;
        Assert.InRange(partial, 1, _data.Length - 1);

        await new Downloader(_http).DownloadAsync(_file, dest, null, default);

        Assert.Equal(_data, File.ReadAllBytes(dest));
        Assert.Equal($"bytes={partial}-", _server.RangeHeaders.Last());
    }

    [Fact]
    public async Task Wrong_hash_throws_and_leaves_no_file()
    {
        var dest = _t.File("a.bin");
        var bad = new ReleaseFile { Path = "a.bin", Url = _file.Url, Size = _file.Size, Sha256 = new string('0', 64) };
        var ex = await Assert.ThrowsAsync<HashMismatchException>(() => new Downloader(_http).DownloadAsync(bad, dest, null, default));
        Assert.Contains("a.bin", ex.Message);
        Assert.False(File.Exists(dest));
        Assert.False(File.Exists(dest + ".part"));
    }

    [Fact]
    public async Task Corrupt_part_file_is_discarded_and_download_restarts()
    {
        var dest = _t.File("a.bin");
        File.WriteAllBytes(dest + ".part", new byte[50_000]);
        await new Downloader(_http).DownloadAsync(_file, dest, null, default);
        Assert.Equal(_data, File.ReadAllBytes(dest));
        Assert.Equal(new string?[] { "bytes=50000-", null }, _server.RangeHeaders);
    }

    [Fact]
    public async Task Server_ignoring_range_restarts_cleanly()
    {
        var dest = _t.File("a.bin");
        File.WriteAllBytes(dest + ".part", _data.Take(1000).ToArray());
        _server.IgnoreRange = true;
        await new Downloader(_http).DownloadAsync(_file, dest, null, default);
        Assert.Equal(_data, File.ReadAllBytes(dest));
    }

    [Fact]
    public async Task Part_file_longer_than_the_file_restarts()
    {
        var dest = _t.File("a.bin");
        File.WriteAllBytes(dest + ".part", new byte[_data.Length + 10]);
        await new Downloader(_http).DownloadAsync(_file, dest, null, default);
        Assert.Equal(_data, File.ReadAllBytes(dest));
    }

    [Fact]
    public async Task Already_present_file_with_right_hash_is_not_downloaded_again()
    {
        var dest = _t.File("a.bin"); File.WriteAllBytes(dest, _data);
        await new Downloader(_http).DownloadAsync(_file, dest, null, default);
        Assert.Equal(0, _server.Requests);
    }

    [Fact]
    public async Task Missing_file_on_server_throws_with_url_and_status()
    {
        var f = new ReleaseFile { Path = "x", Url = _server.BaseUrl + "nope", Sha256 = "00" };
        var ex = await Assert.ThrowsAsync<DownloadFailedException>(() => new Downloader(_http).DownloadAsync(f, _t.File("x"), null, default));
        Assert.Contains("404", ex.Message);
        Assert.Contains("nope", ex.Message);
    }

    [Fact]
    public async Task File_url_is_copied_and_verified()
    {
        var src = _t.File("src.bin"); File.WriteAllBytes(src, _data);
        var f = new ReleaseFile { Path = "a.bin", Url = new Uri(src).AbsoluteUri, Sha256 = _file.Sha256, Size = _data.Length };
        var dest = _t.File("copy.bin");
        await new Downloader(_http).DownloadAsync(f, dest, null, default);
        Assert.Equal(_file.Sha256, Hashing.Sha256File(dest));
    }

    private sealed class SyncProgress : IProgress<DownloadProgress>
    {
        private readonly Action<DownloadProgress> _a;
        public SyncProgress(Action<DownloadProgress> a) => _a = a;
        public void Report(DownloadProgress value) => _a(value);
    }
}

public class FeedClientTests : IDisposable
{
    private readonly TempDir _t = new();
    private readonly TestServer _server = new();
    private readonly HttpClient _http = new();
    public void Dispose() { _http.Dispose(); _server.Dispose(); _t.Dispose(); }

    private const string Json = "{ \"client\": { \"version\": \"0.2.0\", \"files\": [ { \"path\": \"a.dll\", \"url\": \"files/a.dll\", \"sha256\": \"ab\", \"size\": 1 } ] } }";

    [Fact]
    public async Task Http_feed_parses_and_resolves_relative_urls_against_the_feed()
    {
        var url = _server.Add("feed/manifest.json", System.Text.Encoding.UTF8.GetBytes(Json));
        var m = await new FeedClient(_http).GetAsync(url, default);
        Assert.Equal("0.2.0", m.Client.Version);
        Assert.Equal(_server.BaseUrl + "feed/files/a.dll", m.Client.Files[0].Url);
    }

    [Fact]
    public async Task Local_path_and_file_url_feeds_work()
    {
        var path = _t.File("manifest.json"); File.WriteAllText(path, Json);
        var viaPath = await new FeedClient(_http).GetAsync(path, default);
        var viaUrl = await new FeedClient(_http).GetAsync(new Uri(path).AbsoluteUri, default);
        Assert.Equal(new Uri(_t.File("files", "a.dll")).AbsoluteUri, viaPath.Client.Files[0].Url);
        Assert.Equal(viaPath.Client.Files[0].Url, viaUrl.Client.Files[0].Url);
    }

    [Fact]
    public async Task Unreachable_feed_throws_with_url_in_message()
    {
        var ex = await Assert.ThrowsAsync<FeedUnavailableException>(() => new FeedClient(_http).GetAsync(_server.BaseUrl + "missing.json", default));
        Assert.Contains("missing.json", ex.Message);
    }

    [Fact]
    public async Task Malformed_feed_throws_feed_unavailable()
    {
        var url = _server.Add("bad.json", "<html>"u8.ToArray());
        await Assert.ThrowsAsync<FeedUnavailableException>(() => new FeedClient(_http).GetAsync(url, default));
    }

    [Fact]
    public async Task Empty_feed_url_throws_feed_unavailable()
        => await Assert.ThrowsAsync<FeedUnavailableException>(() => new FeedClient(_http).GetAsync("  ", default));

    [Fact]
    public async Task File_path_escaping_the_install_dir_is_rejected()
    {
        var path = _t.File("manifest.json");
        File.WriteAllText(path, Json.Replace("\"a.dll\"", "\"../../evil.dll\""));
        var ex = await Assert.ThrowsAsync<FeedUnavailableException>(() => new FeedClient(_http).GetAsync(path, default));
        Assert.Contains("evil.dll", ex.Message);
    }
}

public class UpdateCheckerTests
{
    private static UpdateManifest M(string launcher, string client, string minBuild = "") => new()
    {
        Launcher = new ComponentRelease { Version = launcher, Changelog = "L notes" },
        Client = new ComponentRelease { Version = client, MinGameBuild = minBuild, Changelog = "C notes" },
    };

    [Fact]
    public void Newer_versions_are_flagged_by_semver_not_string_order()
    {
        var s = new UpdateChecker().Check(M("0.10.0", "0.10.0"), "0.9.0", "0.9.0", "100");
        Assert.True(s.LauncherUpdate); Assert.True(s.ClientUpdate);
    }

    [Fact]
    public void Same_or_older_feed_versions_are_not_updates()
    {
        var s = new UpdateChecker().Check(M("0.1.0", "0.0.9"), "0.1.0", "0.1.0", "100");
        Assert.False(s.LauncherUpdate); Assert.False(s.ClientUpdate);
    }

    [Fact]
    public void Missing_client_counts_as_update_available()
        => Assert.True(new UpdateChecker().Check(M("0.1.0", "0.1.0"), "0.1.0", null, "100").ClientUpdate);

    [Theory]
    [InlineData("", "100", true)]
    [InlineData("100", "100", true)]
    [InlineData("200", "100", false)]
    [InlineData("200", "", true)]
    public void Compatibility_follows_min_game_build(string min, string game, bool ok)
        => Assert.Equal(ok, new UpdateChecker().Check(M("0.1.0", "0.2.0", min), "0.1.0", "0.1.0", game).ClientCompatible);

    [Fact]
    public void Changelog_is_the_client_release_notes()
        => Assert.Equal("C notes", new UpdateChecker().Check(M("0.1.0", "0.2.0"), "0.1.0", "0.1.0", "1").Changelog);

    [Fact]
    public void Unparseable_installed_version_is_treated_as_needing_update()
        => Assert.True(new UpdateChecker().Check(M("0.1.0", "0.1.0"), "0.1.0", "garbage", "1").ClientUpdate);
}

public class HostileFeedTests : IDisposable
{
    private readonly TempDir _t = new();
    public void Dispose() => _t.Dispose();

    private sealed class TimesOut : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.", new TimeoutException());
    }

    [Theory]
    [InlineData("http://")]
    [InlineData("ftp://example.com/a.dll")]
    [InlineData("http://exa mple.com/a.dll")]
    public async Task A_file_url_that_cannot_be_used_makes_the_feed_unavailable_not_a_crash(string url)
    {
        var manifest = _t.File("manifest.json");
        File.WriteAllText(manifest, "{ \"client\": { \"version\": \"0.2.0\", \"files\": [ { \"path\": \"a.dll\", \"url\": \"" + url + "\", \"sha256\": \"ab\", \"size\": 1 } ] } }");
        using var http = new HttpClient();
        await Assert.ThrowsAsync<FeedUnavailableException>(() => new FeedClient(http).GetAsync(manifest, default));
    }

    [Fact]
    public async Task A_feed_that_times_out_is_unavailable_not_a_crash()
    {
        using var http = new HttpClient(new TimesOut());
        await Assert.ThrowsAsync<FeedUnavailableException>(() => new FeedClient(http).GetAsync("https://example.invalid/manifest.json", default));
    }

    [Fact]
    public async Task A_download_that_times_out_fails_as_a_download_not_a_crash()
    {
        using var http = new HttpClient(new TimesOut());
        var file = new Aether.Shared.Models.ReleaseFile { Path = "a.dll", Url = "https://example.invalid/a.dll", Sha256 = new string('a', 64), Size = 1 };
        await Assert.ThrowsAsync<DownloadFailedException>(() => new Downloader(http).DownloadAsync(file, _t.File("a.dll"), null, default));
    }

    [Fact]
    public async Task Cancelling_on_purpose_is_still_a_cancellation()
    {
        using var http = new HttpClient(new TimesOut());
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new FeedClient(http).GetAsync("https://example.invalid/manifest.json", cts.Token));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ \"autoUpdate\": \"maybe\" }")]
    public void Settings_of_the_wrong_shape_fall_back_to_defaults(string content)
    {
        var path = _t.File("launcher.json");
        File.WriteAllText(path, content);
        var settings = Aether.Launcher.Core.LauncherSettings.Load(path);
        Assert.NotNull(settings);
        Assert.True(settings.AutoUpdate);
    }
}
