namespace GameStudio.Platform.IO;

/// <summary>
/// A size-rolled plain-text log file with retention. Appends are buffered
/// and flushed per write so a crash loses at most one line. The format is
/// one line per entry: timestamp, level, message. This class is the
/// lowest-level log sink; the desktop host bridges
/// <c>Microsoft.Extensions.Logging</c> onto it.
/// </summary>
public sealed class RollingFileLog : IDisposable
{
    private readonly string _directory;
    private readonly string _fileName;
    private readonly long _maximumBytesPerFile;
    private readonly int _retainedFileCount;
    private readonly object _sync = new();
    private StreamWriter? _writer;
    private long _currentBytes;

    /// <summary>
    /// Initializes the log.
    /// </summary>
    /// <param name="directory">The directory that receives the log files.</param>
    /// <param name="fileName">The base file name, for example <c>enjiin.log</c>.</param>
    /// <param name="maximumBytesPerFile">Bytes before rolling to a new file; default 5 MB.</param>
    /// <param name="retainedFileCount">How many rolled files to keep; default 5.</param>
    /// <exception cref="DirectoryNotFoundException">The directory could not be created.</exception>
    public RollingFileLog(
        string directory,
        string fileName = "enjiin.log",
        long maximumBytesPerFile = 5 * 1024 * 1024,
        int retainedFileCount = 5)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytesPerFile);
        ArgumentOutOfRangeException.ThrowIfLessThan(retainedFileCount, 1);

        _directory = directory;
        _fileName = fileName;
        _maximumBytesPerFile = maximumBytesPerFile;
        _retainedFileCount = retainedFileCount;

        Directory.CreateDirectory(directory);
    }

    /// <summary>Gets the path of the file currently being written.</summary>
    public string CurrentFilePath => Path.Combine(_directory, _fileName);

    /// <summary>
    /// Appends one entry with the UTC timestamp and a level.
    /// </summary>
    /// <param name="level">The level name, for example <c>INFO</c> or <c>ERROR</c>.</param>
    /// <param name="message">The message text; newlines are folded into the entry.</param>
    public void Write(string level, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(level);
        ArgumentNullException.ThrowIfNull(message);

        var line = FormattableString.Invariant(
            $"{DateTimeOffset.UtcNow:yyyy-MM-dd'T'HH:mm:ss.fff'Z'} {level,-5} {message.ReplaceLineEndings(" | ")}\n");

        lock (_sync)
        {
            EnsureWriter();
            if (_writer is null)
            {
                return;
            }

            _writer.Write(line);
            _writer.Flush();
            _currentBytes += line.Length;

            if (_currentBytes >= _maximumBytesPerFile)
            {
                Roll();
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_sync)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }

    private void EnsureWriter()
    {
        if (_writer is not null)
        {
            return;
        }

        var stream = new FileStream(CurrentFilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
        _currentBytes = stream.Length;
        _writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
    }

    private void Roll()
    {
        _writer?.Dispose();
        _writer = null;

        for (var i = _retainedFileCount - 1; i >= 1; i--)
        {
            var source = Path.Combine(_directory, $"{_fileName}.{i}");
            var target = Path.Combine(_directory, $"{_fileName}.{i + 1}");
            if (File.Exists(source))
            {
                File.Move(source, target, overwrite: true);
            }
        }

        var current = CurrentFilePath;
        var first = Path.Combine(_directory, $"{_fileName}.1");
        if (File.Exists(current))
        {
            File.Move(current, first, overwrite: true);
        }
    }
}
