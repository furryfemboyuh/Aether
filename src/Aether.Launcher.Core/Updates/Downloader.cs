using System.Net;
using System.Net.Http.Headers;
using Aether.Shared;
using Aether.Shared.Models;

namespace Aether.Launcher.Core.Updates;

public readonly record struct DownloadProgress(long Received, long Total);

/// <summary>The transfer failed (network, HTTP status, disk). A partial .part file is kept for resuming.</summary>
public sealed class DownloadFailedException : Exception
{
    public DownloadFailedException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>The downloaded bytes do not match the manifest's SHA-256. Nothing is left on disk.</summary>
public sealed class HashMismatchException : Exception
{
    public HashMismatchException(string message) : base(message) { }
}

/// <summary>
/// Downloads one release file with resume and verification. Bytes go to "dest.part";
/// only a file whose SHA-256 matches is moved to "dest".
/// </summary>
public sealed class Downloader
{
    private readonly HttpClient _http;
    public Downloader(HttpClient http) => _http = http;

    public async Task DownloadAsync(ReleaseFile file, string destPath, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var expected = file.Sha256.Trim().ToLowerInvariant();
        if (File.Exists(destPath) && Hashing.Sha256File(destPath) == expected)
        {
            progress?.Report(new DownloadProgress(file.Size, file.Size));
            return;
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(destPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var part = destPath + ".part";

        var resumed = await FetchAsync(file, part, allowResume: true, progress, ct).ConfigureAwait(false);
        if (Hashing.Sha256File(part) != expected && resumed)
        {
            // The earlier partial data was bad (or the file changed upstream). Start over once.
            File.Delete(part);
            await FetchAsync(file, part, allowResume: false, progress, ct).ConfigureAwait(false);
        }

        var actual = Hashing.Sha256File(part);
        if (actual != expected)
        {
            File.Delete(part);
            throw new HashMismatchException($"'{file.Path}' from {file.Url} failed verification: expected SHA-256 {expected}, got {actual}.");
        }

        if (File.Exists(destPath)) File.Delete(destPath);
        File.Move(part, destPath);
    }

    /// <returns>True if existing partial data was kept and appended to.</returns>
    private async Task<bool> FetchAsync(ReleaseFile file, string part, bool allowResume, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var uri))
            throw new DownloadFailedException($"'{file.Path}' has an invalid download URL: '{file.Url}'.");

        if (uri.IsFile)
        {
            try { File.Copy(uri.LocalPath, part, overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new DownloadFailedException($"Could not copy {uri.LocalPath}: {ex.Message}", ex);
            }
            var size = new FileInfo(part).Length;
            progress?.Report(new DownloadProgress(size, size));
            return false;
        }

        long existing = 0;
        if (File.Exists(part))
        {
            existing = new FileInfo(part).Length;
            var unusable = !allowResume || existing == 0 || (file.Size > 0 && existing >= file.Size);
            if (unusable) { File.Delete(part); existing = 0; }
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && existing > 0)
            {
                File.Delete(part);
                return await FetchAsync(file, part, allowResume: false, progress, ct).ConfigureAwait(false);
            }
            if (!response.IsSuccessStatusCode)
                throw new DownloadFailedException($"Download of {uri} failed: HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");

            var appending = existing > 0 && response.StatusCode == HttpStatusCode.PartialContent;
            if (!appending) existing = 0;
            var total = file.Size > 0 ? file.Size : existing + (response.Content.Headers.ContentLength ?? 0);

            await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var target = new FileStream(part, appending ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);
            var buffer = new byte[81920];
            var received = existing;
            int read;
            while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                received += read;
                progress?.Report(new DownloadProgress(received, total));
            }
            return appending;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new DownloadFailedException($"Download of {uri} was interrupted: {ex.Message}. It will resume next time.", ex);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new DownloadFailedException($"Download of {uri} timed out. It will resume next time.", ex);
        }
    }
}
