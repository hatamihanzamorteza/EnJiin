using System.Collections.Concurrent;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// The components step. One row per required component, and every row
/// always offers the same ladder of choices, in order: use what the
/// machine scan found (a one-click "Use this" per installation), point
/// at a location yourself (typed or picked, validated live), download a
/// managed copy into a folder you choose (the exact size, the folder,
/// the free space, and a consent checkbox), import an offline bundle,
/// and - advanced - download from a specific address with its SHA-256.
/// Whatever the machine and the network can and cannot do, no row ever
/// dead-ends: the rows state plainly what is possible and why.
/// </summary>
public sealed partial class ComponentsStepViewModel : WizardStepViewModelBase
{
    private readonly Func<string, IComponentService> _serviceFactory;
    private readonly IFolderPicker _folderPicker;
    private readonly IComponentPrerequisiteChecker? _prerequisiteChecker;
    private readonly IStorageSpaceInfo _storageSpace;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _typedDirectoryDebounce;
    private IComponentService? _service;
    private string _componentsRoot;
    private string _builtRoot = string.Empty;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _directoryProbes = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes the step with the service factory and the initially
    /// resolved components root.
    /// </summary>
    /// <param name="serviceFactory">Builds the component service for a components root.</param>
    /// <param name="folderPicker">The folder and file picker.</param>
    /// <param name="initialComponentsRoot">The components root the startup pipeline resolved; downloads unpack there unless the user chooses another folder.</param>
    /// <param name="prerequisiteChecker">Checks the operating-system prerequisites a download would need; null skips the check.</param>
    /// <param name="storageSpace">Reads the free space of a folder, for the download note; null uses a no-op that shows no note.</param>
    /// <param name="timeProvider">The clock for the typed-directory debounce; defaults to the system clock.</param>
    /// <param name="typedDirectoryDebounce">How long typing pauses before a typed directory is probed; defaults to half a second.</param>
    public ComponentsStepViewModel(
        Func<string, IComponentService> serviceFactory,
        IFolderPicker folderPicker,
        string initialComponentsRoot,
        IComponentPrerequisiteChecker? prerequisiteChecker = null,
        IStorageSpaceInfo? storageSpace = null,
        TimeProvider? timeProvider = null,
        TimeSpan? typedDirectoryDebounce = null)
    {
        _serviceFactory = serviceFactory ?? throw new ArgumentNullException(nameof(serviceFactory));
        _folderPicker = folderPicker ?? throw new ArgumentNullException(nameof(folderPicker));
        ArgumentException.ThrowIfNullOrWhiteSpace(initialComponentsRoot);
        _componentsRoot = initialComponentsRoot;
        _prerequisiteChecker = prerequisiteChecker;
        _storageSpace = storageSpace ?? NoStorageSpaceInfo.Instance;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _typedDirectoryDebounce = typedDirectoryDebounce ?? TimeSpan.FromMilliseconds(500);
        _rows = [];
    }

    /// <inheritdoc />
    public override string StepTitle => "Components";

    /// <summary>Gets or sets the database mode the plan is shown for.</summary>
    public DatabaseMode DatabaseMode { get; set; } = DatabaseMode.Managed;

    /// <summary>
    /// Gets the rows - one per required component, each carrying its
    /// scan report, its found installations and its choices.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<ComponentPlanRow> _rows;

    /// <summary>Gets or sets the failure context shown at the top in recovery mode, if any.</summary>
    [ObservableProperty]
    private string? _errorContext;

    /// <summary>Gets the warning shown when the operating system cannot run what would be downloaded, if any.</summary>
    [ObservableProperty]
    private string? _prerequisiteWarning;

    /// <summary>
    /// Gets the plain-language note about where downloads come from:
    /// the list of packages built into this version, or the refreshed
    /// one when the machine served a newer copy.
    /// </summary>
    [ObservableProperty]
    private string? _downloadSourceNote;

    /// <summary>
    /// Gets the user-chosen component directories by id, ready for the
    /// settings file: one entry per row, blank when the user chose no
    /// folder - so a choice cleared in this run removes a stored one.
    /// A row only carries a directory once it probed usable, or was
    /// applied from a found installation.
    /// </summary>
    public IReadOnlyDictionary<string, string> ChosenDirectories => Rows
        .ToDictionary(
            row => row.Id,
            row => !string.IsNullOrWhiteSpace(row.UserDirectory) && row.UserDirectoryUsable
                ? row.UserDirectory!.Trim()
                : string.Empty,
            StringComparer.Ordinal);

