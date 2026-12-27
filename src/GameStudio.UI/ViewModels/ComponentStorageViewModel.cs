using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One row of the storage table: a component version on this machine,
/// where it lives, how large it is, and what can be done with it.
/// </summary>
public sealed partial class ComponentRowViewModel : ObservableObject
{
    /// <summary>
    /// Initializes the row.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The installed version.</param>
    /// <param name="origin">Where the component comes from.</param>
    /// <param name="path">The install root directory.</param>
    /// <param name="sizeText">The on-disk size, formatted.</param>
    public ComponentRowViewModel(string id, string version, ComponentOrigin origin, string path, string sizeText)
    {
        Id = id;
        Version = version;
        Origin = origin;
        Path = path;
        SizeText = sizeText;
    }

    /// <summary>Gets the component identifier.</summary>
    public string Id { get; }

    /// <summary>Gets the installed version.</summary>
    public string Version { get; }

    /// <summary>Gets where the component comes from.</summary>
    public ComponentOrigin Origin { get; }

    /// <summary>Gets the install root directory.</summary>
    public string Path { get; }

    /// <summary>Gets the on-disk size, formatted.</summary>
    public string SizeText { get; }

    /// <summary>Gets where the component comes from, in plain language.</summary>
    public string OriginText => Origin switch
    {
        ComponentOrigin.Managed => "Managed by EnJiin",
        ComponentOrigin.External => "External installation",
        ComponentOrigin.Bundled => "Bundled with EnJiin",
        _ => Origin.ToString(),
    };

    /// <summary>
    /// Gets a value indicating whether this row offers the managed-copy
    /// operations. An external installation belongs to its installer;
    /// EnJiin never modifies an installation it did not create (R5) -
    /// it can only stop pointing at it.
    /// </summary>
    public bool IsManaged => Origin == ComponentOrigin.Managed;

    /// <summary>Gets or sets the per-row status text of the last action.</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;
}

/// <summary>
/// The storage page of the settings: the table of components this build
/// knows about - managed installs and discovered installations - with
/// the actions on each. Verify runs the health check; Repair and
/// Re-download remove the managed copy and reconcile it back from the
/// catalog (the button is the explicit consent); Relocate copies a
/// managed component to a folder the user chooses, verifies the copy,
/// and only then switches the pointer - rolling back on any failure,
/// never touching the workspace; Remove deletes a managed copy (an
/// external row can only be un-pointed). No logic lives in the view,
/// and the file operations go through a port with fakes in tests.
/// </summary>
public sealed partial class ComponentStorageViewModel : ViewModelBase
{
    private readonly Func<IComponentService> _serviceFactory;
    private readonly ISettingsService _settingsService;
    private readonly IFolderPicker _folderPicker;
    private readonly IDialogService _dialogs;
    private readonly IComponentFileOperations _files;

