namespace GameStudio.Application;

/// <summary>
/// Where a usable component came from.
/// </summary>
public enum ComponentOrigin
{
    /// <summary>Installed in the managed component store.</summary>
    Managed,

    /// <summary>Found on the machine through a user path or system discovery.</summary>
    External,

    /// <summary>Shipped inside the application install.</summary>
    Bundled,
}

/// <summary>
/// Where one component's files live on disk: the install root (the
/// directory you would version or remove as a unit) and the bin
/// directory that contains its executables. One unambiguous contract
/// for every origin (managed store, discovered, user-chosen, policy
/// pinned, imported) - consumers never append "bin" again (ADR 0006).
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Root">The install root directory.</param>
/// <param name="BinDirectory">The directory containing the executables.</param>
/// <param name="Version">The resolved version, when known; stateful consumers use it to check the major before touching a data directory.</param>
public sealed record ComponentLocation(string Id, string Root, string BinDirectory, string? Version = null);

/// <summary>
/// The state of one required component after reconciliation.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Version">The resolved or installed version, or null when unresolved.</param>
/// <param name="Origin">Where the component comes from, when usable.</param>
/// <param name="Path">The install root directory the component lives in, when usable.</param>
/// <param name="IsUsable">True when the application can use the component right now.</param>
/// <param name="Message">A human-readable explanation for the user-facing dialogs.</param>
/// <param name="BinDirectory">The directory containing the component's executables, when usable.</param>
public sealed record ComponentStatus(
    string Id,
    string? Version,
    ComponentOrigin? Origin,
    string? Path,
    bool IsUsable,
    string Message,
    string? BinDirectory = null);

/// <summary>
/// What one required component would need, resolved without downloading
/// or installing anything. The first-run wizard shows one row per
/// component in this shape and collects the user's consent before any
/// byte is fetched.
/// </summary>
public enum ComponentPlanState
{
    /// <summary>Found on this machine (managed store, user path or system discovery) and usable.</summary>
    FoundExisting,

    /// <summary>Not on this machine; the catalog offers a version for this platform that can be downloaded.</summary>
    WillDownload,

    /// <summary>Not required in the currently selected configuration.</summary>
    NotNeeded,

    /// <summary>Not found, and nothing can be downloaded (offline policy, unreachable catalog, or no matching artefact).</summary>
    NotAvailable,
}

/// <summary>
/// One row of the first-run wizard's component overview: found,
/// downloadable, not needed, or unavailable, with the reason in plain
/// language.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="State">Found existing, will download, not needed, or not available.</param>
/// <param name="Version">The version found, or the version a download would install.</param>
/// <param name="Origin">Where a found component comes from.</param>
/// <param name="Path">The install path of a found component.</param>
/// <param name="DownloadSizeBytes">The exact download size in bytes, when one would be downloaded.</param>
/// <param name="Message">A human-readable explanation, always filled.</param>
public sealed record ComponentPlan(
    string Id,
    ComponentPlanState State,
    string? Version,
    ComponentOrigin? Origin,
    string? Path,
    long? DownloadSizeBytes,
    string Message);

/// <summary>
/// Resolves the on-disk location of a component this build requires, for
/// hosts that need to run processes from it (the managed database
/// provisioner, the diagnostics command). Returns null when the
/// component is not usable.
/// </summary>
public interface IComponentLocator
{
    /// <summary>
    /// Locates a component by identifier.
    /// </summary>
    /// <param name="id">The component identifier, for example <c>postgresql</c>.</param>
    /// <returns>The location, or null when the component is not usable.</returns>
    ComponentLocation? Locate(string id);
}

/// <summary>
/// Live progress of one component download, reported while bytes flow
/// so startup and the wizard can show it (ADR: standing consent requires
/// visible progress).
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Version">The version being downloaded.</param>
/// <param name="BytesTransferred">The bytes received so far.</param>
/// <param name="TotalBytes">The catalog size of the download.</param>
public sealed record ComponentDownloadProgress(string Id, string Version, long BytesTransferred, long TotalBytes);