    /// <summary>
    /// Gets the folders a consented download should unpack into, by id,
    /// when the user chose a folder other than the components root.
    /// Rows that keep the default download folder stay with the managed
    /// store and are not listed here.
    /// </summary>
    public IReadOnlyDictionary<string, string> DownloadFolders =>
        Rows
            .Where(row => row.DownloadConsented && row.DownloadFolderChanged
                && !string.IsNullOrWhiteSpace(row.DownloadFolder))
            .ToDictionary(row => row.Id, row => row.DownloadFolder.Trim(), StringComparer.Ordinal);

    /// <summary>
    /// Gets the total download size the user consented to.
    /// </summary>
    public long ConsentedDownloadBytes => Rows
        .Where(row => row.DownloadConsented && row.Plan.DownloadSizeBytes is not null)
        .Sum(row => row.Plan.DownloadSizeBytes!.Value);

    /// <summary>
    /// Points the step at a new components root (the user confirmed
    /// different storage locations); the service is rebuilt on the next
    /// entry so no plan is loaded against the old root.
    /// </summary>
    /// <param name="componentsRoot">The newly confirmed components root.</param>
    public void SetComponentsRoot(string componentsRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(componentsRoot);
        _componentsRoot = componentsRoot;
    }

    /// <inheritdoc />
    public override async Task OnEnteredAsync()
    {
        if (!string.Equals(_builtRoot, _componentsRoot, StringComparison.Ordinal))
        {
            _service = _serviceFactory(_componentsRoot);
            _builtRoot = _componentsRoot;
        }

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var plans = await _service!.PlanAsync(DatabaseMode, CancellationToken.None).ConfigureAwait(true);
            var previous = Rows.ToDictionary(row => row.Id, StringComparer.Ordinal);
            var rows = new List<ComponentPlanRow>(plans.Count);
            foreach (var plan in plans)
            {
                var row = previous.TryGetValue(plan.Id, out var existing)
                    ? new ComponentPlanRow(plan, _componentsRoot)
                    {
                        DownloadConsented = existing.DownloadConsented,
                        UserDirectory = existing.UserDirectory,
                        UserDirectoryVerdict = existing.UserDirectoryVerdict,
                        UserDirectoryUsable = existing.UserDirectoryUsable,
                        DownloadFolder = existing.DownloadFolder,
                        IsScanExpanded = existing.IsScanExpanded,
                    }
                    : new ComponentPlanRow(plan, _componentsRoot);
                UpdateDownloadFolderNote(row);
                rows.Add(row);
            }

            RewireRows(rows);
            Rows = rows;

            // The catalog description may still be undecided when every
            // requirement resolved locally - deciding it can touch the
            // network, so it never runs on the UI thread (a synchronous
            // wait there froze the wizard on machines that had
            // PostgreSQL).
            DownloadSourceNote = DescribeDownloadSource(
                await Task.Run(() => _service!.DescribeCatalog()).ConfigureAwait(true));

            PrerequisiteWarning = await CheckPrerequisiteAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Rows = [];
            StatusMessage = "The component overview could not be loaded: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Points the live typed-directory validation at the current rows:
    /// the previous rows are unsubscribed first, so replaced rows stop
    /// probing immediately and nothing leaks across entries.
    /// </summary>
    /// <param name="rows">The rows that are about to become current.</param>
    private void RewireRows(IReadOnlyList<ComponentPlanRow> rows)
    {
        foreach (var old in Rows)
        {
            old.PropertyChanged -= OnRowPropertyChanged;
        }

        foreach (var row in rows)
        {
            row.PropertyChanged -= OnRowPropertyChanged;
            row.PropertyChanged += OnRowPropertyChanged;
        }
    }

    /// <summary>
    /// Turns the service's catalog description into the one sentence a
    /// user needs: downloads never depend on a website being reachable,
    /// because this build carries its own verified list.
    /// </summary>
    /// <param name="description">The catalog description of the service in use.</param>
    /// <returns>The note shown under the step title, or null for nothing.</returns>
    internal static string? DescribeDownloadSource(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var open = description.IndexOf('(');
        var close = open >= 0 ? description.IndexOf(')', open) : -1;
        var details = open >= 0 && close > open
            ? description[(open + 1)..close]
            : description;
        var source = open > 0 ? description[..open].Trim() : description.Trim();
        return $"Downloads use the {source} package list ({details}), " +
            "so they work whenever this machine has internet access.";
    }

    /// <inheritdoc />
    public override string? Validate()
    {
        if (!string.IsNullOrWhiteSpace(PrerequisiteWarning))
        {
            return PrerequisiteWarning;
        }

        var missing = Rows.Where(row => !row.IsSatisfied).Select(row => $"'{row.Id}'").ToList();
        if (missing.Count > 0)
        {
            return "Choose how to provide " + string.Join(", ", missing) +
                ": use what the scan found, tick Download, point at a folder, or import a file.";
        }

        var unusable = Rows.FirstOrDefault(row =>
            !string.IsNullOrWhiteSpace(row.UserDirectory) && !row.UserDirectoryUsable);
        if (unusable is null)
        {
            return null;
        }

        return string.IsNullOrEmpty(unusable.UserDirectoryVerdict)
            ? $"The folder given for '{unusable.Id}' is still being checked; press Check or wait a moment."
            : $"The folder given for '{unusable.Id}' is not usable: {unusable.UserDirectoryVerdict}";
    }

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (var row in Rows)
        {
            row.ResetChoice();
        }
    }

