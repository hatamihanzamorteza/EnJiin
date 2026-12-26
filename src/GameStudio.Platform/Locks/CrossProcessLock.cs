namespace GameStudio.Platform.Locks;

/// <summary>
/// A cross-process, cross-platform lock built on an exclusively opened
/// file. Used to serialize component installs and database migrations
/// between multiple EnJiin processes on the same machine. Releasing the
/// lock closes the file handle; a crashed owner therefore releases its
/// lock as soon as the OS reaps its handles, so a stale lock never blocks
/// forever.
/// </summary>
public sealed class CrossProcessLock : IDisposable
{
    private FileStream? _stream;

    private CrossProcessLock(FileStream stream)
    {
        _stream = stream;
    }

    /// <summary>
    /// Attempts to acquire the lock. The lock file lives in the given
    /// directory, which is created when missing.
    /// </summary>
    /// <param name="directory">The directory that holds the lock file.</param>
    /// <param name="name">A file-system-safe lock name.</param>
    /// <returns>The acquired lock, or null when another process holds it.</returns>
    /// <exception cref="IOException">The lock file could not be created or opened.</exception>
    public static CrossProcessLock? TryAcquire(string directory, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{name}.lock");

        try
        {
            var stream = new FileStream(
                path,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
            return new CrossProcessLock(stream);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _stream?.Dispose();
        _stream = null;
    }
}
