using Aether.Shared;
using Aether.Shared.Models;
using Newtonsoft.Json;

namespace Aether.Launcher.Core.Updates;

/// <summary>The update feed could not be read or is not a valid manifest.</summary>
public sealed class FeedUnavailableException : Exception
{
    public FeedUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Fetches the update manifest from an http(s) URL, a file:// URL or a plain local path.</summary>
public sealed class FeedClient
{
    private readonly HttpClient _http;
    public FeedClient(HttpClient http) => _http = http;

    public async Task<UpdateManifest> GetAsync(string feedUrl, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(feedUrl))
            throw new FeedUnavailableException("No update feed is configured. Set one in Settings.");

        var uri = ToUri(feedUrl.Trim());
        string json;
        try
        {
            if (uri.IsFile) json = await File.ReadAllTextAsync(uri.LocalPath, ct).ConfigureAwait(false);
            else
            {
                using var response = await _http.GetAsync(uri, ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new FeedUnavailableException($"Update feed {uri} returned HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");
                json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new FeedUnavailableException($"Could not reach the update feed {uri}: {ex.Message}", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // HttpClient reports its own timeout as a cancellation nobody asked for.
            throw new FeedUnavailableException($"The update feed {uri} did not answer in time.", ex);
        }

        UpdateManifest manifest;
        try { manifest = AetherJson.Deserialize<UpdateManifest>(json); }
        catch (JsonException ex)
        {
            throw new FeedUnavailableException($"The update feed {uri} is not a valid manifest: {ex.Message}", ex);
        }

        manifest.Launcher ??= new ComponentRelease();
        manifest.Client ??= new ComponentRelease();
        foreach (var release in new[] { manifest.Launcher, manifest.Client })
        {
            release.Files ??= new List<ReleaseFile>();
            foreach (var file in release.Files)
            {
                if (!IsSafeRelativePath(file.Path))
                    throw new FeedUnavailableException($"The update feed {uri} lists an unsafe file path '{file.Path}'. Refusing to use it.");
                file.Url = ResolveFileUrl(uri, file).AbsoluteUri;
            }
        }
        return manifest;
    }

    /// <summary>
    /// Turns a file's URL into an absolute one, relative to the feed. Only http(s) and local
    /// files are accepted, and a feed fetched over the network may not point at local or
    /// network-share files: that would make the launcher copy whatever path a remote server names.
    /// </summary>
    private static Uri ResolveFileUrl(Uri feed, ReleaseFile file)
    {
        Uri resolved;
        try
        {
            resolved = Uri.TryCreate(file.Url, UriKind.Absolute, out var absolute) && !string.IsNullOrEmpty(absolute.Scheme) && file.Url.Contains("://", StringComparison.Ordinal)
                ? absolute
                : new Uri(feed, file.Url);
        }
        catch (UriFormatException ex)
        {
            throw new FeedUnavailableException($"The update feed {feed} lists an unusable download address '{file.Url}' for {file.Path}.", ex);
        }
        var web = resolved.Scheme == Uri.UriSchemeHttp || resolved.Scheme == Uri.UriSchemeHttps;
        if (web && string.IsNullOrEmpty(resolved.Host))
            throw new FeedUnavailableException($"The update feed {feed} lists an unusable download address '{file.Url}' for {file.Path}.");
        if (!web && !resolved.IsFile)
            throw new FeedUnavailableException($"The update feed {feed} lists '{file.Url}' for {file.Path}; only http, https and local files are supported.");
        if (resolved.IsFile && !feed.IsFile)
            throw new FeedUnavailableException($"The update feed {feed} points {file.Path} at a file on this computer or network ('{file.Url}'). Refusing to use it.");
        return resolved;
    }

    private static Uri ToUri(string feed)
    {
        if (feed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            feed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            feed.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(feed, UriKind.Absolute, out var parsed)) return parsed;
            throw new FeedUnavailableException($"'{feed}' is not a valid feed URL.");
        }
        return new Uri(Path.GetFullPath(feed));
    }

    /// <summary>A manifest path must stay inside the install directory: relative, no drive, no "..".</summary>
    public static bool IsSafeRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (path.StartsWith('/') || path.StartsWith('\\') || path.Contains(':')) return false;
        return path.Split('/', '\\').All(part => part.Length > 0 && part != "..");
    }
}
