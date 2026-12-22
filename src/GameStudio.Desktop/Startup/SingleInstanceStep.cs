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

    /// <summary>
    /// Gets the directory that holds the single-instance lock and the
    /// wake-up file; the primary instance polls it to bring its window to
    /// the front when a second launch happens.
    /// </summary>
    internal string? LockDirectory { get; private set; }

    /// <inheritdoc />
    public Task<StartupStepResult> RunAsync(StartupContext context)
    {
        var anchor = StorageLocations.GetAnchorDirectory();
        LockDirectory = Path.Combine(anchor, "locks");
        Guard = SingleInstanceGuard.TryAcquire(LockDirectory);

        if (Guard.IsPrimary)
        {
            return Task.FromResult(StartupStepResult.Success);
        }

        Guard.SignalExistingInstance(LockDirectory);
        return Task.FromResult(StartupStepResult.Failure(
            "EnJiin is already running. The existing window has been brought to the front."));
    }
}
