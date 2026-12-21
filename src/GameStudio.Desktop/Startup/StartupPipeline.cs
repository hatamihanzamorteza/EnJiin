namespace GameStudio.Desktop.Startup;

/// <summary>
/// Runs the ordered startup steps and reports progress. The pipeline is
/// the single place that decides what happens between process start and
/// the main window appearing; every step is independently testable and
/// the ordering is encoded here once.
/// </summary>
public sealed class StartupPipeline
{
    private readonly IReadOnlyList<IStartupStep> _steps;

    /// <summary>
    /// Initializes the pipeline with its ordered steps.
    /// </summary>
    /// <param name="steps">Steps in execution order.</param>
    public StartupPipeline(IEnumerable<IStartupStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps = steps.ToList();
    }

    /// <summary>
    /// Gets the registered steps in execution order, for tests and the
    /// diagnostics view.
    /// </summary>
    public IReadOnlyList<IStartupStep> Steps => _steps;

    /// <summary>
    /// Runs every step in order, stopping at the first failure.
    /// </summary>
    /// <param name="context">The shared startup state.</param>
    /// <param name="progress">Called before each step with (index, name).</param>
    /// <returns>The overall startup result, including diagnostics on failure.</returns>
    public async Task<StartupResult> RunAsync(
        StartupContext context,
        Action<int, string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        for (var index = 0; index < _steps.Count; index++)
        {
            var step = _steps[index];
            progress?.Invoke(index, step.Name);

            StartupStepResult result;
            try
            {
                result = await step.RunAsync(context).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                result = StartupStepResult.Failure(
                    $"{step.Name} failed unexpectedly: {ex.Message}", ex);
            }

            if (!result.Succeeded)
            {
                context.Log("ERROR", $"Startup step '{step.Name}' failed: {result.FailureMessage}");
                return new StartupResult(false, step.Name, result, context.BuildDiagnostics());
            }

            context.Log("INFO", $"Startup step '{step.Name}' completed.");
        }

        return StartupResult.SuccessResult(context.BuildDiagnostics());
    }
}
