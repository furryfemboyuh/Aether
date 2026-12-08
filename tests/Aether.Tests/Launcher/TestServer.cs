using System.Net;
using System.Net.Sockets;

namespace Aether.Tests.Launcher;

/// <summary>A tiny local HTTP file server with switchable misbehaviour.</summary>
public sealed class TestServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Dictionary<string, byte[]> _files = new();
    public readonly List<string?> RangeHeaders = new();
    public string BaseUrl { get; }
    /// <summary>Abort the connection after this many body bytes, once.</summary>
    public int? DropAfterBytesOnce;
    public bool IgnoreRange;
    public int Requests;

    public TestServer()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        BaseUrl = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(BaseUrl);
        _listener.Start();
        _ = Task.Run(Loop);
    }

    public string Add(string name, byte[] content) { _files["/" + name] = content; return BaseUrl + name; }

    private async Task Loop()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            try { Handle(ctx); }
            catch (Exception e) when (e is HttpListenerException or IOException) { /* client went away mid-response, expected in drop tests */ }
        }
    }

    private void Handle(HttpListenerContext ctx)
    {
        Interlocked.Increment(ref Requests);
        var range = ctx.Request.Headers["Range"];
        lock (RangeHeaders) RangeHeaders.Add(range);
        if (!_files.TryGetValue(ctx.Request.Url!.AbsolutePath, out var data)) { ctx.Response.StatusCode = 404; ctx.Response.Close(); return; }

        var start = 0;
        if (range != null && !IgnoreRange)
        {
            start = int.Parse(range.Replace("bytes=", "").TrimEnd('-'));
            if (start >= data.Length) { ctx.Response.StatusCode = 416; ctx.Response.Close(); return; }
            ctx.Response.StatusCode = 206;
            ctx.Response.Headers["Content-Range"] = $"bytes {start}-{data.Length - 1}/{data.Length}";
        }
        var length = data.Length - start;
        ctx.Response.ContentLength64 = length;
        if (DropAfterBytesOnce is int drop && drop < length)
        {
            DropAfterBytesOnce = null;
            ctx.Response.OutputStream.Write(data, start, drop);
            ctx.Response.OutputStream.Flush();
            ctx.Response.Abort();
            return;
        }
        ctx.Response.OutputStream.Write(data, start, length);
        ctx.Response.Close();
    }

    public void Dispose() { _listener.Stop(); _listener.Close(); }
}
