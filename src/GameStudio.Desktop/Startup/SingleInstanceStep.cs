using GameStudio.Platform.Locks;
using GameStudio.Platform.Storage;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Takes the single-instance slot or fails fast so the second process can
/// hand off to the first instead of corrupting shared state.
/// </summary>
public sealed class SingleInstanceStep : IStartupStep
{
    /// <summary>Gets the step display name.</summary>
    public string Name => "Checking for other instances";

    /// <summary>Gets the guard owned by this step; disposed by the desktop host at shutdown.</summary>
    internal SingleInstanceGuard? Guard { get; private set; }

    /// <inheritdoc />
    public Task<StartupStepResult> RunAsync(StartupContext context)
    {
        var anchor = StorageLocations.GetAnchorDirectory();
        Guard = SingleInstanceGuard.TryAcquire(Path.Combine(anchor, "locks"));

        if (Guard.IsPrimary)
        {
            return Task.FromResult(StartupStepResult.Success);
        }

        Guard.SignalExistingInstance(Path.Combine(anchor, "locks"));
        return Task.FromResult(StartupStepResult.Failure(
            "EnJiin is already running. The existing window has been brought to the front."));
    }
}
