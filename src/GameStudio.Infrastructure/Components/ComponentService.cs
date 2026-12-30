using GameStudio.Application;
using GameStudio.Components.Acquisition;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Components.Scanning;
using GameStudio.Components.Store;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using Microsoft.Extensions.Logging;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// A catalog document pair, ready for signature verification and
/// parsing. The signature is null for the unsigned development
/// baseline, which only Debug builds and machine policy accept.
/// </summary>
/// <param name="Document">The exact catalog bytes.</param>
/// <param name="Signature">The detached signature bytes, when signed.</param>
public sealed record CatalogDocument(byte[] Document, byte[]? Signature);

/// <summary>
/// A verified catalog, with where it came from: every build carries a
/// baseline catalog embedded in its assembly (signed in CI, unsigned
/// in development), and the online feed can only refresh it, never
/// replace it with something older.
/// </summary>
/// <param name="Catalog">The parsed catalog.</param>
/// <param name="Signed">True when the catalog carries a valid signature.</param>
/// <param name="Source">Where it came from: "baseline" or "online".</param>
public sealed record LoadedCatalog(ComponentCatalog Catalog, bool Signed, string Source)
{
    /// <summary>Formats the catalog origin for diagnostics.</summary>
    /// <returns>The origin text.</returns>
    public string Describe() => $"{Source} (sequence {Catalog.Sequence}, signed: {Signed})";
}

/// <summary>
/// The production <see cref="IComponentService"/>: binds the component
/// subsystem to the application port. The host supplies the requirements
/// manifest (embedded in the build), the embedded baseline catalog
/// (verified once against the pinned trust root) and an online catalog
/// loader; this service decides what is resolved, what must be
/// acquired, and what is healthy.
///
/// Catalog precedence (ADR 0020): the embedded baseline is always
/// available; the online catalog is only a refresh, accepted when it is
/// reachable, validly signed, not expired and not older than either
/// the baseline or the highest sequence this machine ever accepted
/// (the persisted anti-rollback rule). When the refresh fails for any
/// reason the baseline is used silently, with a log line - a user
/// only ever sees "cannot download" when the machine is offline by
/// policy or genuinely has no internet, which the wizard checks
/// separately and says in plain words.
/// </summary>
public sealed class ComponentService : IComponentService, IComponentLocator
{
    private readonly RequirementsManifest _manifest;
    private readonly Func<CancellationToken, Task<CatalogDocument?>> _catalogLoader;
    private readonly Func<CatalogDocument?>? _baselineProvider;
    private readonly bool _allowUnsignedBaseline;
    private readonly ICatalogVerifier _catalogVerifier;
    private readonly ManagedComponentStore _store;
    private readonly MachinePolicy _policy;
    private readonly IProcessRunner _processRunner;
    private readonly IPathCandidateExpander? _pathCandidateExpander;
    private readonly IReadOnlyDictionary<string, string>? _userPaths;
    private readonly IReadOnlyDictionary<string, int>? _requiredMajors;
    private readonly ComponentConsentContext? _consent;
    private readonly AcquisitionOptions _options;
    private readonly ILogger<ComponentService>? _logger;
    private readonly Func<string> _runtimeIdProvider;

    private LoadedCatalog? _loadedCatalog;
    private bool _catalogDecided;

    /// <summary>
    /// Initializes the service.
    /// </summary>
    /// <param name="manifest">The build's requirements manifest.</param>
    /// <param name="catalogLoader">Loads the online catalog; returns null when no source is reachable or configured.</param>
    /// <param name="catalogVerifier">Verifies catalog signatures with the embedded public key.</param>
    /// <param name="componentsRoot">The resolved components root.</param>
    /// <param name="policy">The machine policy.</param>
    /// <param name="processRunner">Runs probes and health checks.</param>
    /// <param name="pathCandidateExpander">Expands detect-rule path candidates (environment variables, wildcards, registry); null uses the default without registry lookups.</param>
    /// <param name="userPaths">User-chosen component directories by id.</param>
    /// <param name="requiredMajors">Component ids bound to one major version, because their data directory was created with that major; resolution and downloads never leave it.</param>
    /// <param name="consent">The user's standing download consents and the policy's forced mode; downloads that were not explicitly requested run only under this.</param>
    /// <param name="options">Acquisition tunables.</param>
    /// <param name="logger">Optional logger.</param>
    /// <param name="runtimeIdProvider">The machine's runtime identifier, for tests; null uses the running process's.</param>
    /// <param name="baselineProvider">Reads the baseline catalog embedded in the application assembly (document and signature bytes); null means the build carries none and the online feed is the only source.</param>
    public ComponentService(
        RequirementsManifest manifest,
        Func<CancellationToken, Task<CatalogDocument?>> catalogLoader,
        ICatalogVerifier catalogVerifier,
        string componentsRoot,
        MachinePolicy policy,
        IProcessRunner processRunner,
        IPathCandidateExpander? pathCandidateExpander = null,
        IReadOnlyDictionary<string, string>? userPaths = null,
        IReadOnlyDictionary<string, int>? requiredMajors = null,
        ComponentConsentContext? consent = null,
        AcquisitionOptions? options = null,
        ILogger<ComponentService>? logger = null,
        Func<string>? runtimeIdProvider = null,
        Func<CatalogDocument?>? baselineProvider = null)
    {
        _manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        _catalogLoader = catalogLoader ?? throw new ArgumentNullException(nameof(catalogLoader));
        _catalogVerifier = catalogVerifier ?? throw new ArgumentNullException(nameof(catalogVerifier));
        _store = new ManagedComponentStore(componentsRoot);
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _pathCandidateExpander = pathCandidateExpander;
        _userPaths = userPaths;
        _requiredMajors = requiredMajors;
        _consent = consent;
        _options = options ?? AcquisitionOptions.Default;
        _logger = logger;
        _runtimeIdProvider = runtimeIdProvider
            ?? (() => System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier);
        _baselineProvider = baselineProvider;
        _allowUnsignedBaseline = IsUnsignedBaselineAllowed(_policy);
    }