/// <summary>
/// Options for a reconciliation run. The default is the automatic path
/// every startup takes: downloads run only under standing consent. A
/// caller that the user explicitly asked for the download - the setup
/// wizard's ticked boxes, <c>components install</c>, the unattended
/// first run - passes <see cref="DownloadExplicitlyRequested"/> so the
/// explicit request itself is the consent.
/// </summary>
/// <param name="DownloadExplicitlyRequested">True when the user directly asked for these downloads.</param>
/// <param name="Progress">Receives live download progress; null logs nothing extra.</param>
public sealed record ComponentReconcileOptions(
    bool DownloadExplicitlyRequested = false,
    IProgress<ComponentDownloadProgress>? Progress = null);

/// <summary>
/// Reconciles the components the application requires with what is on the
/// machine: resolve what is present (policy pin, user path, managed store,
/// system discovery), acquire what is missing, verify health, and collect
/// garbage afterwards. Hosts call this once during startup and from the
/// diagnostics command line.
/// </summary>
public interface IComponentService
{
    /// <summary>
    /// Runs the full reconciliation for this build's requirements that
    /// apply to the selected database mode. Requirements conditioned on
    /// the managed database are skipped entirely in external mode, so an
    /// external server starts with zero components. Downloads that were
    /// not explicitly requested run only under standing consent.
    /// </summary>
    /// <param name="databaseMode">The database configuration selected in settings or policy.</param>
    /// <param name="cancellationToken">Cancels the reconciliation.</param>
    /// <param name="options">Whether the downloads were explicitly requested, and where progress is reported.</param>
    /// <returns>The status of every applicable required component.</returns>
    Task<IReadOnlyList<ComponentStatus>> ReconcileAsync(
        DatabaseMode databaseMode,
        CancellationToken cancellationToken,
        ComponentReconcileOptions? options = null);

    /// <summary>
    /// Resolves what each required component would need - found
    /// locally, downloadable from the catalog, not needed in this
    /// configuration, or unavailable - without downloading, installing
    /// or changing anything. Requirements that do not apply to the
    /// selected database mode are included as
    /// <see cref="ComponentPlanState.NotNeeded"/> so the caller can show
    /// the complete picture.
    /// </summary>
    /// <param name="databaseMode">The database configuration to plan for.</param>
    /// <param name="cancellationToken">Cancels the plan lookup.</param>
    /// <returns>One plan row per declared requirement.</returns>
    Task<IReadOnlyList<ComponentPlan>> PlanAsync(DatabaseMode databaseMode, CancellationToken cancellationToken);

    /// <summary>
    /// Lists every component in the managed store.
    /// </summary>
    /// <returns>The installed components with their versions and entry points.</returns>
    IReadOnlyList<ComponentStatus> ListInstalled();

    /// <summary>
    /// Runs the catalog health check of an installed component.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <returns>True when the component reports healthy.</returns>
    Task<bool> VerifyAsync(string id);

    /// <summary>
    /// Removes one managed version from the store: the index entry and
    /// the install directory. External installations are never touched
    /// by this; a later reconciliation re-acquires what a build needs.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version to remove.</param>
    void RemoveFromStore(string id, string version);

    /// <summary>
    /// Imports a component from a local file or directory without network
    /// access.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version being imported.</param>
    /// <param name="sourcePath">The archive file or extracted directory.</param>
    /// <param name="entryPoint">The main executable inside the component.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The status after the import.</returns>
    Task<ComponentStatus> ImportAsync(string id, string version, string sourcePath, string entryPoint, CancellationToken cancellationToken);

    /// <summary>
    /// Removes managed versions that are neither referenced nor among the
    /// newest kept versions.
    /// </summary>
    /// <returns>The number of removed versions.</returns>
    int CollectGarbage();
}

