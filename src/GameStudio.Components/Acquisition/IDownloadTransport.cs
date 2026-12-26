namespace GameStudio.Components.Acquisition;

/// <summary>
/// One successfully opened download stream from a transport.
/// </summary>
/// <param name="Stream">The response body, positioned at the requested offset.</param>
/// <param name="TotalBytes">The total size of the download: the whole artefact when opened from zero, the remaining bytes when resumed.</param>
/// <param name="Resumed">True when the server honoured the range request; false when the body starts from byte zero.</param>
public sealed record TransportStream(Stream Stream, long TotalBytes, bool Resumed) : IDisposable
{
    /// <inheritdoc />
    public void Dispose()
    {
        Stream.Dispose();
    }
}

/// <summary>
/// Opens download streams. The abstraction exists so the acquisition
/// pipeline can be tested against an in-memory or local-file transport
/// without network access: resumable range requests, mirror failover and
/// retries are all logic around this interface.
/// </summary>
public interface IDownloadTransport
{
    /// <summary>
    /// Tries to open a download, optionally resuming from a byte offset.
    /// </summary>
    /// <param name="url">The URL to download from.</param>
    /// <param name="offset">The byte offset to resume from; zero starts from the beginning.</param>
    /// <param name="cancellationToken">Cancels the connection attempt.</param>
    /// <returns>The open stream, or null when the transport failed to connect (the caller retries or fails over).</returns>
    Task<TransportStream?> TryOpenAsync(string url, long offset, CancellationToken cancellationToken);
}
