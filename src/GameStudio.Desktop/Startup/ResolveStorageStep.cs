using GameStudio.Platform.Policy;
using GameStudio.Platform.Storage;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Resolves the storage roots from machine policy, environment variables,
/// the bootstrap pointer file and the OS defaults, in that precedence,
/// and makes sure the state directories exist.
/// </summary>
public sealed class ResolveStorageStep : IStartupStep
{
    /// <summary>Gets the step display name.</summary>
    public string Name => "Resolving storage locations";

    /// <summary>Gets the machine policy loaded during this step, for later steps and the host.</summary>
    internal MachinePolicy? Policy { get; private set; }

    /// <inheritdoc />
    public Task<StartupStepResult> RunAsync(StartupContext context)
    {
        Policy = MachinePolicy.Load();

        var anchor = StorageLocations.GetAnchorDirectory();
        var bootstrap = BootstrapState.Load(anchor);
        var storage = StorageRootResolver.Resolve(anchor, bootstrap, Policy);

        try
        {
            Directory.CreateDirectory(storage.StateRoot);
            Directory.CreateDirectory(storage.ComponentsRoot);
            Directory.CreateDirectory(storage.WorkspaceRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Task.FromResult(StartupStepResult.Failure(
                $"EnJiin cannot use the storage location '{storage.StateRoot}'. " +
                "Check that the drive is connected and the folder is writable. " +
                "If the location was set by policy, contact your IT administrator.", ex));
        }

        context.Storage = storage;
        return Task.FromResult(StartupStepResult.Success);
    }
}