    /// <summary>
    /// Handles a row's typed directory changing: an emptied field clears
    /// the verdict, anything else starts a debounced probe.
    /// </summary>
    /// <param name="sender">The row whose directory changed.</param>
    /// <param name="e">The change.</param>
    private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not ComponentPlanRow row || e.PropertyName != nameof(ComponentPlanRow.UserDirectory))
        {
            return;
        }

        var path = row.UserDirectory?.Trim();
        if (string.IsNullOrEmpty(path))
        {
            row.UserDirectoryVerdict = null;
            row.UserDirectoryUsable = false;
            CancelDirectoryProbe(row.Id);
            return;
        }

        CancelDirectoryProbe(row.Id);
        var cancellation = new CancellationTokenSource();
        if (!_directoryProbes.TryAdd(row.Id, cancellation))
        {
            cancellation.Dispose();
            return;
        }

        // Fire and forget with the cancellation tracked in the map:
        // a probe never outlives the next keystroke that supersedes it.
        _ = ProbeDirectoryAsync(row, path, cancellation, debounce: true);
    }

    /// <summary>
    /// Cancels the pending typed-directory probe of one row. The probe
    /// task owns its source and disposes it; cancelling here only makes
    /// it stop early.
    /// </summary>
    /// <param name="id">The component id whose probe is cancelled.</param>
    private void CancelDirectoryProbe(string id)
    {
        if (_directoryProbes.TryRemove(id, out var cancelled))
        {
            cancelled.Cancel();
        }
    }

    /// <summary>
    /// Probes a directory and reports the verdict on the row. A stale
    /// probe (the user kept typing, or another probe superseded it)
    /// reports nothing; a failed probe states what was looked for,
    /// never just "not usable".
    /// </summary>
    /// <param name="row">The row being validated.</param>
    /// <param name="path">The directory to probe.</param>
    /// <param name="cancellation">Cancels this probe.</param>
    /// <param name="debounce">True to wait the typing pause first; false to probe immediately.</param>
    private async Task ProbeDirectoryAsync(
        ComponentPlanRow row,
        string path,
        CancellationTokenSource cancellation,
        bool debounce)
    {
        try
        {
            if (debounce)
            {
                await Task.Delay(_typedDirectoryDebounce, _timeProvider, cancellation.Token).ConfigureAwait(true);
            }

            if (cancellation.IsCancellationRequested || _service is null)
            {
                return;
            }

            var probe = await _service.ProbePathAsync(row.Id, path, cancellation.Token).ConfigureAwait(true);
            if (cancellation.IsCancellationRequested
                || !ReferenceEquals(_directoryProbes.GetValueOrDefault(row.Id), cancellation)
                || row.UserDirectory?.Trim() != path)
            {
                return;
            }

            if (probe.Usable)
            {
                row.UserDirectoryVerdict = $"Found {probe.Version} at {path}.";
                row.UserDirectoryUsable = true;
            }
            else
            {
                row.UserDirectoryVerdict = $"Not usable: {probe.Message}";
                row.UserDirectoryUsable = false;
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by the next keystroke; nothing to report.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            row.UserDirectoryVerdict = "Not usable: " + ex.Message;
            row.UserDirectoryUsable = false;
        }
        finally
        {
            // The probe owns its source: it leaves the map either here
            // or through CancelDirectoryProbe, and is disposed exactly
            // once, after every use of its token.
            _directoryProbes.TryRemove(new KeyValuePair<string, CancellationTokenSource>(row.Id, cancellation));
            cancellation.Dispose();
        }
    }

    [RelayCommand]
    private async Task RecheckPrerequisitesAsync()
    {
        if (_prerequisiteChecker is null || !Rows.Any(row => row.CanDownload))
        {
            return;
        }

        IsBusy = true;
        try
        {
            PrerequisiteWarning = await CheckPrerequisiteAsync().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Checks the operating-system prerequisites of a download - on
    /// Windows, the Visual C++ Redistributable the PostgreSQL binaries
    /// need - and returns the actionable warning when one is missing.
    /// </summary>
    /// <returns>The warning text, or null when everything needed is present.</returns>
    private async Task<string?> CheckPrerequisiteAsync()
    {
        if (_prerequisiteChecker is null || !Rows.Any(row => row.CanDownload))
        {
            return null;
        }

        var satisfied = await Task.Run(() => _prerequisiteChecker.IsSatisfied(CancellationToken.None))
            .ConfigureAwait(true);
        return satisfied ? null : _prerequisiteChecker.MissingMessage;
    }

    [RelayCommand]
    private async Task UseExistingAsync(ComponentPlanRow row)
    {
        var picked = await _folderPicker
            .PickFolderAsync($"Where is the existing {row.Id} installation? (the folder that contains its binaries)")
            .ConfigureAwait(true);
        if (picked is not null)
        {
            // The picked path is probed immediately - a folder chosen in
            // a dialog needs no typing debounce - and the live validation
            // covers it exactly like a typed path.
            row.UserDirectory = picked;
            row.DownloadConsented = false;
            await ValidateDirectoryNowAsync(row).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task RecheckDirectoryAsync(ComponentPlanRow row)
    {
        if (_service is null || string.IsNullOrWhiteSpace(row.UserDirectory?.Trim()))
        {
            return;
        }

        await ValidateDirectoryNowAsync(row).ConfigureAwait(true);
    }

    /// <summary>
    /// Validates the row's current directory immediately: cancels any
    /// pending debounced probe, probes now, and writes the verdict.
    /// Used by the picker, the Check button and any caller that cannot
    /// wait for the typing pause.
    /// </summary>
    /// <param name="row">The row whose directory is validated.</param>
    private async Task ValidateDirectoryNowAsync(ComponentPlanRow row)
    {
        var path = row.UserDirectory?.Trim();
        if (_service is null || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        CancelDirectoryProbe(row.Id);
        var cancellation = new CancellationTokenSource();
        if (!_directoryProbes.TryAdd(row.Id, cancellation))
        {
            cancellation.Dispose();
            return;
        }

        await ProbeDirectoryAsync(row, path, cancellation, debounce: false).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ChooseDownloadFolderAsync(ComponentPlanRow row)
    {
        var picked = await _folderPicker
            .PickFolderAsync($"Where should the {row.Id} download be unpacked?")
            .ConfigureAwait(true);
        if (picked is not null)
        {
            row.DownloadFolder = picked;
            UpdateDownloadFolderNote(row);
        }
    }

    /// <summary>
    /// Writes the note under the download offer: the folder the archive
    /// unpacks into, the free space there, and the space the download
    /// needs - so the user can see a full disk before it happens.
    /// </summary>
    /// <param name="row">The row whose note is refreshed.</param>
    private void UpdateDownloadFolderNote(ComponentPlanRow row)
    {
        if (!row.CanDownload)
        {
            row.DownloadFolderNote = null;
            return;
        }

        var needed = row.Plan.DownloadSizeBytes is { } bytes ? $" (the download needs about {bytes * 2 / 1_000_000} MB there while it installs)" : string.Empty;
        var free = _storageSpace.GetFreeBytes(row.DownloadFolder);
        row.DownloadFolderNote = free is { } available
            ? $"Unpacks into {row.DownloadFolder} - {available / 1_000_000_000.0:0.#} GB free there{needed}."
            : $"Unpacks into {row.DownloadFolder}{needed}.";
    }

    [RelayCommand]
    private void ToggleScan(ComponentPlanRow row)
    {
        row.IsScanExpanded = !row.IsScanExpanded;
    }

    [RelayCommand]
    private void ToggleImport(ComponentPlanRow row)
    {
        row.IsImporting = !row.IsImporting;
        if (row.IsImporting && string.IsNullOrWhiteSpace(row.ImportVersion) && row.Plan.Version is not null)
        {
            row.ImportVersion = row.Plan.Version;
        }
    }

    [RelayCommand]
    private async Task BrowseImportAsync(ComponentPlanRow row)
    {
        var file = await _folderPicker.PickFileAsync($"Choose the {row.Id} offline bundle (a .zip archive)").ConfigureAwait(true);
        if (file is not null)
        {
            row.ImportPath = file;
        }
    }

    [RelayCommand]
    private async Task ConfirmImportAsync(ComponentPlanRow row)
    {
        if (_service is null || string.IsNullOrWhiteSpace(row.ImportPath) || string.IsNullOrWhiteSpace(row.ImportVersion))
        {
            StatusMessage = "The import needs the bundle path and the version.";
            return;
        }

        var entryPoint = string.IsNullOrWhiteSpace(row.ImportEntryPoint)
            ? "postgres"
            : row.ImportEntryPoint.Trim();

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var status = await _service
                .ImportAsync(row.Id, row.ImportVersion.Trim(), row.ImportPath.Trim(), entryPoint, CancellationToken.None)
                .ConfigureAwait(true);
            if (status.IsUsable)
            {
                row.IsImporting = false;
                await OnEnteredAsync().ConfigureAwait(true);
                StatusMessage = $"Imported {row.Id} {row.ImportVersion.Trim()}.";
            }
            else
            {
                StatusMessage = status.Message;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusMessage = "The import failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ToggleAdvanced(ComponentPlanRow row)
    {
        row.IsAdvancedOpen = !row.IsAdvancedOpen;
        if (row.IsAdvancedOpen && string.IsNullOrWhiteSpace(row.AdvancedVersion) && row.Plan.Version is not null)
        {
            row.AdvancedVersion = row.Plan.Version;
        }
    }

    [RelayCommand]
    private async Task ConfirmAdvancedAsync(ComponentPlanRow row)
    {
        if (_service is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(row.AdvancedUrl) || string.IsNullOrWhiteSpace(row.AdvancedSha256))
        {
            StatusMessage = "The advanced import needs the download address and its SHA-256.";
            return;
        }

        if (string.IsNullOrWhiteSpace(row.AdvancedVersion))
        {
            StatusMessage = "The advanced import needs the version the archive holds.";
            return;
        }

        var entryPoint = string.IsNullOrWhiteSpace(row.AdvancedEntryPoint)
            ? "postgres"
            : row.AdvancedEntryPoint.Trim();

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var status = await _service
                .ImportFromUrlAsync(
                    row.Id,
                    row.AdvancedVersion.Trim(),
                    row.AdvancedUrl.Trim(),
                    row.AdvancedSha256.Trim(),
                    entryPoint,
                    CancellationToken.None)
                .ConfigureAwait(true);
            if (status.IsUsable)
            {
                row.IsAdvancedOpen = false;
                await OnEnteredAsync().ConfigureAwait(true);
                StatusMessage = $"Downloaded and verified {row.Id} {row.AdvancedVersion.Trim()} from the address you entered.";
            }
            else
            {
                StatusMessage = status.Message;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusMessage = "The download failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ClearChoice(ComponentPlanRow row)
    {
        row.ResetChoice();
    }
}