    /// <summary>
    /// Whether an unsigned (development) baseline catalog is acceptable:
    /// in Debug builds, or when the machine policy explicitly allows it
    /// (the administrator's decision). A release build without the
    /// policy never trusts an unsigned catalog.
    /// </summary>
    /// <param name="policy">The machine policy.</param>
    /// <returns>True when the unsigned development baseline may be used.</returns>
    public static bool IsUnsignedBaselineAllowed(MachinePolicy policy)
    {
#if DEBUG
        return true;
#else
        return policy.AllowUnsignedBaseline == true;
#endif
    }

    /// <summary>
    /// The major version a component is bound to, when its data on this
    /// machine belongs to that major; null when the component is not
    /// bound.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <returns>The bound major, or null.</returns>
    private int? RequiredMajor(ComponentId id) => _requiredMajors?.GetValueOrDefault(id.Value);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComponentPlan>> PlanAsync(DatabaseMode databaseMode, CancellationToken cancellationToken)
    {
        var managedDatabaseSelected = databaseMode == DatabaseMode.Managed;
        var applicable = _manifest.Applicable(managedDatabaseSelected).ToHashSet();
        var plans = new List<ComponentPlan>(_manifest.Requirements.Count);

        // Loaded lazily on the first component that does not resolve
        // locally, exactly like reconciliation: a machine whose
        // requirements all exist locally never touches the network.
        var catalog = default(LoadedCatalog?);

        foreach (var requirement in _manifest.Requirements)
        {
            if (!applicable.Contains(requirement))
            {
                plans.Add(new ComponentPlan(
                    requirement.Id.Value,
                    ComponentPlanState.NotNeeded,
                    Version: null,
                    Origin: null,
                    Path: null,
                    DownloadSizeBytes: null,
                    Message: "Not needed with the selected database configuration."));
                continue;
            }

            var resolution = Resolver().ResolveDetailed(requirement, _policy, _userPaths, RequiredMajor(requirement.Id));
            if (resolution.Component is { } resolved)
            {
                var acquirer = Acquirer();
                var status = await ToStatusAsync(resolved, acquirer, requirement).ConfigureAwait(false);
                plans.Add(new ComponentPlan(
                    requirement.Id.Value,
                    status.IsUsable ? ComponentPlanState.FoundExisting : ComponentPlanState.NotAvailable,
                    resolved.Version.ToString(),
                    status.Origin,
                    resolved.Root,
                    DownloadSizeBytes: null,
                    status.Message,
                    Scan: ToPort(resolution.Scan)));
                continue;
            }

            if (catalog is null && !_catalogDecided)
            {
                catalog = await SelectCatalogAsync(cancellationToken).ConfigureAwait(false);
            }

            plans.Add(PlanDownload(requirement, catalog, resolution.Report, resolution.Scan));
        }

        return plans;
    }

    private ComponentPlan PlanDownload(
        ComponentRequirement requirement,
        LoadedCatalog? catalog,
        string? resolutionReport,
        GameStudio.Components.Scanning.ScanReport? scan)
    {
        var why = Suffix(resolutionReport);

        if (_policy.Offline == true)
        {
            return PlannedUnavailable(requirement,
                "This machine is set to work offline, so nothing can be downloaded. Use an existing " +
                "installation, or import the component from a file you already have." + why,
                scan);
        }

        if (catalog is null)
        {
            // Only reachable when the build carries no baseline (a
            // development build without one) and the online feed is
            // unreachable, invalid or refused. A release build embeds a
            // verified baseline, so its users never see this (proven by
            // the embedded-catalog tests).
            return PlannedUnavailable(requirement,
                "Downloading is not possible: this build has no download list (nothing was embedded, and " +
                "none could be downloaded). Use an existing installation, or import the component from a " +
                "file you already have." + why,
                scan);
        }

        var entry = catalog.Catalog.Find(requirement.Id);
        if (entry is null)
        {
            return PlannedUnavailable(requirement,
                "This build needs the component, but its download list has no entry for it." + why,
                scan);
        }

        var selection = ComponentResolver.SelectForAcquisition(
            requirement, entry, RequiredMajor(requirement.Id), _runtimeIdProvider());
        if (selection is null)
        {
            return PlannedUnavailable(requirement,
                $"The download list has no version of '{requirement.Id}' matching {requirement.Range} " +
                $"for this kind of machine - nothing will be downloaded for it here. Use an installation " +
                "already on this machine (the scan list shows where EnJiin looked), point at its folder " +
                "yourself, or import it from a file you already have." + why,
                scan);
        }

        var (version, artefact) = selection.Value;
        var architectureNote = ComponentResolver.RunsUnderRosetta(_runtimeIdProvider(), artefact.RuntimeId)
            ? " The download is an x64 build that runs under Rosetta on this Mac."
            : ComponentResolver.RunsTranslated(_runtimeIdProvider(), artefact.RuntimeId)
                ? $" The download is an {artefact.RuntimeId} build that runs under the built-in x64 emulation on this {RuntimeArchitecture()} machine."
                : string.Empty;
        var sourceNote = catalog.Source == "baseline"
            ? " The download list is the copy built into this app, so it works even when the app's website is unreachable."
            : string.Empty;
        return new ComponentPlan(
            requirement.Id.Value,
            ComponentPlanState.WillDownload,
            version.ToString(),
            Application.ComponentOrigin.Managed,
            Path: null,
            artefact.Size,
            $"Not installed; version {version} can be downloaded ({FormatSize(artefact.Size)}).{architectureNote}{sourceNote}",
            Scan: ToPort(scan));
    }

