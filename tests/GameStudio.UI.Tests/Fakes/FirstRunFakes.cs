using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.Tests;

/// <summary>
/// Storage location validator fake: every assessed path is writable with
/// enough free space unless configured otherwise, so tests exercise the
/// validation rules without real file-system probes.
/// </summary>
internal sealed class FakeStorageLocationValidator : IStorageLocationValidator
{
    /// <summary>Gets or sets a value indicating whether assessed locations are writable.</summary>
    public bool Writable { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether assessed locations are inside the application folder.</summary>
    public bool InsideAppFolder { get; set; }

    /// <summary>Gets or sets a value indicating whether assessed locations are network shares.</summary>
    public bool NetworkPath { get; set; }

    /// <summary>Gets or sets the free bytes the assessment reports.</summary>
    public long FreeBytes { get; set; } = 500L * 1000 * 1000 * 1000;

    /// <summary>Gets or sets the extra length added to assessed paths, for the very-long-path warning.</summary>
    public int PathLengthPadding { get; set; }

    /// <summary>Gets the paths assessed so far.</summary>
    public List<string> Assessed { get; } = [];

    /// <inheritdoc />
    public StorageLocationAssessment Assess(string path, long minimumFreeBytes, string appBaseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(appBaseDirectory);

        Assessed.Add(path);
        return new StorageLocationAssessment(
            Path.GetFullPath(path),
            Exists: true,
            IsWritable: Writable,
            IsInsideAppFolder: InsideAppFolder,
            IsNetworkPath: NetworkPath,
            IsVeryLongPath: path.Length + PathLengthPadding > 240,
            FreeBytes,
            minimumFreeBytes);
    }
}

/// <summary>
/// Folder and file picker fake: returns the configured answers in order,
/// so tests drive the wizard's pickers without a desktop.
/// </summary>
internal sealed class FakeFolderPicker : IFolderPicker
{
    private readonly Queue<string?> _folders = [];
    private readonly Queue<string?> _files = [];

    /// <summary>Gets the picker titles requested, for assertions.</summary>
    public List<string> Titles { get; } = [];

    /// <summary>Queues the answer of the next folder pick.</summary>
    /// <param name="path">The folder to return, or null for a cancelled dialog.</param>
    public void QueueFolder(string? path)
    {
        _folders.Enqueue(path);
    }

    /// <summary>Queues the answer of the next file pick.</summary>
    /// <param name="path">The file to return, or null for a cancelled dialog.</param>
    public void QueueFile(string? path)
    {
        _files.Enqueue(path);
    }

    /// <inheritdoc />
    public Task<string?> PickFolderAsync(string title)
    {
        Titles.Add(title);
        return Task.FromResult(_folders.Count > 0 ? _folders.Dequeue() : null);
    }

    /// <inheritdoc />
    public Task<string?> PickFileAsync(string title)
    {
        Titles.Add(title);
        return Task.FromResult(_files.Count > 0 ? _files.Dequeue() : null);
    }
}

/// <summary>
/// External database tester fake: fails with the configured reason or
/// succeeds.
/// </summary>
internal sealed class FakeExternalDatabaseTester : IExternalDatabaseTester
{
    /// <summary>Gets or sets the failure reason to return, or null to accept.</summary>
    public string? Failure { get; set; }

    /// <summary>Gets the connection strings tested so far.</summary>
    public List<string> Tested { get; } = [];

    /// <inheritdoc />
    public Task<string?> TestAsync(string connectionString, CancellationToken cancellationToken)
    {
        Tested.Add(connectionString);
        return Task.FromResult(Failure);
    }
}

/// <summary>
/// First-run provisioner fake: records the confirmed choices and
/// returns the configured outcome per run, with optional delay and
/// cancellation observation for the cancel tests.
/// </summary>
internal sealed class FakeFirstRunProvisioner : IFirstRunProvisioner
{
    /// <summary>Gets or sets the outcome to return for a run; swap it between attempts.</summary>
    public Func<FirstRunChoices, FirstRunOutcome> Outcome { get; set; } =
        _ => FirstRunOutcome.Success("Host=provisioned", []);

    /// <summary>Gets the choices of every provisioning attempt, in order.</summary>
    public List<FirstRunChoices> Attempts { get; } = [];

    /// <summary>Gets the progress lines reported by the last run.</summary>
    public List<string> ProgressLines { get; } = [];

    /// <summary>Gets or sets a delay each run waits for, so cancellation can be observed.</summary>
    public TimeSpan? Delay { get; set; }

    /// <inheritdoc />
    public async Task<FirstRunOutcome> ProvisionAsync(
        FirstRunChoices choices,
        IProgress<string> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(progress);

        Attempts.Add(choices);

        if (Delay is { } delay)
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }

        progress.Report("Step one");
        ProgressLines.Add("Step one");
        return Outcome(choices);
    }
}

/// <summary>
/// Component service fake: the wizard only uses the plan and the
/// offline import, so the remaining members are fixed stubs.
/// </summary>
internal sealed class FakeComponentService : IComponentService
{
    /// <summary>Gets or sets the plans returned by <see cref="PlanAsync"/>.</summary>
    public IReadOnlyList<ComponentPlan> Plans { get; set; } = [];

    /// <summary>Gets or sets the installs reported by <see cref="ListInstalled"/>.</summary>
    public IReadOnlyList<ComponentStatus> Installed { get; set; } = [];

    /// <summary>Gets or sets the health-check answers by component id.</summary>
    public Dictionary<string, bool> Verified { get; set; } = [];

