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
/// <param name="Scan">The structured machine scan behind this row: every location searched and every installation found, for the "Where I looked" list.</param>
public sealed record ComponentPlan(
    string Id,
    ComponentPlanState State,
    string? Version,
    ComponentOrigin? Origin,
    string? Path,
    long? DownloadSizeBytes,
    string Message,
    ComponentScanReport? Scan = null);

/// <summary>
/// How one installation the scan found relates to what this build needs.
/// </summary>
public enum ComponentScanFit
{
    /// <summary>The version is inside the required range (and matches the data's major when one is bound).</summary>
    Usable,

    /// <summary>Below the required range.</summary>
    TooOld,

    /// <summary>Above the required range.</summary>
    TooNew,

    /// <summary>A different major than the local data directory belongs to.</summary>
    DifferentMajorThanData,

    /// <summary>The executable exists but did not run: wrong architecture or a damaged installation.</summary>
    NotRunnable,
}

/// <summary>
/// One location the machine scan looked at, with what it found there.
/// </summary>
/// <param name="Kind">Where the location came from: registry, environment, folder, path, remembered or user-chosen.</param>
/// <param name="Location">The concrete location, ready to show to a user.</param>
/// <param name="Result">What the probe found.</param>
/// <param name="Detail">Optional extra context, for example the version found.</param>
public sealed record ComponentScanProbe(string Kind, string Location, string Result, string? Detail = null)
{
    /// <summary>Gets the one-line display of this probe for the "Where I looked" list.</summary>
    public string Display => Detail is null
        ? $"{Kind}: {Location} - {Result}"
        : $"{Kind}: {Location} - {Result} ({Detail})";
}

/// <summary>
/// One installation the scan found, with how it fits the requirement.
/// </summary>
/// <param name="ExecutablePath">The absolute executable that was found.</param>
/// <param name="Version">The version it printed, when it ran.</param>
/// <param name="Fit">How it relates to the requirement.</param>
/// <param name="Detail">The plain-language reason for <paramref name="Fit"/>, shown to the user.</param>
/// <param name="ArchitectureNote">Set when the binary's architecture differs from the running process (emulation or Rosetta).</param>
/// <param name="SourceKind">The probe kind that found it.</param>
public sealed record ComponentScanInstallation(
    string ExecutablePath,
    string? Version,
    ComponentScanFit Fit,
    string Detail,
    string? ArchitectureNote = null,
    string SourceKind = "folder")
{
    /// <summary>Gets the one-line display of this installation: version and location.</summary>
    public string Display => $"{Version ?? "unknown version"} at {ExecutablePath}";

    /// <summary>Gets whether this installation can be used by this build.</summary>
    public bool IsUsable => Fit == ComponentScanFit.Usable;

    /// <summary>Gets the plain-language fit of this installation, ready to show next to it.</summary>
    public string FitLabel => Fit switch
    {
        ComponentScanFit.Usable => "usable",
        ComponentScanFit.TooOld => "too old for this build",
        ComponentScanFit.TooNew => "too new for this build",
        ComponentScanFit.DifferentMajorThanData => "different major than your existing data",
        ComponentScanFit.NotRunnable => "did not run (wrong architecture or damaged)",
        _ => "unknown fit",
    };
}

/// <summary>
/// The structured result of scanning this machine for one requirement:
/// every location probed and every installation found. Drives the
/// wizard's "Where I looked" list and the <c>components scan</c>
/// command.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Probes">Every probe, in search order.</param>
/// <param name="Installations">Every installation found, in search order, usable or not.</param>
public sealed record ComponentScanReport(
    string Id,
    IReadOnlyList<ComponentScanProbe> Probes,
    IReadOnlyList<ComponentScanInstallation> Installations)
{
    /// <summary>
    /// One plain-language sentence about what the search found.
    /// </summary>
    public string Summary
    {
        get
        {
            var usable = Installations.Where(i => i.Fit == ComponentScanFit.Usable).ToList();
            if (usable.Count > 0)
            {
                return $"{usable.Count} usable installation(s): " +
                    string.Join(", ", usable.Select(i => $"{i.Version} at {i.ExecutablePath}"));
            }

            if (Installations.Count > 0)
            {
                var found = Installations.Select(i =>
                    $"{i.Version ?? "unknown version"} at {i.ExecutablePath} ({i.Detail})");
                return $"{Installations.Count} installation(s) found, none usable: " + string.Join("; ", found);
            }

            return $"nothing found in {Probes.Count} location(s)";
        }
    }

    /// <summary>An empty report, for components that are never scanned.</summary>
    public static ComponentScanReport Empty(string id) => new(id, [], []);
}

