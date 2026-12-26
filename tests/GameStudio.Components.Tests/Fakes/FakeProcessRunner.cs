using GameStudio.Platform.Processes;

namespace GameStudio.Components.Tests.Fakes;

/// <summary>
/// A process runner that answers from a script instead of executing
/// anything, for detection tests.
/// </summary>
public sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Dictionary<string, Func<IReadOnlyList<string>, ProcessResult>> _handlers = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _runs = [];

    /// <summary>Registers what a given executable answers.</summary>
    /// <param name="executable">The executable path.</param>
    /// <param name="handler">Produces the result for its arguments.</param>
    public void On(string executable, Func<IReadOnlyList<string>, ProcessResult> handler)
    {
        _handlers[executable] = handler;
    }

    /// <summary>Gets every executable run so far, in order.</summary>
    public IReadOnlyList<string> Runs => _runs;

    /// <inheritdoc />
    public Task<ProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        _runs.Add(executablePath);

        if (_handlers.TryGetValue(executablePath, out var handler))
        {
            return Task.FromResult(handler(arguments));
        }

        return Task.FromResult(new ProcessResult(127, string.Empty, "not found", TimedOut: false));
    }
}

/// <summary>
/// A transport that answers from a URL-keyed script; used for resolver
/// and failure-path tests that do not need a real socket.
/// </summary>
public sealed class ScriptedTransport : GameStudio.Components.Acquisition.IDownloadTransport
{
    private readonly Dictionary<string, Func<long, GameStudio.Components.Acquisition.TransportStream?>> _handlers
        = new(StringComparer.Ordinal);

    /// <summary>Counts the open attempts per URL.</summary>
    public List<string> OpenedUrls { get; } = [];

    /// <summary>Registers the handler for a URL.</summary>
    /// <param name="url">The URL key.</param>
    /// <param name="handler">Given the requested offset, returns the stream or null to fail.</param>
    public void On(string url, Func<long, GameStudio.Components.Acquisition.TransportStream?> handler)
    {
        _handlers[url] = handler;
    }

    /// <inheritdoc />
    public Task<GameStudio.Components.Acquisition.TransportStream?> TryOpenAsync(
        string url,
        long offset,
        CancellationToken cancellationToken)
    {
        OpenedUrls.Add(url);

        if (_handlers.TryGetValue(url, out var handler))
        {
            return Task.FromResult(handler(offset));
        }

        return Task.FromResult<GameStudio.Components.Acquisition.TransportStream?>(null);
    }
}