    private static string RuntimeArchitecture() =>
        System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    private static ComponentPlan PlannedUnavailable(
        ComponentRequirement requirement,
        string message,
        GameStudio.Components.Scanning.ScanReport? scan = null)
    {
        return new ComponentPlan(
            requirement.Id.Value,
            ComponentPlanState.NotAvailable,
            Version: null,
            Origin: null,
            Path: null,
            DownloadSizeBytes: null,
            message,
            Scan: ToPort(scan));
    }

    private static string Suffix(string? resolutionReport)
    {
        return resolutionReport is null
            ? string.Empty
            : " " + char.ToUpperInvariant(resolutionReport[0]) + resolutionReport[1..] + ".";
    }

    private static string FormatSize(long bytes)
    {
        return bytes >= 1_000_000
            ? $"{bytes / 1_000_000.0:0.#} MB"
            : $"{bytes / 1000.0:0.#} KB";
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComponentStatus>> ReconcileAsync(
        DatabaseMode databaseMode,
        CancellationToken cancellationToken,
        ComponentReconcileOptions? options = null)
    {
        options ??= new ComponentReconcileOptions();
        var managedDatabaseSelected = databaseMode == DatabaseMode.Managed;
        var requirements = _manifest.Applicable(managedDatabaseSelected);
        var statuses = new List<ComponentStatus>(requirements.Count);
        var referenced = new List<(ComponentId Id, ComponentVersion Version)>();

        var catalog = default(LoadedCatalog?);

        foreach (var requirement in requirements)
        {
            var resolution = Resolver().ResolveDetailed(requirement, _policy, _userPaths, RequiredMajor(requirement.Id));
            var resolved = resolution.Component;

            if (resolved is not null)
            {
                var status = await ToStatusAsync(resolved, Acquirer(), requirement).ConfigureAwait(false);
                if (status.IsUsable)
                {
                    referenced.Add((resolved.Id, resolved.Version));
                }

                statuses.Add(status);
                continue;
            }

            // The catalog is decided lazily on the first miss: a run
            // whose requirements all resolve locally never touches the
            // network.
            if (catalog is null && !_catalogDecided)
            {
                catalog = await SelectCatalogAsync(cancellationToken).ConfigureAwait(false);
            }

            var report = resolution.Report;
            var acquired = await AcquireAsync(
                Acquirer(), catalog, requirement, report, cancellationToken, RequiredMajor(requirement.Id), options).ConfigureAwait(false);
            if (acquired is { IsUsable: true, Version: not null })
            {
                referenced.Add((requirement.Id, ComponentVersion.Parse(acquired.Version)));
            }

            statuses.Add(acquired!);
        }

        // Keep the versions this run resolved plus the newest two of each
        // component; everything older goes.
        _store.CollectGarbage(referenced);

        return statuses;
    }

    private async Task<ComponentStatus?> AcquireAsync(
        ComponentAcquirer acquirer,
        LoadedCatalog? catalog,
        ComponentRequirement requirement,
        string? resolutionReport,
        CancellationToken cancellationToken,
        int? requiredMajor,
        ComponentReconcileOptions options)
    {
        var why = Suffix(resolutionReport);
        if (_policy.Offline == true)
        {
            return Unusable(requirement,
                "This machine is set to work offline, and the component is not installed. " +
                "Import it from a file, or point at an existing installation." + why);
        }

        if (catalog is null)
        {
            return Unusable(requirement,
                "No download list is available in this build, so nothing can be downloaded. " +
                "Install the component manually and point the application at it, or import it from a file." + why);
        }

        var entry = catalog.Catalog.Find(requirement.Id);
        if (entry is null)
        {
            return Unusable(requirement, "The component is required by this build but is not in the download list." + why);
        }

        var selection = ComponentResolver.SelectForAcquisition(
            requirement, entry, requiredMajor, _runtimeIdProvider());
        if (selection is null)
        {
            var majorNote = requiredMajor is { } major
                ? $" for major version {major} (the local data directory belongs to that major)"
                : string.Empty;
            return Unusable(requirement,
                $"The download list has no version of '{requirement.Id}' matching {requirement.Range}{majorNote} for this platform." + why);
        }

        var (version, artefact) = selection.Value;

        // The anti-rollback gate: a machine that already holds a newer
        // version of this component never installs an older one from a
        // catalog - even a correctly signed one. A stale (or hostile)
        // feed offering last year's version must not become this
        // machine's working component; re-downloading exactly what is
        // installed (a repair) still passes, and an explicit
        // downgrade goes through removing the newer install first.
        var newestInstalled = _store.FindAll(requirement.Id)
            .Select(stored => stored.Version)
            .OrderByDescending(candidate => candidate)
            .FirstOrDefault();
        if (newestInstalled is not null && newestInstalled.CompareTo(version) > 0)
        {
            return Unusable(requirement,
                $"This machine already has '{requirement.Id}' {newestInstalled}, which is newer than the " +
                $"{version} the download list offers; a component never rolls back to an older version. " +
                "Remove the newer installation first (Settings > Storage) if that is really intended." + why);
        }

        // The consent gate: a download nobody asked for runs only under
        // standing consent (same component, same major, no more bytes than
        // approved) or a machine policy of allow; anything else must be
        // confirmed by the user (ADR: standing consent).
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            requirement.Id.Value,
            version.Major,
            artefact.Size,
            _consent,
            options.DownloadExplicitlyRequested);
        if (decision == ComponentDownloadDecision.Deny)
        {
            return Unusable(requirement, reason + why);
        }

        if (decision == ComponentDownloadDecision.AskUser)
        {
            return Unusable(requirement,
                reason + " The setup wizard's Components page shows the exact download size." + why);
        }

        if (!options.DownloadExplicitlyRequested)
        {
            _logger?.LogInformation(
                "Downloading '{Id}' {Version} ({SizeBytes} bytes) under the standing consent recorded in the settings.",
                requirement.Id.Value,
                version,
                artefact.Size);
        }

        var install = await acquirer
            .InstallAsync(requirement.Id, version, artefact, cancellationToken, ToProgress(options, requirement.Id.Value, version, artefact.Size))
            .ConfigureAwait(false);

        if (!install.IsUsable)
        {
            return Unusable(requirement, install.Message ?? $"Installing '{requirement.Id}' {version} failed.");
        }

        if (requirement.HealthCheck is { } healthy && install.InstallPath is not null)
        {
            var binDirectory = Path.GetDirectoryName(
                Path.Combine(install.InstallPath, artefact.EntryPoint.Replace('/', Path.DirectorySeparatorChar)))!;
            var passed = await acquirer.RunHealthCheckAsync(install.InstallPath, binDirectory, healthy).ConfigureAwait(false);
            if (!passed)
            {
                return Unusable(requirement,
                    $"'{requirement.Id}' {version} was installed but its health check failed. " +
                    "The install is kept; run the diagnostics command for details.");
            }
        }

        return new ComponentStatus(
            requirement.Id.Value,
            version.ToString(),
            Application.ComponentOrigin.Managed,
            install.InstallPath,
            IsUsable: true,
            $"Installed from the download list to {install.InstallPath}.",
            BinDirectory: Path.GetDirectoryName(
                Path.Combine(install.InstallPath!, artefact.EntryPoint.Replace('/', Path.DirectorySeparatorChar))));
    }