/// <summary>
/// The validation of a user-typed component folder: what was looked
/// for there, and whether it can be used.
/// </summary>
/// <param name="Usable">True when the folder contains a usable installation.</param>
/// <param name="Version">The version found, when usable.</param>
/// <param name="Message">The plain-language verdict: what was looked for and what was found.</param>
/// <param name="Scan">The probes of this folder, for the "Where I looked" list.</param>
public sealed record ComponentPathProbe(
    bool Usable,
    string? Version,
    string Message,
    ComponentScanReport Scan);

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
    /// Scans the machine for the applicable requirements and returns the
    /// structured report: every location searched (registry, environment
    /// variables, standard folders, package-manager locations, the PATH,
    /// remembered and user-chosen folders) and every installation found
    /// with its fit. Read-only: no download, no install, nothing is
    /// changed. The CLI's <c>components scan</c> prints the same report.
    /// </summary>
    /// <param name="databaseMode">The database configuration whose requirements are scanned.</param>
    /// <param name="id">When set, only this requirement is scanned.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>One report per applicable requirement.</returns>
    Task<IReadOnlyList<ComponentScanReport>> ScanAsync(
        DatabaseMode databaseMode,
        CancellationToken cancellationToken,
        string? id = null);

    /// <summary>
    /// Validates a folder the user typed or picked for one requirement:
    /// probes it for the component's executable (both the install root
    /// and its bin subdirectory are accepted) and reports what was found,
    /// so the UI can validate live while the user types.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="path">The folder to probe.</param>
    /// <param name="cancellationToken">Cancels the probe.</param>
    /// <returns>The verdict: usable with the version found, or not usable with the reason.</returns>
    Task<ComponentPathProbe> ProbePathAsync(string id, string path, CancellationToken cancellationToken);

    /// <summary>
    /// Imports a component from a download address the user entered,
    /// verified against the SHA-256 the user provided before anything is
    /// extracted. The advanced path for machines whose catalog or
    /// mirrors are unreachable: the address must be HTTPS or a local
    /// file path, and the hash is mandatory - an unverified download is
    /// never extracted.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version being imported.</param>
    /// <param name="url">The download address (HTTPS URL or absolute file path).</param>
    /// <param name="sha256">The expected SHA-256 of the downloaded bytes, hex-encoded; mandatory.</param>
    /// <param name="entryPoint">The main executable inside the component.</param>
    /// <param name="cancellationToken">Cancels the download and import.</param>
    /// <returns>The status after the import.</returns>
    Task<ComponentStatus> ImportFromUrlAsync(
        string id,
        string version,
        string url,
        string sha256,
        string entryPoint,
        CancellationToken cancellationToken);

    /// <summary>
    /// Downloads one requirement from the catalog into a folder the user
    /// chose, verifies the bytes against the catalog's SHA-256, extracts
    /// the archive there and health-checks the result - without touching
    /// the managed store. The folder becomes the component's location
    /// (recorded like a user-chosen path); after this one download EnJiin
    /// never modifies it again. The caller is responsible for the user's
    /// consent, exactly like the wizard's ticked download box.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="targetFolder">The folder the archive is unpacked into; it is created when it does not exist.</param>
    /// <param name="cancellationToken">Cancels the download and extraction.</param>
    /// <param name="progress">Receives live download progress; null logs nothing extra.</param>
    /// <returns>The status after the download: usable with the folder it landed in, or the exact failure and what to do next.</returns>
    Task<ComponentStatus> DownloadToAsync(
        string id,
        string targetFolder,
        CancellationToken cancellationToken,
        IProgress<ComponentDownloadProgress>? progress = null);

    /// <summary>
    /// Describes the catalog this run uses, for diagnostics: the source
    /// (embedded baseline or online refresh), the sequence number and
    /// whether it is signed. Forces the same decision a plan would make.
    /// </summary>
    /// <returns>The catalog description, in plain words.</returns>
    string DescribeCatalog();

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
