using GameStudio.Platform.IO;
using Microsoft.Extensions.Logging;

namespace GameStudio.Desktop.Logging;

/// <summary>
/// Bridges <c>Microsoft.Extensions.Logging</c> onto the platform's rolling
/// file log, so the host and every layer can write to
/// <c>&lt;state root&gt;/logs/enjiin.log</c> with the usual logger
/// categories. Registered by the desktop host; the console remains
/// available for development runs.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly RollingFileLog _log;

    /// <summary>Initializes the provider on an open log.</summary>
    /// <param name="log">The platform rolling file log to write to.</param>
    public FileLoggerProvider(RollingFileLog log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
    {
        return new FileLogger(_log, categoryName);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // The log is owned by the startup pipeline, not the provider.
    }

    private sealed class FileLogger(RollingFileLog log, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel is >= LogLevel.Debug and < LogLevel.None;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var level = logLevel switch
            {
                LogLevel.Trace or LogLevel.Debug => "DEBUG",
                LogLevel.Information => "INFO",
                LogLevel.Warning => "WARN",
                LogLevel.Error => "ERROR",
                LogLevel.Critical => "FATAL",
                _ => "INFO",
            };

            var message = formatter(state, exception);
            if (exception is not null)
            {
                message += " | " + exception.Message;
            }

            log.Write(level, $"{categoryName}: {message}");
        }
    }
}