    /// <summary>
    /// Adapts the acquirer's raw byte progress into the typed progress
    /// of the reconcile options, throttled to at most one report per ten
    /// percent so logs and the UI stay readable.
    /// </summary>
    private static IProgress<long>? ToProgress(
        ComponentReconcileOptions options,
        string id,
        ComponentVersion version,
        long totalBytes)
    {
        if (options.Progress is null)
        {
            return null;
        }

        var target = options.Progress;
        var lastBucket = -1;
        return new Progress<long>(bytes =>
        {
            // Bytes can only grow, and downloads never exceed the catalog
            // size, so the bucket count is stable for a given download.
            var bucket = totalBytes <= 0 ? 0 : (int)Math.Min(10, bytes * 10 / totalBytes);
            if (bucket != lastBucket)
            {
                lastBucket = bucket;
                target.Report(new ComponentDownloadProgress(id, version.ToString(), bytes, totalBytes));
            }
        });
    }

    /// <inheritdoc />
    public void RemoveFromStore(string id, string version)
    {
        if (!ComponentId.TryParse(id, out var componentId))
        {
            throw new ArgumentException($"'{id}' is not a valid component id.", nameof(id));
        }

        var parsedVersion = ComponentVersion.Parse(version);
        _store.Unregister(componentId, parsedVersion);
    }

    /// <inheritdoc />
    public ComponentLocation? Locate(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || !ComponentId.TryParse(id, out var componentId))
        {
            return null;
        }

        var requirement = _manifest.Find(componentId);
        if (requirement is null)
        {
            return null;
        }

