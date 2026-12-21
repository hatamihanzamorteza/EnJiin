using System.Net;
using System.Net.Http.Headers;

namespace GameStudio.Components.Acquisition;

/// <summary>
/// The production transport over HTTP and HTTPS. Honours range requests
/// for resume, follows redirects within the same schemes, and uses the
/// machine policy proxy when one is configured. Connection-level
/// failures return null so the acquirer can retry and fail over; HTTP
/// error statuses are returned as streams that fail the first read,
/// which lands in the same retry path.
/// </summary>
public sealed class HttpDownloadTransport : IDownloadTransport, IDisposable
{
    private readonly HttpClient _client;

    /// <summary>
    /// Initializes the transport, optionally routed through a proxy.
    /// </summary>
    /// <param name="proxyUrl">The proxy URL from the machine policy, or null to use the system default.</param>
    public HttpDownloadTransport(string? proxyUrl = null)
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        };

        if (!string.IsNullOrWhiteSpace(proxyUrl) && Uri.TryCreate(proxyUrl, UriKind.Absolute, out var proxy))
        {
            handler.Proxy = new WebProxy(proxy);
        }

        // The overall timeout is infinite on purpose: large downloads are
        // bounded by the acquirer's stall watchdog and the startup
        // cancellation token, not by a fixed request budget.
        _client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("EnJiin-ComponentAcquirer/1");
    }

    /// <inheritdoc />
    public async Task<TransportStream?> TryOpenAsync(string url, long offset, CancellationToken cancellationToken)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (offset > 0)
            {
                request.Headers.Range = new RangeHeaderValue(offset, null);
            }

            var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.PartialContent)
            {
                response.Dispose();
                return null;
            }

            var resumed = response.StatusCode == HttpStatusCode.PartialContent;
            var length = response.Content.Headers.ContentLength;
            if (length is null && !resumed)
            {
                // A 200 without a length cannot be verified against the
                // catalog size; treat it as a failed source so a mirror
                // with correct headers gets used.
                response.Dispose();
                return null;
            }

            var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return new TransportStream(stream, length ?? 0, resumed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
    }
}
