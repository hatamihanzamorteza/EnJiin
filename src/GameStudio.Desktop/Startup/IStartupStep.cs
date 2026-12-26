namespace GameStudio.Desktop.Startup;

/// <summary>
/// One ordered step of the startup pipeline. Steps run strictly in the
/// order they are registered; a failing step stops the pipeline and
/// surfaces an actionable error to the user.
/// </summary>
public interface IStartupStep
{
    /// <summary>Gets the display name shown on the splash progress view.</summary>
    string Name { get; }

    /// <summary>Runs the step.</summary>
    /// <param name="context">The shared startup state; filled by earlier steps.</param>
    /// <returns>The step outcome.</returns>
    Task<StartupStepResult> RunAsync(StartupContext context);
}

/// <summary>
/// The outcome of one startup step.
/// </summary>
/// <param name="Succeeded">True when the step completed.</param>
/// <param name="FailureMessage">The user-facing message of a failure; null on success.</param>
/// <param name="Exception">The underlying exception of a failure, when there was one.</param>
public sealed record StartupStepResult(
    bool Succeeded,
    string? FailureMessage = null,
    Exception? Exception = null)
{
    /// <summary>Gets a successful outcome.</summary>
    public static StartupStepResult Success { get; } = new(true);

    /// <summary>
    /// Creates a failure outcome carrying a user-facing message and the
    /// underlying exception.
    /// </summary>
    /// <param name="message">The message to show the user.</param>
    /// <param name="exception">The exception that caused it, if any.</param>
    /// <returns>The failure outcome.</returns>
    public static StartupStepResult Failure(string message, Exception? exception = null)
    {
        return new StartupStepResult(false, message, exception);
    }
}

/// <summary>
/// The whole pipeline run: either every step succeeded, or the failing
/// step is identified together with the diagnostics of everything that
/// ran before it.
/// </summary>
public sealed record StartupResult(bool Succeeded, string? FailedStep, StartupStepResult? Failure, string Diagnostics)
{
    /// <summary>Gets a success result.</summary>
    public static StartupResult SuccessResult(string diagnostics) => new(true, null, null, diagnostics);
}