    /// <summary>
    /// Initializes the storage page.
    /// </summary>
    /// <param name="serviceFactory">Builds the component service against the current roots.</param>
    /// <param name="settingsService">Persists the component paths the Relocate command switches.</param>
    /// <param name="folderPicker">The folder picker for the Relocate target.</param>
    /// <param name="dialogs">The confirmation dialogs.</param>
    /// <param name="files">The file operations the Relocate flow performs.</param>
    public ComponentStorageViewModel(
        Func<IComponentService> serviceFactory,
        ISettingsService settingsService,
        IFolderPicker folderPicker,
        IDialogService dialogs,
        IComponentFileOperations files)
    {
        _serviceFactory = serviceFactory ?? throw new ArgumentNullException(nameof(serviceFactory));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _folderPicker = folderPicker ?? throw new ArgumentNullException(nameof(folderPicker));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Storage";

    /// <summary>Gets the table rows.</summary>
    public ObservableCollection<ComponentRowViewModel> Rows { get; } = [];

    /// <summary>
    /// Gets or sets the database mode new reconciliations run for
    /// (Repair and Re-download re-acquire what this mode needs).
    /// </summary>
    public DatabaseMode DatabaseMode { get; set; } = DatabaseMode.Managed;

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            var service = _serviceFactory();

            // Managed installs plus the discovered installations, keyed
            // by id: the discovered one is what the app would use today.
            var rows = new Dictionary<string, ComponentRowViewModel>(StringComparer.Ordinal);
            foreach (var installed in service.ListInstalled())
            {
                if (installed.Path is { } installPath && _files.DirectoryExists(installPath))
                {
                    rows[installed.Id] = new ComponentRowViewModel(
                        installed.Id,
                        installed.Version ?? string.Empty,
                        ComponentOrigin.Managed,
                        installPath,
                        FormatSize(_files.DirectorySize(installPath)));
                }
            }

            foreach (var plan in await service.PlanAsync(DatabaseMode, cancellationToken).ConfigureAwait(true))
            {
                if (plan.State == ComponentPlanState.FoundExisting
                    && plan.Origin == ComponentOrigin.External
                    && plan.Path is not null
                    && !rows.ContainsKey(plan.Id))
                {
                    rows[plan.Id] = new ComponentRowViewModel(
                        plan.Id,
                        plan.Version ?? string.Empty,
                        ComponentOrigin.External,
                        plan.Path,
                        FormatSize(_files.DirectorySize(plan.Path)));
                }
            }

            Rows.Clear();
            foreach (var row in rows.Values.OrderBy(row => row.Id, StringComparer.Ordinal))
            {
                Rows.Add(row);
            }

            StatusMessage = Rows.Count == 0
                ? "No components are installed on this machine yet."
                : string.Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StatusMessage = "The component list could not be loaded: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task VerifyAsync(ComponentRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        row.StatusText = "Checking...";
        try
        {
            var healthy = await _serviceFactory().VerifyAsync(row.Id).ConfigureAwait(true);
            row.StatusText = healthy ? "Healthy" : "Failed the health check";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            row.StatusText = "The check failed: " + ex.Message;
        }
    }

    [RelayCommand]
    private Task RepairAsync(ComponentRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return ReacquireAsync(row, "Repair re-downloads the component from the catalog. Continue?");
    }

    [RelayCommand]
    private Task RedownloadAsync(ComponentRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return ReacquireAsync(row, "Re-download replaces this copy with a fresh one from the catalog. Continue?");
    }

