using GameStudio.Platform.Policy;

namespace GameStudio.Platform.Storage;

/// <summary>
/// Resolves the real storage roots from every source, in a fixed
/// precedence order: machine policy, then environment variables, then the
/// user-chosen paths in the bootstrap pointer file, then the OS-standard
/// defaults. Pure logic, so every precedence combination is unit-testable.
/// </summary>
public static class StorageRootResolver
{
    /// <summary>The environment variable overriding the state root.</summary>
    public const string StateRootVariable = "ENJIIN_STATE_ROOT";

    /// <summary>The environment variable overriding the components root.</summary>
    public const string ComponentsRootVariable = "ENJIIN_COMPONENTS_ROOT";

    /// <summary>The environment variable overriding the workspace root.</summary>
    public const string WorkspaceRootVariable = "ENJIIN_WORKSPACE_ROOT";

    /// <summary>
    /// Resolves every root from the given inputs.
    /// </summary>
    /// <param name="anchorDirectory">The fixed anchor directory (holds the pointer file).</param>
    /// <param name="bootstrap">The pointer file contents, or null when absent.</param>
    /// <param name="policy">The loaded machine policy, or null when absent.</param>
    /// <param name="environment">Access to environment variables; defaults to the process environment.</param>
    /// <returns>The fully resolved storage locations and the origin of each.</returns>
    public static ResolvedStorage Resolve(
        string anchorDirectory,
        BootstrapState? bootstrap,
        MachinePolicy? policy,
        Func<string, string?>? environment = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(anchorDirectory);
        environment ??= Environment.GetEnvironmentVariable;

        var state = (bootstrap ?? BootstrapState.Empty);
        string defaultStateRoot = Path.Combine(anchorDirectory, "state");
        string defaultComponentsRoot = Path.Combine(anchorDirectory, "components");
        string defaultWorkspaceRoot = StorageLocations.GetDefaultWorkspaceRoot();

        (string StateRoot, StorageSource Source) stateRoot = Pick(
            policy?.StateRoot,
            environment(StateRootVariable),
            state.StateRoot,
            defaultStateRoot);

        (string Root, StorageSource Source) componentsRoot = Pick(
            policy?.ComponentsRoot,
            environment(ComponentsRootVariable),
            state.ComponentsRoot,
            defaultComponentsRoot);

        (string Root, StorageSource Source) workspaceRoot = Pick(
            policy?.WorkspaceRoot,
            environment(WorkspaceRootVariable),
            state.WorkspaceRoot,
            defaultWorkspaceRoot);

        return new ResolvedStorage(
            anchorDirectory,
            stateRoot.StateRoot,
            componentsRoot.Root,
            workspaceRoot.Root,
            stateRoot.Source,
            componentsRoot.Source,
            workspaceRoot.Source);

        static (string, StorageSource) Pick(
            string? policyValue,
            string? environmentValue,
            string? bootstrapValue,
            string defaultValue)
        {
            if (!string.IsNullOrWhiteSpace(policyValue))
            {
                return (policyValue, StorageSource.Policy);
            }

            if (!string.IsNullOrWhiteSpace(environmentValue))
            {
                return (environmentValue, StorageSource.EnvironmentVariable);
            }

            if (!string.IsNullOrWhiteSpace(bootstrapValue))
            {
                return (bootstrapValue, StorageSource.Bootstrap);
            }

            return (defaultValue, StorageSource.Default);
        }
    }
}
