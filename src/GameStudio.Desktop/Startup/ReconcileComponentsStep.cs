namespace GameStudio.Desktop.Startup;

/// <summary>
/// Reconciles the components the application requires (PostgreSQL, and
/// later runtimes, tools, models and data) with what is installed, reusing
/// valid external installs and the managed store before downloading
/// anything. The component subsystem lands in the next delivery phase;
/// until then this step is an explicit, logged no-op so the pipeline
/// order is already final and testable.
/// </summary>
public sealed class ReconcileComponentsStep : IStartupStep
{
    /// <summary>Gets the step display name.</summary>
    public string Name => "Checking required components";

    /// <inheritdoc />
    public Task<StartupStepResult> RunAsync(StartupContext context)
    {
        context.Log("INFO", "Component reconciliation: no components declared by this build yet.");
        return Task.FromResult(StartupStepResult.Success);
    }
}
