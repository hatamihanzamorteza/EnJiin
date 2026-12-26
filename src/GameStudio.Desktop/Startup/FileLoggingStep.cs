using GameStudio.Platform.IO;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Opens the rolling file log under the state root. From this step on,
/// every later step writes to a file that survives crashes and is
/// reachable from the failure dialog's "Open logs" button.
/// </summary>
public sealed class FileLoggingStep(Func<string, RollingFileLog> logFactory) : IStartupStep
{
    private RollingFileLog? _log;

    /// <summary>Gets the step display name.</summary>
    public string Name => "Starting file logging";

    /// <summary>Gets the log opened by this step; owned by the desktop host.</summary>
    internal RollingFileLog? Log => _log;

    /// <summary>
    /// Initializes the step with a factory so tests can inject a
    /// temporary-directory log.
    /// </summary>
    /// <param name="logFactory">Creates the log for a given state root.</param>
    public FileLoggingStep() : this(stateRoot => new RollingFileLog(Path.Combine(stateRoot, "logs")))
    {
    }

    /// <inheritdoc />
    public Task<StartupStepResult> RunAsync(StartupContext context)
    {
        if (context.Storage is null)
        {
            return Task.FromResult(StartupStepResult.Failure(
                "Storage must be resolved before logging can start."));
        }

        try
        {
            _log = logFactory(context.Storage.StateRoot);
            context.FileLog = _log;
            _log.Write("INFO", $"EnJiin {ProductInfo.InformationalVersion} starting.");
            return Task.FromResult(StartupStepResult.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Task.FromResult(StartupStepResult.Failure(
                "EnJiin cannot write its log files under " +
                $"'{Path.Combine(context.Storage.StateRoot, "logs")}'. " +
                "Check that the folder is writable.", ex));
        }
    }
}
