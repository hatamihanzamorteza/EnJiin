using System.Text;

namespace GameStudio.Platform.Locks;

/// <summary>
/// Guards that only one EnJiin process runs at a time for a given user.
/// On Windows this is a named mutex, which the OS releases reliably even
/// after a crash; elsewhere it is an exclusively held lock file. When the
/// guard reports that another instance is running, the new process writes
/// a wake-up file (all OSes) so the existing instance can bring its window
/// to the front, and exits.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private const string MutexName = @"Local\EnJiin.SingleInstance";

    private readonly Mutex? _mutex;
    private readonly CrossProcessLock? _lock;
    private bool _disposed;

    /// <summary>
    /// Initializes a guard and tries to take ownership of the single
    /// instance slot.
    /// </summary>
    /// <param name="lockDirectory">The directory for the fallback lock file on non-Windows systems.</param>
    private SingleInstanceGuard(Mutex? mutex, CrossProcessLock? fileLock)
    {
        _mutex = mutex;
        _lock = fileLock;
    }

    /// <summary>Gets a value indicating whether this process owns the single instance slot.</summary>
    public bool IsPrimary { get; private set; }

    /// <summary>
    /// Attempts to become the single running instance.
    /// </summary>
    /// <param name="lockDirectory">Where the fallback lock file is stored.</param>
    /// <returns>A guard whose <see cref="IsPrimary"/> tells whether ownership was taken.</returns>
    public static SingleInstanceGuard TryAcquire(string lockDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lockDirectory);

        if (OperatingSystem.IsWindows())
        {
            var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
            if (!createdNew)
            {
                // Another instance exists; do not keep the handle.
                var guard = new SingleInstanceGuard(mutex, null)
                {
                    IsPrimary = false,
                };
                return guard;
            }

            return new SingleInstanceGuard(mutex, null) { IsPrimary = true };
        }

        var fileLock = CrossProcessLock.TryAcquire(lockDirectory, "single-instance");
        return new SingleInstanceGuard(null, fileLock)
        {
            IsPrimary = fileLock is not null,
        };
    }

    /// <summary>
    /// Signals the running instance to show its window. The wake-up file
    /// works on every OS: the mutex decides ownership on Windows, but the
    /// file is the cross-platform way for the second process to ask the
    /// first one to come to the front. The primary instance polls and
    /// consumes the file.
    /// </summary>
    /// <param name="lockDirectory">Where the wake-up file is written.</param>
    public void SignalExistingInstance(string lockDirectory)
    {
        try
        {
            Directory.CreateDirectory(lockDirectory);
            File.WriteAllText(
                Path.Combine(lockDirectory, "show-window"),
                DateTimeOffset.UtcNow.ToString("O"),
                new UTF8Encoding(false));
        }
        catch (IOException)
        {
            // Signalling is best-effort; the primary instance polls.
        }
    }

    /// <summary>
    /// Checks and clears the wake-up file written by
    /// <see cref="SignalExistingInstance"/>.
    /// </summary>
    /// <param name="lockDirectory">Where the wake-up file is stored.</param>
    /// <returns>True when another instance asked to be shown.</returns>
    public static bool ConsumeActivationSignal(string lockDirectory)
    {
        try
        {
            var path = Path.Combine(lockDirectory, "show-window");
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (IsPrimary && _mutex is not null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not owned by this thread; nothing to release.
            }
        }

        _mutex?.Dispose();
        _lock?.Dispose();
        _disposed = true;
    }
}
