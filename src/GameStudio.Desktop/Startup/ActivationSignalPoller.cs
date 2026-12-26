using GameStudio.Platform.Locks;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Consumes the single-instance wake-up signal on the primary instance:
/// a lightweight poll of the wake-up file that the second process writes
/// before it exits. When the file appears, the registered callback runs
/// on the UI thread through the dispatcher, so a second launch brings the
/// running window to the front (restoring it if minimized) instead of
/// doing nothing. Polling is deliberate: a file-existence check every
/// 750&nbsp;ms is cheap on every OS, and watcher APIs have edge cases
/// (missed events, permission errors) that would silently break the
/// feature.
/// </summary>
public sealed class ActivationSignalPoller : IDisposable
{
    private readonly Func<bool> _consumeSignal;
    private readonly Action _signalRaised;
    private readonly Action<Action> _postToUi;
    private readonly TimeSpan _interval;
    private readonly Timer _timer;
    private bool _disposed;

    /// <summary>
    /// Initializes the poller.
    /// </summary>
    /// <param name="consumeSignal">Returns true when a wake-up signal was consumed (for example <see cref="SingleInstanceGuard.ConsumeActivationSignal"/>).</param>
    /// <param name="signalRaised">Runs when a signal arrives; invoked on the UI thread through <paramref name="postToUi"/>.</param>
    /// <param name="postToUi">Posts an action to the UI thread; defaults to the Avalonia dispatcher.</param>
    /// <param name="interval">The polling interval; defaults to 750 ms.</param>
    public ActivationSignalPoller(
        Func<bool> consumeSignal,
        Action signalRaised,
        Action<Action>? postToUi = null,
        TimeSpan? interval = null)
    {
        _consumeSignal = consumeSignal ?? throw new ArgumentNullException(nameof(consumeSignal));
        _signalRaised = signalRaised ?? throw new ArgumentNullException(nameof(signalRaised));
        _postToUi = postToUi ?? PostToAvaloniaDispatcher;
        _interval = interval ?? TimeSpan.FromMilliseconds(750);
        _timer = new Timer(_ => Poll(), null, _interval, _interval);
    }

    /// <summary>
    /// Starts polling the wake-up file of the given lock directory.
    /// </summary>
    /// <param name="lockDirectory">The directory the single-instance guard uses.</param>
    /// <param name="signalRaised">Runs when a second instance signals; invoked on the UI thread.</param>
    /// <param name="postToUi">Posts an action to the UI thread; defaults to the Avalonia dispatcher.</param>
    /// <returns>The running poller, or null when no directory is given (developer runs without the guard).</returns>
    public static ActivationSignalPoller? Start(
        string? lockDirectory,
        Action signalRaised,
        Action<Action>? postToUi = null)
    {
        return lockDirectory is null
            ? null
            : new ActivationSignalPoller(
                () => SingleInstanceGuard.ConsumeActivationSignal(lockDirectory),
                signalRaised,
                postToUi);
    }

    private void Poll()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (_consumeSignal())
            {
                _postToUi(_signalRaised);
            }
        }
        catch (ObjectDisposedException)
        {
            // A shutdown race between the timer and Dispose; nothing to do.
        }
        catch (IOException)
        {
            // The file vanished between the existence check and the
            // delete; the next tick retries.
        }
    }

    private static void PostToAvaloniaDispatcher(Action action)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(action);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Dispose();
    }
}
