namespace GameStudio.Platform.Storage;

/// <summary>
/// The result of resolving where EnJiin keeps each category of data, plus
/// the origin of each decision so Settings and diagnostics can explain it.
/// </summary>
/// <param name="AnchorDirectory">The fixed anchor directory holding the pointer file.</param>
/// <param name="StateRoot">The resolved state root (settings, logs, database, cache).</param>
/// <param name="ComponentsRoot">The resolved component store root.</param>
/// <param name="WorkspaceRoot">The resolved workspace root for game projects.</param>
/// <param name="StateRootSource">How the state root was decided.</param>
/// <param name="ComponentsRootSource">How the components root was decided.</param>
/// <param name="WorkspaceRootSource">How the workspace root was decided.</param>
public sealed record ResolvedStorage(
    string AnchorDirectory,
    string StateRoot,
    string ComponentsRoot,
    string WorkspaceRoot,
    StorageSource StateRootSource,
    StorageSource ComponentsRootSource,
    StorageSource WorkspaceRootSource);

/// <summary>
/// Where a resolved root came from. Listed from highest to lowest
/// precedence in <see cref="StorageRootResolver"/>.
/// </summary>
public enum StorageSource
{
    /// <summary>The root was pinned by machine policy (IT-controlled).</summary>
    Policy,

    /// <summary>The root came from an environment variable (used by tests and CI).</summary>
    EnvironmentVariable,

    /// <summary>The root came from the bootstrap pointer file (user-chosen).</summary>
    Bootstrap,

    /// <summary>The root is the OS-standard default location.</summary>
    Default,
}