    /// <summary>Gets the (id, version) pairs removed from the store so far.</summary>
    public List<(string Id, string Version)> Removed { get; } = [];

    /// <summary>Gets the ids RemoveFromStore was called with, in order.</summary>
    public List<string> RemovedIds { get; } = [];

    /// <summary>Gets the options of the last reconciliation, when one ran.</summary>
    public ComponentReconcileOptions? LastReconcileOptions { get; private set; }

    /// <summary>Gets or sets the statuses returned by the next reconciliation.</summary>
    public IReadOnlyList<ComponentStatus> ReconcileResult { get; set; } = [];

    /// <summary>Gets or sets the status returned by <see cref="ImportAsync"/>.</summary>
    public ComponentStatus ImportResult { get; set; } = new(
        "postgresql",
        null,
        null,
        null,
        IsUsable: false,
        "Not imported yet.");

    /// <summary>Gets the (id, version, sourcePath, entryPoint) tuples imported so far.</summary>
    public List<(string Id, string Version, string SourcePath, string EntryPoint)> Imports { get; } = [];

    /// <summary>Gets the database modes the plan was requested for.</summary>
    public List<DatabaseMode> PlannedModes { get; } = [];

    /// <inheritdoc />
    public Task<IReadOnlyList<ComponentStatus>> ReconcileAsync(
        DatabaseMode databaseMode,
        CancellationToken cancellationToken,
        ComponentReconcileOptions? options = null)
    {
        LastReconcileOptions = options;
        return Task.FromResult(ReconcileResult);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ComponentPlan>> PlanAsync(DatabaseMode databaseMode, CancellationToken cancellationToken)
    {
        PlannedModes.Add(databaseMode);
        return Task.FromResult(Plans);
    }

    /// <inheritdoc />
    public IReadOnlyList<ComponentStatus> ListInstalled()
    {
        return Installed;
    }

    /// <inheritdoc />
    public void RemoveFromStore(string id, string version)
    {
        Removed.Add((id, version));
        RemovedIds.Add(id);
        Installed = Installed.Where(entry => entry.Id != id || entry.Version != version).ToList();
    }

    /// <inheritdoc />
    public Task<bool> VerifyAsync(string id)
    {
        return Task.FromResult(Verified.TryGetValue(id, out var healthy) && healthy);
    }

    /// <inheritdoc />
    public Task<ComponentStatus> ImportAsync(string id, string version, string sourcePath, string entryPoint, CancellationToken cancellationToken)
    {
        Imports.Add((id, version, sourcePath, entryPoint));
        return Task.FromResult(ImportResult);
    }

    /// <summary>Gets or sets the catalog description returned by <see cref="DescribeCatalog"/>.</summary>
    public string CatalogDescription { get; set; } = "baseline (sequence 1, signed: True)";

    /// <inheritdoc />
    public string DescribeCatalog()
    {
        return CatalogDescription;
    }

    /// <inheritdoc />
    public int CollectGarbage()
    {
        return 0;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ComponentScanReport>> ScanAsync(
        DatabaseMode databaseMode,
        CancellationToken cancellationToken,
        string? id = null)
    {
        return Task.FromResult<IReadOnlyList<ComponentScanReport>>(
            Plans
                .Where(plan => id is null || plan.Id == id)
                .Select(plan => plan.Scan ?? ComponentScanReport.Empty(plan.Id))
                .ToList());
    }

    /// <summary>Gets or sets the verdict <see cref="ProbePathAsync"/> returns; null keeps the not-found default.</summary>
    public ComponentPathProbe? ProbePathResult { get; set; }

    /// <inheritdoc />
    public Task<ComponentPathProbe> ProbePathAsync(string id, string path, CancellationToken cancellationToken)
    {
        return Task.FromResult(ProbePathResult
            ?? new ComponentPathProbe(false, null, $"No component found at '{path}'.", ComponentScanReport.Empty(id)));
    }

    /// <summary>Gets the (id, version, url, sha256) tuples imported from addresses so far.</summary>
    public List<(string Id, string Version, string Url, string Sha256)> UrlImports { get; } = [];

    /// <summary>Gets or sets the status returned by <see cref="ImportFromUrlAsync"/>.</summary>
    public ComponentStatus UrlImportResult { get; set; } = new(
        "postgresql",
        null,
        null,
        null,
        IsUsable: false,
        "Not imported yet.");

    /// <inheritdoc />
    public Task<ComponentStatus> ImportFromUrlAsync(
        string id,
        string version,
        string url,
        string sha256,
        string entryPoint,
        CancellationToken cancellationToken)
    {
        UrlImports.Add((id, version, url, sha256));
        return Task.FromResult(UrlImportResult);
    }

    /// <summary>Gets the (id, folder) downloads recorded so far.</summary>
    public List<(string Id, string Folder)> FolderDownloads { get; } = [];

    /// <summary>Gets or sets the status returned by <see cref="DownloadToAsync"/>.</summary>
    public ComponentStatus FolderDownloadResult { get; set; } = new(
        "postgresql",
        null,
        null,
        null,
        IsUsable: false,
        "Not downloaded yet.");

    /// <inheritdoc />
    public Task<ComponentStatus> DownloadToAsync(
        string id,
        string targetFolder,
        CancellationToken cancellationToken,
        IProgress<ComponentDownloadProgress>? progress = null)
    {
        FolderDownloads.Add((id, targetFolder));
        return Task.FromResult(FolderDownloadResult);
    }
}
