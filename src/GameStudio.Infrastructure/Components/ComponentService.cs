using GameStudio.Application;
using GameStudio.Components.Acquisition;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Components.Store;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using Microsoft.Extensions.Logging;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// A catalog document pair as downloaded, ready for signature
/// verification and parsing.
/// </summary>
/// <param name="Document">The exact catalog bytes.</param>
/// <param name="Signature">The detached signature bytes.</param>
public sealed record CatalogDocument(byte[] Document, byte[] Signature);

/// <summary>
/// The production <see cref="IComponentService"/>: binds the component
/// subsystem to the application port. The host supplies the requirements
/// manifest (embedded in the build) and a catalog loader (network or
/// file, respecting the machine policy); this service decides what is
/// resolved, what must be acquired, and what is healthy.
/// </summary>
public sealed class ComponentService : IComponentService, IComponentLocator
{
    private readonly RequirementsManifest _manifest;
    private readonly Func<CancellationToken, Task<CatalogDocument?>> _catalogLoader;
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

    /// <summary>
    /// Initializes the service.
    /// </summary>
    /// <param name="manifest">The build's requirements manifest.</param>
    /// <param name="catalogLoader">Loads the signed catalog; returns null when no source is reachable or configured.</param>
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
        Func<string>? runtimeIdProvider = null)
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
        ComponentCatalog? catalog = null;
        var catalogLoaded = false;

        var acquirer = new ComponentAcquirer(_store, new HttpDownloadTransport(_policy.ProxyUrl), _processRunner, _options);
        var resolver = new ComponentResolver(_store, new SystemComponentDetector(_processRunner, _pathCandidateExpander));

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

            var resolution = resolver.ResolveDetailed(requirement, _policy, _userPaths, RequiredMajor(requirement.Id));
            if (resolution.Component is { } resolved)
            {
                var status = await ToStatusAsync(resolved, acquirer, requirement).ConfigureAwait(false);
                plans.Add(new ComponentPlan(
                    requirement.Id.Value,
                    status.IsUsable ? ComponentPlanState.FoundExisting : ComponentPlanState.NotAvailable,
                    resolved.Version.ToString(),
                    status.Origin,
                    resolved.Root,
                    DownloadSizeBytes: null,
                    status.Message));
                continue;
            }

            if (!catalogLoaded)
            {
                catalog = await LoadCatalogAsync(cancellationToken).ConfigureAwait(false);
                catalogLoaded = true;
            }

            plans.Add(PlanDownload(requirement, catalog, resolution.Report));
        }

        return plans;
    }

    private ComponentPlan PlanDownload(
        ComponentRequirement requirement,
        ComponentCatalog? catalog,
        string? resolutionReport)
    {
        var why = Suffix(resolutionReport);

        if (_policy.Offline == true)
        {
            return PlannedUnavailable(requirement,
                "The offline policy is set and the component is not installed. Use an existing " +
                "installation, or import the component from a local bundle." + why);
        }

        if (catalog is null)
        {
            return PlannedUnavailable(requirement,
                "The component catalog could not be loaded or verified, so nothing can be " +
                "downloaded. An existing installation can still be used, or the component can " +
                "be imported offline." + why);
        }

        var entry = catalog.Find(requirement.Id);
        if (entry is null)
        {
            return PlannedUnavailable(requirement,
                "The component is required by this build but is not in the catalog." + why);
        }

        var selection = ComponentResolver.SelectForAcquisition(
            requirement, entry, RequiredMajor(requirement.Id), _runtimeIdProvider());
        if (selection is null)
        {
            return PlannedUnavailable(requirement,
                $"The catalog has no version of '{requirement.Id}' matching {requirement.Range} " +
                $"for this platform." + why);
        }

        var (version, artefact) = selection.Value;
        var architectureNote = ComponentResolver.RunsUnderRosetta(_runtimeIdProvider(), artefact.RuntimeId)
            ? " The download is an x64 build that runs under Rosetta on this Mac."
            : string.Empty;
        return new ComponentPlan(
            requirement.Id.Value,
            ComponentPlanState.WillDownload,
            version.ToString(),
            Application.ComponentOrigin.Managed,
            Path: null,
            artefact.Size,
            $"Not installed; the catalog offers {version} ({FormatSize(artefact.Size)} to download).{architectureNote}");
    }

    private static ComponentPlan PlannedUnavailable(ComponentRequirement requirement, string message)
    {
        return new ComponentPlan(
            requirement.Id.Value,
            ComponentPlanState.NotAvailable,
            Version: null,
            Origin: null,
            Path: null,
            DownloadSizeBytes: null,
            message);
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

        // Loaded lazily on the first component that does not resolve
        // locally (see the loop).
        ComponentCatalog? catalog = null;
        var catalogLoaded = false;

        var acquirer = new ComponentAcquirer(_store, new HttpDownloadTransport(_policy.ProxyUrl), _processRunner, _options with { MirrorOverride = _policy.ComponentMirrorUrl });
        var detector = new SystemComponentDetector(_processRunner, _pathCandidateExpander);
        var resolver = new ComponentResolver(_store, detector);

        foreach (var requirement in requirements)
        {
            var resolution = resolver.ResolveDetailed(requirement, _policy, _userPaths, RequiredMajor(requirement.Id));
            var resolved = resolution.Component;

            if (resolved is not null)
            {
                var status = await ToStatusAsync(resolved, acquirer, requirement).ConfigureAwait(false);
                if (status.IsUsable)
                {
                    referenced.Add((resolved.Id, resolved.Version));
                }

                statuses.Add(status);
                continue;
            }

            // The catalog is loaded lazily on the first miss: a run whose
            // requirements all resolve locally never touches the network.
            if (!catalogLoaded)
            {
                catalog = await LoadCatalogAsync(cancellationToken).ConfigureAwait(false);
                catalogLoaded = true;
            }

            var report = resolution.Report;
            var acquired = await AcquireAsync(
                acquirer, catalog, requirement, report, cancellationToken, RequiredMajor(requirement.Id), options).ConfigureAwait(false);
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
        ComponentCatalog? catalog,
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
                "The machine policy sets offline mode, and the component is not installed. " +
                "Import it from a local bundle or install it manually." + why);
        }

        if (catalog is null)
        {
            return Unusable(requirement,
                "The component catalog could not be loaded or verified; nothing can be downloaded. " +
                "Install the component manually and point the application at it, or import it offline." + why);
        }

        var entry = catalog.Find(requirement.Id);
        if (entry is null)
        {
            return Unusable(requirement, "The component is required by this build but is not in the catalog." + why);
        }

        var selection = ComponentResolver.SelectForAcquisition(
            requirement, entry, requiredMajor, _runtimeIdProvider());
        if (selection is null)
        {
            var majorNote = requiredMajor is { } major
                ? $" for major version {major} (the local data directory belongs to that major)"
                : string.Empty;
            return Unusable(requirement,
                $"The catalog has no version of '{requirement.Id}' matching {requirement.Range}{majorNote} for this platform." + why);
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
                $"{version} the catalog offers; a component never rolls back to an older version. " +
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
            $"Installed from the catalog to {install.InstallPath}.",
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

        var resolution = new ComponentResolver(
            _store,
            new SystemComponentDetector(_processRunner, _pathCandidateExpander))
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

        var acquirer = new ComponentAcquirer(_store, new HttpDownloadTransport(_policy.ProxyUrl), _processRunner, _options);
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

        var acquirer = new ComponentAcquirer(_store, new HttpDownloadTransport(_policy.ProxyUrl), _processRunner, _options);
        var import = await acquirer.ImportAsync(
            componentId,
            parsedVersion,
            sourcePath,
            DetermineArchiveType(sourcePath),
            entryPoint,
            cancellationToken);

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

    private async Task<ComponentCatalog?> LoadCatalogAsync(CancellationToken cancellationToken)
    {
        if (_policy.Offline == true)
        {
            return null;
        }

        var document = await _catalogLoader(cancellationToken);
        if (document is null)
        {
            return null;
        }

        try
        {
            return SignedCatalog.Load(document.Document, document.Signature, _catalogVerifier);
        }
        catch (InvalidCatalogException ex)
        {
            _logger?.LogWarning("The component catalog was rejected: {Message}", ex.Message);
            return null;
        }
    }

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
}