    private async Task ReacquireAsync(ComponentRowViewModel row, string question)
    {
        if (!row.IsManaged)
        {
            // An external installation is never modified; only the
            // pointer can be dropped (Remove).
            row.StatusText = "An external installation is never modified by EnJiin.";
            return;
        }

        if (!await _dialogs.ConfirmAsync("Component storage", question).ConfigureAwait(true))
        {
            return;
        }

        IsBusy = true;
        StatusMessage = $"Re-downloading {row.Id} {row.Version}...";
        try
        {
            var service = _serviceFactory();
            service.RemoveFromStore(row.Id, row.Version);

            // The button is the explicit consent for exactly this
            // re-download; reconciliation re-acquires what is missing.
            var statuses = await service.ReconcileAsync(
                DatabaseMode,
                CancellationToken.None,
                new ComponentReconcileOptions(DownloadExplicitlyRequested: true)).ConfigureAwait(true);

            var status = statuses.FirstOrDefault(candidate => candidate.Id == row.Id);
            row.StatusText = status?.IsUsable == true
                ? $"Replaced with {status.Version}."
                : "The re-download failed: " + (status?.Message ?? "no status was reported.");

            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            row.StatusText = "The re-download failed: " + ex.Message;
        }
        finally
        {
            StatusMessage = string.Empty;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RelocateAsync(ComponentRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (!row.IsManaged)
        {
            row.StatusText = "An external installation is never moved by EnJiin.";
            return;
        }

        var target = await _folderPicker
            .PickFolderAsync($"Where should the {row.Id} {row.Version} copy live?")
            .ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        // The workspace is never touched unasked: relocating into it is
        // refused outright.
        var settings = _settingsService.Load();
        if (!string.IsNullOrWhiteSpace(settings.WorkspaceRoot)
            && IsInside(target, settings.WorkspaceRoot))
        {
            row.StatusText = "The copy cannot live inside the projects workspace.";
            return;
        }

        IsBusy = true;
        try
        {
            var destination = Path.Combine(target.Trim(), row.Id);
            if (_files.DirectoryExists(destination))
            {
                row.StatusText = $"'{destination}' already exists; choose an empty folder.";
                return;
            }

            // Copy, verify, then switch the pointer; any failure rolls
            // back to the untouched original.
            StatusMessage = $"Copying {row.Id} {row.Version}...";
            _files.CopyTree(row.Path, destination);
            var (expectedFiles, expectedBytes) = _files.CountTree(row.Path);
            var (actualFiles, actualBytes) = _files.CountTree(destination);
            if (expectedFiles != actualFiles || expectedBytes != actualBytes)
            {
                _files.DeleteDirectory(destination);
                row.StatusText =
                    $"The copy was not verified and was discarded: it holds {actualFiles} file(s), " +
                    $"{actualBytes} bytes; the original holds {expectedFiles}, {expectedBytes}.";
                return;
            }

            // The pointer switch: the chosen directory becomes the
            // component's user path, which resolution consults before
            // the managed store.
            var updatedPaths = new Dictionary<string, string>(
                settings.ComponentPaths ?? new Dictionary<string, string>(), StringComparer.Ordinal)
            {
                [row.Id] = destination,
            };
            _settingsService.Save(settings with { ComponentPaths = updatedPaths });

            row.StatusText = $"Relocated to {destination}; the original stays until removed.";
            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            row.StatusText = "The relocation failed: " + ex.Message;
        }
        finally
        {
            StatusMessage = string.Empty;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RemoveAsync(ComponentRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (!row.IsManaged)
        {
            // An external row's Remove drops the user-chosen pointer;
            // the installation's files belong to whoever installed them.
            if (!await _dialogs.ConfirmAsync(
                    "Component storage",
                    $"Stop using the existing {row.Id} at '{row.Path}'? Its files are never deleted.").ConfigureAwait(true))
            {
                return;
            }

            var settings = _settingsService.Load();
            if (settings.ComponentPaths?.TryGetValue(row.Id, out var chosen) == true
                && string.Equals(chosen, row.Path, StringComparison.OrdinalIgnoreCase))
            {
                var without = new Dictionary<string, string>(settings.ComponentPaths, StringComparer.Ordinal);
                without.Remove(row.Id);
                _settingsService.Save(settings with
                {
                    ComponentPaths = without.Count == 0 ? null : without,
                });
            }

            row.StatusText = "EnJiin no longer points at this installation.";
            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
            return;
        }

        if (!await _dialogs.ConfirmAsync(
                "Component storage",
                $"Delete the managed {row.Id} {row.Version} copy? It is re-downloaded when needed again.").ConfigureAwait(true))
        {
            return;
        }

        IsBusy = true;
        try
        {
            _serviceFactory().RemoveFromStore(row.Id, row.Version);
            row.StatusText = "Removed.";
            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            row.StatusText = "The removal failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static bool IsInside(string path, string root)
    {
        var full = Path.GetFullPath(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var rootFull = Path.GetFullPath(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatSize(long? bytes)
    {
        return bytes is null
            ? "unknown"
            : bytes >= 1_000_000_000
                ? $"{bytes / 1_000_000_000.0:0.#} GB"
                : bytes >= 1_000_000
                    ? $"{bytes / 1_000_000.0:0.#} MB"
                    : $"{bytes / 1000.0:0.#} KB";
    }
}
