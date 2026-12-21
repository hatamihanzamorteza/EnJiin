using System.Net;
using System.Text;

namespace GameStudio.Components.Tests.Fakes;

/// <summary>
/// A real HTTP server on 127.0.0.1 for download tests: honours range
/// requests, can fail the first N requests per path with a status or an
/// aborted connection, and can flip one byte so the SHA-256 does not
/// match. Each instance serves one document.
/// </summary>
public sealed class LocalHttpServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly byte[] _document;
    private readonly string _path;

    private int _failuresRemaining;

    private Task? _loop;
    private readonly CancellationTokenSource _loopCancellation = new();

    /// <summary>
    /// Starts the server and waits until it accepts connections.
    /// </summary>
    /// <param name="document">The bytes served for the document path.</param>
    /// <param name="path">The request path; defaults to <c>/artefact</c>.</param>
    public LocalHttpServer(byte[] document, string path = "/artefact")
    {
        _document = document;
        _path = path;
        var port = GetFreePort();
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        BaseUrl = $"http://127.0.0.1:{port}";
        DocumentUrl = BaseUrl + path;
        _loop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>Gets the base URL of the server.</summary>
    public string BaseUrl { get; }

    /// <summary>Gets the full document URL.</summary>
    public string DocumentUrl { get; }

    /// <summary>Counts how many range requests were served.</summary>
    public int RangeRequestsServed { get; private set; }

    /// <summary>Counts all served requests.</summary>
    public int RequestsServed { get; private set; }

    /// <summary>
    /// Returns a copy of the served document, so tests can compute the
    /// catalogue hash from the same bytes.
    /// </summary>
    /// <returns>A copy of the document bytes.</returns>
    public byte[] ServedDocument()
    {
        return (byte[])_document.Clone();
    }

    /// <summary>
    /// Makes the next <paramref name="count"/> requests to the document
    /// path fail by aborting the connection.
    /// </summary>
    /// <param name="count">How many requests fail.</param>
    public void FailNextRequests(int count)
    {
        _failuresRemaining = count;
    }

    /// <summary>
    /// Returns the bytes with one byte modified, producing a hash
    /// mismatch.
    /// </summary>
    /// <returns>A corrupted copy of the document.</returns>
    public byte[] CorruptedDocument()
    {
        var copy = (byte[])_document.Clone();
        copy[copy.Length / 2] ^= 0xFF;
        return copy;
    }

    /// <summary>Serves different content than the document path.</summary>
    /// <param name="path">The additional path to register.</param>
    /// <param name="content">The content served there.</param>
    public void RegisterContent(string path, byte[] content)
    {
        _extraContent[path] = content;
    }

    private readonly Dictionary<string, byte[]> _extraContent = new(StringComparer.Ordinal);

    private async Task AcceptLoopAsync()
    {
        while (!_loopCancellation.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is ObjectDisposedException or HttpListenerException)
            {
                return;
            }

            _ = Task.Run(() => Serve(context));
        }
    }

    private void Serve(HttpListenerContext context)
    {
        try
        {
            var path = context.Request.Url!.AbsolutePath;
            if (path != _path && !_extraContent.ContainsKey(path))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }

            RequestsServed++;

            if (_failuresRemaining > 0)
            {
                _failuresRemaining--;
                context.Response.Abort();
                return;
            }

            // Registered content wins over the constructor document, so a
            // test can swap what a URL serves mid-flight.
            var document = _extraContent.TryGetValue(path, out var extra) ? extra : _document;

            var rangeHeader = context.Request.Headers["Range"];
            long start = 0;
            if (!string.IsNullOrEmpty(rangeHeader)
                && rangeHeader.StartsWith("bytes=", StringComparison.Ordinal))
            {
                var startText = rangeHeader["bytes=".Length..].Split('-')[0];
                start = long.Parse(startText.Trim());
                RangeRequestsServed++;
            }

            context.Response.StatusCode = start > 0 ? 206 : 200;
            context.Response.ContentType = "application/octet-stream";
            context.Response.ContentLength64 = document.Length - start;
            context.Response.Headers["Accept-Ranges"] = "bytes";
            context.Response.OutputStream.Write(document, (int)start, document.Length - (int)start);
            context.Response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException)
        {
            // A client disconnecting mid-transfer is a normal test event.
        }
    }

    private static int GetFreePort()
    {
        using var socket = new System.Net.Sockets.Socket(
            System.Net.Sockets.AddressFamily.InterNetwork,
            System.Net.Sockets.SocketType.Stream,
            System.Net.Sockets.ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _loopCancellation.Cancel();
        _listener.Close();
        _loopCancellation.Dispose();
    }
}
