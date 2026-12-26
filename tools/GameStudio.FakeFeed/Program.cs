using System.Net;

namespace GameStudio.FakeFeed;

/// <summary>
/// Serves a directory tree over HTTP as a development feed - the
/// equivalent of a static release host. Usage:
///
///   dotnet run --project tools/GameStudio.FakeFeed -- --root feed --port 8756
///
/// The directory mirrors what a real release publishes:
/// <c>releases.{channel}.json</c>, the Velopack packages, the installers,
/// <c>component-catalog.json</c> and its <c>.sig</c>, and the component
/// archives the catalog points at. GET supports Range requests, so
/// resumable downloads, mirror failover and hash verification behave
/// exactly as against a production host. The process exits on SIGINT
/// (Ctrl+C) or the --duration timeout.
/// </summary>
public static class Program
{
    /// <summary>The tool entry point.</summary>
    /// <param name="args">--root &lt;dir&gt; --port &lt;n&gt; [--duration &lt;minutes&gt;].</param>
    /// <returns>0 on clean exit, 1 on a configuration error.</returns>
    public static async Task<int> Main(string[] args)
    {
        string? root = null;
        var port = 8756;
        TimeSpan? duration = null;

        for (var i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "--root":
                    root = args[i + 1];
                    break;
                case "--port":
                    if (!int.TryParse(args[i + 1], out port) || port <= 0 || port > 65535)
                    {
                        Console.Error.WriteLine($"Invalid port '{args[i + 1]}'.");
                        return 1;
                    }

                    break;
                case "--duration":
                    if (!double.TryParse(args[i + 1], out var minutes) || minutes <= 0)
                    {
                        Console.Error.WriteLine($"Invalid duration '{args[i + 1]}' (minutes).");
                        return 1;
                    }

                    duration = TimeSpan.FromMinutes(minutes);
                    break;
                default:
                    continue;
            }
        }

        if (string.IsNullOrWhiteSpace(root))
        {
            Console.Error.WriteLine("Usage: GameStudio.FakeFeed --root <directory> [--port 8756] [--duration <minutes>]");
            return 1;
        }

        root = Path.GetFullPath(root);
        if (!Directory.Exists(root))
        {
            Console.Error.WriteLine($"Root directory not found: {root}");
            return 1;
        }

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        if (duration is { } limit)
        {
            cancellation.CancelAfter(limit);
        }

        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        Console.WriteLine($"FakeFeed serving {root} on http://127.0.0.1:{port}/");
        Console.WriteLine("Press Ctrl+C to stop.");

        var served = 0L;
        while (!cancellation.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                break;
            }

            Serve(root, context);
            served++;
        }

        Console.WriteLine($"FakeFeed stopped after serving {served} request(s).");
        return 0;
    }

    private static void Serve(string root, HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            // Only the plain feed shapes are served: no path separators
            // other than '/', no traversal.
            var relative = Uri.UnescapeDataString(request.Url!.AbsolutePath).TrimStart('/');
            if (relative.Length == 0 || relative.Split('/').Any(segment => segment is ".." or "."))
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                Log(context, 400, 0);
                response.Close();
                return;
            }

            var path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(path))
            {
                response.StatusCode = (int)HttpStatusCode.NotFound;
                response.ContentLength64 = 9;
                Log(context, 404, 9);
                if (!string.Equals(request.HttpMethod, "HEAD", StringComparison.OrdinalIgnoreCase))
                {
                    response.OutputStream.Write("not found"u8);
                }
                return;
            }

            response.ContentType = ContentTypeFor(path);
            response.Headers["Accept-Ranges"] = "bytes";

            var total = new FileInfo(path).Length;
            var rangeHeader = request.Headers[RangeHeaderName];
            long from = 0, to = total - 1;
            var isRange = false;
            var dash = rangeHeader?.IndexOf('-') ?? -1;
            if (!string.IsNullOrEmpty(rangeHeader)
                && rangeHeader.StartsWith("bytes=", StringComparison.Ordinal)
                && dash > 6)
            {
                var startText = rangeHeader[6..dash];
                var endText = rangeHeader[(dash + 1)..];
                if (long.TryParse(startText, out from) && from >= 0 && from < total
                    && (endText.Length == 0 || (long.TryParse(endText, out to) && to >= from && to < total)))
                {
                    if (endText.Length == 0)
                    {
                        to = total - 1;
                    }

                    isRange = true;
                }
            }

            var isHead = string.Equals(request.HttpMethod, "HEAD", StringComparison.OrdinalIgnoreCase);
            if (isRange)
            {
                response.StatusCode = (int)HttpStatusCode.PartialContent;
                response.AddHeader("Content-Range", $"bytes {from}-{to}/{total}");
                response.ContentLength64 = to - from + 1;
                Log(context, 206, to - from + 1);
                if (!isHead)
                {
                    CopyRange(path, response, from, to);
                }
            }
            else
            {
                response.StatusCode = (int)HttpStatusCode.OK;
                response.ContentLength64 = total;
                Log(context, 200, total);
                if (!isHead)
                {
                    using var file = File.OpenRead(path);
                    file.CopyTo(response.OutputStream);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or HttpListenerException)
        {
            // The client went away; nothing else to do.
        }
        finally
        {
            try
            {
                response.Close();
            }
            catch (Exception ex) when (ex is IOException or HttpListenerException or ObjectDisposedException)
            {
                // Already closed.
            }
        }
    }

    /// <summary>
    /// One line per request, so scripted runs can assert which files
    /// were served (for example: no component archive during an app
    /// update). Written to stdout, flush forced line by line.
    /// </summary>
    /// <param name="context">The request context.</param>
    /// <param name="status">The response status being sent.</param>
    /// <param name="bytes">The response length in bytes.</param>
    private static void Log(HttpListenerContext context, int status, long bytes)
    {
        Console.Out.WriteLine($"{context.Request.HttpMethod} {context.Request.Url!.AbsolutePath} {status} {bytes}");
        Console.Out.Flush();
    }

    private static void CopyRange(string path, HttpListenerResponse response, long from, long to)
    {
        using var file = File.OpenRead(path);
        file.Seek(from, SeekOrigin.Begin);
        var remaining = to - from + 1;
        var buffer = new byte[64 * 1024];
        while (remaining > 0)
        {
            var read = file.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read == 0)
            {
                break;
            }

            response.OutputStream.Write(buffer, 0, read);
            remaining -= read;
        }
    }

    private static string ContentTypeFor(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".sig" => "application/octet-stream",
            ".nupkg" or ".zip" or ".gz" or ".tgz" => "application/octet-stream",
            ".md" => "text/markdown; charset=utf-8",
            _ => "application/octet-stream",
        };

    private const string RangeHeaderName = "Range";
}