/// <summary>
/// The environment the application runs in: product version, resolved
/// storage roots and the machine policy. Hosts back this with the real
/// startup context; tests back it with fixed values.
/// </summary>
public interface IAppEnvironment
{
    /// <summary>Gets the product version of this build.</summary>
    string ProductVersion { get; }

    /// <summary>Gets the root of the state cluster (database, logs, settings).</summary>
    string StateRoot { get; }

    /// <summary>Gets the root of the managed component store.</summary>
    string ComponentsRoot { get; }

    /// <summary>Gets the root of the user's workspace.</summary>
    string WorkspaceRoot { get; }

    /// <summary>Gets a value indicating whether this run is an installed product rather than a development run.</summary>
    bool IsInstalledRun { get; }

    /// <summary>Gets the loaded machine policy.</summary>
    PlatformPolicy Policy { get; }
}

/// <summary>
/// The machine policy values the application layer needs to know about,
/// decoupled from the platform-level policy file.
/// </summary>
/// <param name="Offline">True when no network access may be attempted.</param>
/// <param name="UpdateMode">Forced update behaviour: automatic, prompt, manual or disabled.</param>
/// <param name="UpdateChannel">Forced update channel: stable, beta or nightly.</param>
/// <param name="ProxyUrl">The outbound proxy for downloads and update checks.</param>
/// <param name="PinnedComponents">Component ids pinned to exact versions by policy.</param>
public sealed record PlatformPolicy(
    bool Offline,
    string? UpdateMode,
    string? UpdateChannel,
    string? ProxyUrl,
    IReadOnlyDictionary<string, string> PinnedComponents)
{
    /// <summary>Gets a policy with nothing forced.</summary>
    public static PlatformPolicy None { get; } = new(false, null, null, null, new Dictionary<string, string>());
}

/// <summary>
/// A provisioned managed database, mode A: a private PostgreSQL cluster
/// under the state root, started and owned by the application.
/// </summary>
public sealed class ProvisionedDatabase
{
    /// <summary>Initializes the record of a running cluster.</summary>
    /// <param name="connectionString">The connection string with credentials.</param>
    /// <param name="port">The loopback port the cluster listens on.</param>
    /// <param name="dataDirectory">The cluster data directory under the state root.</param>
    public ProvisionedDatabase(string connectionString, int port, string dataDirectory)
    {
        ConnectionString = connectionString;
        Port = port;
        DataDirectory = dataDirectory;
    }

    /// <summary>Gets the connection string, including the random password.</summary>
    public string ConnectionString { get; }

    /// <summary>Gets the loopback-only port.</summary>
    public int Port { get; }

    /// <summary>Gets the cluster data directory.</summary>
    public string DataDirectory { get; }
}

/// <summary>
/// Provisions and controls the managed local database cluster (mode A).
/// The external server (mode B) never goes through this port; it is just
/// a validated connection string.
/// </summary>
public interface IDatabaseProvisioner
{
    /// <summary>
    /// Starts the managed cluster, creating it on first use.
    /// </summary>
    /// <param name="cancellationToken">Cancels provisioning.</param>
    /// <returns>The running cluster's connection details.</returns>
    /// <exception cref="ProvisioningException">The cluster could not be created or started.</exception>
    Task<ProvisionedDatabase> ProvisionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Stops the managed cluster if this provisioner started one.
    /// </summary>
    /// <param name="cancellationToken">Cancels the stop attempt.</param>
    /// <returns>A task that completes when the cluster is stopped or was never started.</returns>
    Task StopAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Thrown when managed database provisioning fails.
/// </summary>
public sealed class ProvisioningException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">The failure explanation, safe to show the user.</param>
    /// <param name="log">The captured process output for the log file.</param>
    public ProvisioningException(string message, string? log = null)
        : base(message)
    {
        Log = log;
    }

    /// <summary>Gets the captured initdb or pg_ctl output, when available.</summary>
    public string? Log { get; }
}