        var resolution = Resolver()
            .ResolveDetailed(requirement, _policy, _userPaths, RequiredMajor(componentId));
        return resolution.Component is { } resolved
            ? new ComponentLocation(resolved.Id.Value, resolved.Root, resolved.BinDirectory, resolved.Version.ToString())
            : null;
    }

    /// <inheritdoc />
    public IReadOnlyList<ComponentStatus> ListInstalled()
    {
        return _store.List()
            .Select(entry => new ComponentStatus(
                entry.Id.Value,
                entry.Version.ToString(),
                Application.ComponentOrigin.Managed,
                _store.GetInstallDirectory(entry.Id, entry.Version),
                IsUsable: true,
                $"{entry.Source} install from {entry.InstalledUtc:yyyy-MM-dd}.",
                BinDirectory: Path.GetDirectoryName(Path.Combine(
                    _store.GetInstallDirectory(entry.Id, entry.Version),
                    entry.EntryPoint.Replace('/', Path.DirectorySeparatorChar)))))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<bool> VerifyAsync(string id)
    {
        if (!ComponentId.TryParse(id, out var componentId))
        {
            return false;
        }

        var installed = _store.FindAll(componentId);
        if (installed.Count == 0)
        {
            return false;
        }

        var newest = installed[0];
        var requirement = _manifest.Find(componentId);
        var healthCheck = requirement?.HealthCheck;
        if (healthCheck is null)
        {
            return Directory.Exists(_store.GetInstallDirectory(componentId, newest.Version));
        }

        var acquirer = Acquirer();
        var binDirectory = Path.GetDirectoryName(
            Path.Combine(_store.GetInstallDirectory(componentId, newest.Version),
                newest.EntryPoint.Replace('/', Path.DirectorySeparatorChar)))!;
        return await acquirer.RunHealthCheckAsync(
            _store.GetInstallDirectory(componentId, newest.Version),
            binDirectory,
            healthCheck).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ComponentStatus> ImportAsync(
        string id,
        string version,
        string sourcePath,
        string entryPoint,
        CancellationToken cancellationToken)
    {
        var componentId = ComponentId.Parse(id);
        var parsedVersion = ComponentVersion.Parse(version);

        var import = await Acquirer().ImportAsync(
            componentId,
            parsedVersion,
            sourcePath,
            DetermineArchiveType(sourcePath),
            entryPoint,
            cancellationToken)
            .ConfigureAwait(false);

        return ToImportStatus(id, version, entryPoint, import);
    }

    /// <inheritdoc />
    public async Task<ComponentStatus> ImportFromUrlAsync(
        string id,
        string version,
        string url,
        string sha256,
        string entryPoint,
        CancellationToken cancellationToken)
    {
        var componentId = ComponentId.Parse(id);
        var parsedVersion = ComponentVersion.Parse(version);

        if (string.IsNullOrWhiteSpace(url))
        {
            return UnusableImport(id, version, "The download address is empty.");
        }

        if (string.IsNullOrWhiteSpace(sha256)
            || sha256.Trim().Length != 64
            || !sha256.Trim().All(Uri.IsHexDigit))
        {
            return UnusableImport(id, version,
                "The SHA-256 is missing or malformed: it must be 64 hexadecimal characters. " +
                "Nothing is downloaded without the expected hash.");
        }

        InstallResult import;
        Uri? parsed = null;
        var isFilePath = url!.StartsWith('/') || (url.Length > 2 && url[1] == ':');
        var isFileUrl = !isFilePath
            && Uri.TryCreate(url, UriKind.Absolute, out parsed)
            && parsed.IsFile;

        if (!isFilePath && !isFileUrl
            && (!Uri.TryCreate(url, UriKind.Absolute, out parsed)
                || parsed.Scheme != Uri.UriSchemeHttps))
        {
            return UnusableImport(id, version,
                "The address must be an HTTPS URL or the path of a local file.");
        }

        if (isFilePath || isFileUrl)
        {
            var path = isFilePath ? url! : parsed!.LocalPath;
            if (!File.Exists(path))
            {
                return UnusableImport(id, version, $"'{path}' does not exist.");
            }

            var localHash = await Sha256HexAsync(path, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(localHash, sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return UnusableImport(id, version,
                    $"The SHA-256 of '{path}' is {localHash}, not the expected {sha256.Trim()}; nothing was imported.");
            }

            import = await Acquirer().ImportAsync(
                componentId, parsedVersion, path, DetermineArchiveType(path), entryPoint, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            // A synthesized artefact: size unknown (0 disables the
            // pre-download disk-space estimate), the user's hash is
            // mandatory, and every mirror the catalog lists is skipped -
            // the user named exactly one source.
            var artefact = new CatalogArtefact(
                "user",
                url!.Trim(),
                [],
                sha256.Trim().ToLowerInvariant(),
                Size: 0,
                DetermineArchiveTypeFromUrl(url),
                entryPoint.Trim());
            import = await Acquirer().InstallAsync(
                componentId, parsedVersion, artefact, cancellationToken)
                .ConfigureAwait(false);
        }

        if (import is { IsUsable: true })
        {
            _logger?.LogInformation(
                "Imported '{Id}' {Version} from a user-entered address (hash-verified).",
                componentId.Value,
                parsedVersion);
        }

        return ToImportStatus(id, version, entryPoint, import);
    }

    private const string artefactRuntimeIdPlaceholder = "user";
    private static ArchiveType DetermineArchiveTypeFromUrl(string url)
    {
        var path = url.Split('?', '#')[0];
        return path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? ArchiveType.Zip
            : path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase)
                ? ArchiveType.TarGz
                : ArchiveType.Raw;
    }

    private static async Task<string> Sha256HexAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        using var hasher = System.Security.Cryptography.SHA256.Create();
        var hash = await hasher.ComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static ComponentStatus ToImportStatus(string id, string version, string entryPoint, InstallResult import)
    {
        return new ComponentStatus(
            id,
            version,
            import.IsUsable ? Application.ComponentOrigin.Managed : null,
            import.InstallPath,
            import.IsUsable,
            import.IsUsable ? $"Imported to {import.InstallPath}." : import.Message ?? "The import failed.",
            BinDirectory: import.InstallPath is null ? null : Path.GetDirectoryName(
                Path.Combine(import.InstallPath, entryPoint.Replace('/', Path.DirectorySeparatorChar))));
    }

    private static ComponentStatus UnusableImport(string id, string version, string message)
    {
        return new ComponentStatus(id, version, null, null, IsUsable: false, message);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ComponentScanReport>> ScanAsync(
        DatabaseMode databaseMode,
        CancellationToken cancellationToken,
        string? id = null)
    {
        var requirements = _manifest.Applicable(databaseMode == DatabaseMode.Managed);
        if (!string.IsNullOrWhiteSpace(id))
        {
            requirements = requirements.Where(r => string.Equals(r.Id.Value, id, StringComparison.Ordinal)).ToList();
        }

        var reports = new List<ComponentScanReport>(requirements.Count);
        foreach (var requirement in requirements)
        {
            var scan = await Scanner().ScanAsync(
                requirement.Id.Value,
                ComponentResolver.GetDetectRule(requirement),
                requirement.Range,
                RequiredMajor(requirement.Id),
                rememberedDirectories: RememberedDirectoriesFor(requirement),
                environment: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            reports.Add(ToPort(scan)!);
        }

        return reports;
    }

    /// <inheritdoc />
    public async Task<ComponentPathProbe> ProbePathAsync(string id, string path, CancellationToken cancellationToken)
    {
        if (!ComponentId.TryParse(id, out var componentId))
        {
            throw new ArgumentException($"'{id}' is not a valid component id.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var requirement = _manifest.Find(componentId)
            ?? throw new ArgumentException($"This build does not declare the component '{id}'.", nameof(id));

        var scan = await Scanner().ScanAsync(
            requirement.Id.Value,
            ComponentResolver.GetDetectRule(requirement),
            requirement.Range,
            RequiredMajor(requirement.Id),
            customDirectory: path,
            environment: null,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        // The verdict must be about the folder the user named: only
        // installations found under it count, never one found elsewhere
        // on the machine (a usable PostgreSQL in Program Files must not
        // validate an empty folder).
        var normalizedPath = Path.GetFullPath(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        var installations = scan.Installations
            .Where(i => Path.GetFullPath(i.ExecutablePath).StartsWith(
                normalizedPath + Path.DirectorySeparatorChar, comparison))
            .ToList();
        var port = ToPort(scan)!;
        var usable = installations.FirstOrDefault(i => i.Fit == InstallationFit.Usable);
        if (usable is not null)
        {
            return new ComponentPathProbe(
                true,
                usable.SemanticVersion?.ToString(),
                $"Found {requirement.Id} {usable.SemanticVersion} at {usable.ExecutablePath}.",
                port);
        }

        var reason = installations.Count > 0
            ? string.Join("; ", installations.Select(i =>
                $"{i.SemanticVersion?.ToString() ?? "unknown version"} at {i.ExecutablePath} ({i.Detail})"))
            : Directory.Exists(path)
                ? $"no {ComponentResolver.GetDetectRule(requirement)?.ExecutableName ?? requirement.Id.Value} executable was found there"
                : "the folder does not exist";
        return new ComponentPathProbe(false, null, $"Not usable: {reason}.", port);
    }

    /// <summary>
    /// The remembered user-chosen folders for one requirement: the
    /// directories the user picked in earlier sessions, which the scan
    /// probes after the system locations.
    /// </summary>
    private IReadOnlyList<string>? RememberedDirectoriesFor(ComponentRequirement requirement)
    {
        if (_userPaths is null || !_userPaths.TryGetValue(requirement.Id.Value, out var path)
            || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return [path];
    }

    /// <inheritdoc />
    public int CollectGarbage()
    {
        // All declared requirements participate, including conditional
        // ones: a version that is currently unused because the user runs
        // an external server must survive a switch back to managed mode.
        var referenced = _manifest.Requirements
            .SelectMany(requirement => _store.FindAll(requirement.Id)
                .Where(entry => requirement.Range.IsSatisfiedBy(entry.Version))
                .Select(entry => (requirement.Id, entry.Version)))
            .ToList();

        return _store.CollectGarbage(referenced);
    }

    /// <summary>
    /// Decides which catalog this run uses: the verified online refresh
    /// when it is newer than the baseline and than anything this machine
    /// ever accepted, otherwise the embedded baseline. The decision is
    /// made once per service instance and logged either way.
    /// </summary>
    /// <param name="cancellationToken">Cancels the online check.</param>
    /// <returns>The catalog to use, or null when neither source is usable.</returns>
    private async Task<LoadedCatalog?> SelectCatalogAsync(CancellationToken cancellationToken)
    {
        _catalogDecided = true;

        var baseline = LoadBaseline();

        if (_policy.Offline == true)
        {
            _logger?.LogInformation(
                "Offline policy: using the embedded baseline catalog ({Description}).",
                baseline?.Describe() ?? "none embedded");
            return baseline;
        }

        var document = await LoadOnlineDocumentAsync(cancellationToken).ConfigureAwait(false);

        if (document is not null)
        {
            try
            {
                var online = SignedCatalog.Load(document.Document, document.Signature!, _catalogVerifier);

                if (online.ExpiresUtc is { } expired && expired < DateTimeOffset.UtcNow)
                {
                    _logger?.LogWarning(
                        "The online catalog expired on {Expiry:u}; keeping the baseline ({Description}).",
                        expired,
                        baseline?.Describe() ?? "none");
                }
                else
                {
                    var highestAccepted = CatalogSequenceState.Load(_store.Root);
                    var floor = Math.Max(baseline?.Catalog.Sequence ?? 0, highestAccepted);
                    if (online.Sequence < floor)
                    {
                        _logger?.LogWarning(
                            "The online catalog (sequence {Sequence}) is not newer than what this machine already has " +
                            "(floor {Floor}); an anti-rollback rule keeps the newer one. Using {Description}.",
                            online.Sequence,
                            floor,
                            baseline?.Describe() ?? "the embedded baseline");
                    }
                    else
                    {
                        if (baseline is not null)
                        {
                            // The floor matters only when a baseline exists
                            // (release builds): without one there is nothing
                            // to protect, and a plan must never create the
                            // component store directory just to persist state.
                            CatalogSequenceState.Save(_store.Root, online.Sequence);
                        }

                        _loadedCatalog = new LoadedCatalog(online, Signed: true, Source: "online");
                        _logger?.LogInformation(
                            "Using the refreshed online catalog ({Description}); it replaces the baseline ({Baseline}).",
                            _loadedCatalog.Describe(),
                            baseline?.Describe() ?? "none");
                        return _loadedCatalog;
                    }
                }
            }
            catch (InvalidCatalogException ex)
            {
                _logger?.LogWarning(
                    "The online catalog was rejected ({Message}); using the baseline ({Description}).",
                    ex.Message,
                    baseline?.Describe() ?? "none embedded");
            }
        }
        else
        {
            _logger?.LogInformation(
                "The online catalog is unreachable; using the embedded baseline ({Description}).",
                baseline?.Describe() ?? "none embedded");
        }

        _loadedCatalog = baseline;
        return baseline;
    }

    private async Task<CatalogDocument?> LoadOnlineDocumentAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _catalogLoader(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException)
        {
            _logger?.LogWarning("The online catalog check failed: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Loads and verifies the embedded baseline catalog: signature
    /// against the pinned trust root when present; the unsigned
    /// development baseline only in Debug builds or under machine
    /// policy. A baseline that fails verification is treated as absent
    /// (and logged loudly), never silently trusted.
    /// </summary>
    /// <returns>The verified baseline, or null when the build carries none that this run may use.</returns>
    private LoadedCatalog? LoadBaseline()
    {
        var document = _baselineProvider?.Invoke();
        if (document is null || document.Document.Length == 0)
        {
            _logger?.LogInformation("This build embeds no baseline catalog; the online feed is the only source.");
            return null;
        }

        try
        {
            if (document.Signature is { Length: 64 } signature)
            {
                var catalog = SignedCatalog.Load(document.Document, signature, _catalogVerifier);
                return new LoadedCatalog(catalog, Signed: true, Source: "baseline");
            }

            if (!_allowUnsignedBaseline)
            {
                _logger?.LogWarning(
                    "The embedded baseline catalog is unsigned and this build does not accept unsigned catalogs; " +
                    "it is treated as absent. The online feed is the only source.");
                return null;
            }

            var unsigned = ComponentCatalog.Parse(System.Text.Encoding.UTF8.GetString(document.Document));
            return new LoadedCatalog(unsigned, Signed: false, Source: "baseline (development)");
        }
        catch (InvalidCatalogException ex)
        {
            _logger?.LogWarning("The embedded baseline catalog was rejected: {Message}", ex.Message);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning("The embedded baseline catalog could not be read: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// A short description of the catalog this run uses, for
    /// <c>components scan</c> and diagnostics.
    /// </summary>
    /// <returns>The catalog description in plain words.</returns>
    public string DescribeCatalog()
    {
        if (!_catalogDecided)
        {
            SelectCatalogAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        return _loadedCatalog?.Describe() ?? "none (no embedded baseline, and the online feed is unusable)";
    }

    private ComponentAcquirer Acquirer() =>
        new(_store, new HttpDownloadTransport(_policy.ProxyUrl), _processRunner, _options with { MirrorOverride = _policy.ComponentMirrorUrl });

    private ComponentResolver Resolver() =>
        new(_store, new SystemComponentDetector(_processRunner, _pathCandidateExpander));

    private ComponentScanner Scanner() => new(_processRunner, _pathCandidateExpander);

    private static ComponentStatus Unusable(ComponentRequirement requirement, string message)
    {
        return new ComponentStatus(
            requirement.Id.Value,
            null,
            null,
            null,
            IsUsable: false,
            message);
    }

    private async Task<ComponentStatus> ToStatusAsync(
        ResolvedComponent resolved,
        ComponentAcquirer acquirer,
        ComponentRequirement requirement)
    {
        var origin = resolved.Origin switch
        {
            GameStudio.Components.Resolution.ComponentOrigin.Managed => Application.ComponentOrigin.Managed,
            GameStudio.Components.Resolution.ComponentOrigin.External => Application.ComponentOrigin.External,
            GameStudio.Components.Resolution.ComponentOrigin.Bundled => Application.ComponentOrigin.Bundled,
            _ => Application.ComponentOrigin.External,
        };

        // A resolved component is only reported usable when its health
        // check (for example <c>bin/pg_ctl --version</c>) also passes: a
        // version probe of one executable is not proof the whole
        // installation is complete.
        if (requirement.HealthCheck is { } healthy
            && !await acquirer.RunHealthCheckAsync(resolved.Root, resolved.BinDirectory, healthy).ConfigureAwait(false))
        {
            return new ComponentStatus(
                resolved.Id.Value,
                resolved.Version.ToString(),
                origin,
                resolved.Root,
                IsUsable: false,
                $"'{resolved.Id}' {resolved.Version} was found at '{resolved.Root}' but its health check " +
                $"('{healthy.Path} {string.Join(" ", healthy.Arguments)}') failed or the executable is " +
                "missing. The installation is incomplete or damaged; point EnJiin at a complete one.",
                BinDirectory: resolved.BinDirectory);
        }

        return new ComponentStatus(
            resolved.Id.Value,
            resolved.Version.ToString(),
            origin,
            resolved.Root,
            IsUsable: true,
            resolved.Note,
            BinDirectory: resolved.BinDirectory);
    }

    private static ArchiveType DetermineArchiveType(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".zip" => ArchiveType.Zip,
            ".gz" or ".tgz" => ArchiveType.TarGz,
            _ => ArchiveType.Raw,
        };
    }

    /// <inheritdoc />
    public async Task<ComponentStatus> DownloadToAsync(
        string id,
        string targetFolder,
        CancellationToken cancellationToken,
        IProgress<ComponentDownloadProgress>? progress = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFolder);

        var requirement = _manifest.Find(ComponentId.Parse(id))
            ?? throw new ArgumentException($"This build does not declare the component '{id}'.", nameof(id));

        if (_policy.Offline == true)
        {
            return Unusable(requirement,
                "This machine is set to work offline, so nothing can be downloaded. " +
                "Import the component from a file, or point at an existing installation.");
        }

        var catalog = await SelectCatalogAsync(cancellationToken).ConfigureAwait(false);
        if (catalog is null)
        {
            return Unusable(requirement,
                "No download list is available in this build, so nothing can be downloaded. " +
                "Install the component manually and point the application at it, or import it from a file.");
        }

        var entry = catalog.Catalog.Find(requirement.Id);
        if (entry is null)
        {
            return Unusable(requirement, "The component is required by this build but is not in the download list.");
        }

        var selection = ComponentResolver.SelectForAcquisition(
            requirement, entry, RequiredMajor(requirement.Id), _runtimeIdProvider());
        if (selection is null)
        {
            var majorNote = RequiredMajor(requirement.Id) is { } major
                ? $" for major version {major} (the local data directory belongs to that major)"
                : string.Empty;
            return Unusable(requirement,
                $"The download list has no version of '{requirement.Id}' matching {requirement.Range}{majorNote} for this platform.");
        }

        var (version, artefact) = selection.Value;

        // The same anti-rollback gate a store download passes: a machine
        // that already holds a newer version never installs an older one,
        // whichever folder the download would land in.
        var newestInstalled = _store.FindAll(requirement.Id)
            .Select(stored => stored.Version)
            .OrderByDescending(candidate => candidate)
            .FirstOrDefault();
        if (newestInstalled is not null && newestInstalled.CompareTo(version) > 0)
        {
            return Unusable(requirement,
                $"This machine already has '{requirement.Id}' {newestInstalled}, which is newer than the " +
                $"{version} the download list offers; a component never rolls back to an older version. " +
                "Remove the newer installation first (Settings > Storage) if that is really intended.");
        }

        var install = await Acquirer()
            .InstallToDirectoryAsync(
                requirement.Id,
                version,
                artefact,
                targetFolder.Trim(),
                cancellationToken,
                progress is null ? null : new Progress<long>(bytes =>
                    progress.Report(new ComponentDownloadProgress(id, version.ToString(), bytes, artefact.Size))))
            .ConfigureAwait(false);

        if (!install.IsUsable)
        {
            return Unusable(requirement, install.Message ?? $"Downloading '{requirement.Id}' {version} failed.");
        }

        var folder = install.InstallPath!;
        var binDirectory = Path.GetDirectoryName(
            Path.Combine(folder, artefact.EntryPoint.Replace('/', Path.DirectorySeparatorChar)))!;
        if (requirement.HealthCheck is { } healthy
            && !await Acquirer().RunHealthCheckAsync(folder, binDirectory, healthy).ConfigureAwait(false))
        {
            return Unusable(requirement,
                $"'{requirement.Id}' {version} was downloaded into '{folder}' but its health check " +
                "failed. The folder is kept; run the diagnostics command for details.");
        }

        _logger?.LogInformation(
            "Downloaded '{Id}' {Version} into the user-chosen folder '{Folder}'.",
            requirement.Id.Value,
            version,
            folder);

        return new ComponentStatus(
            requirement.Id.Value,
            version.ToString(),
            Application.ComponentOrigin.External,
            folder,
            IsUsable: true,
            $"Downloaded into {folder}. This folder is now the component's location; EnJiin never modifies it afterwards.",
            BinDirectory: binDirectory);
    }

    /// <summary>
    /// Maps the component library's scan report to the application
    /// port's shape, so the UI and CLI never depend on the library.
    /// </summary>
    internal static ComponentScanReport? ToPort(GameStudio.Components.Scanning.ScanReport? scan)
    {
        if (scan is null)
        {
            return null;
        }

        return new ComponentScanReport(
            scan.Id,
            scan.Probes.Select(p => new ComponentScanProbe(p.Kind, p.Location, p.Result, p.Detail)).ToList(),
            scan.Installations.Select(i => new ComponentScanInstallation(
                i.ExecutablePath,
                i.SemanticVersion?.ToString(),
                (ComponentScanFit)i.Fit,
                i.Detail,
                i.ArchitectureNote,
                i.SourceKind)).ToList());
    }
}
