using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// The components step: one row per required component - found
/// existing, will download (with the exact size from the catalog), or
/// not needed in this configuration - with explicit consent before
/// any byte is downloaded. When nothing can be downloaded (offline,
/// private repository) the rows say so plainly and the alternatives -
/// using an existing installation or importing an offline bundle -
/// stay available.
/// </summary>
public sealed partial class ComponentsStepViewModel : WizardStepViewModelBase
{
    private readonly Func<string, IComponentService> _serviceFactory;
    private readonly IFolderPicker _folderPicker;
    private IComponentService? _service;
    private string _componentsRoot;
    private string _builtRoot = string.Empty;

    /// <summary>
    /// Initializes the step with the service factory and the initially
    /// resolved components root.
    /// </summary>
    /// <param name="serviceFactory">Builds the component service for a components root.</param>
    /// <param name="folderPicker">The folder and file picker.</param>
    /// <param name="initialComponentsRoot">The components root the startup pipeline resolved.</param>
    public ComponentsStepViewModel(
        Func<string, IComponentService> serviceFactory,
        IFolderPicker folderPicker,
        string initialComponentsRoot)
    {
        _serviceFactory = serviceFactory ?? throw new ArgumentNullException(nameof(serviceFactory));
        _folderPicker = folderPicker ?? throw new ArgumentNullException(nameof(folderPicker));
        ArgumentException.ThrowIfNullOrWhiteSpace(initialComponentsRoot);
        _componentsRoot = initialComponentsRoot;
        _rows = [];
    }

    /// <inheritdoc />
    public override string StepTitle => "Components";

    /// <summary>Gets or sets the database mode the plan is shown for.</summary>
    public DatabaseMode DatabaseMode { get; set; } = DatabaseMode.Managed;

    /// <summary>Gets the rows - one per required component.</summary>
    [ObservableProperty]
    private IReadOnlyList<ComponentPlanRow> _rows;

    /// <summary>Gets or sets the failure context shown at the top in recovery mode, if any.</summary>
    [ObservableProperty]
    private string? _errorContext;

    /// <summary>
    /// Gets the user-chosen component directories by id, ready for the
    /// settings file.
    /// </summary>
    public IReadOnlyDictionary<string, string> ChosenDirectories =>
        Rows
            .Where(row => !string.IsNullOrWhiteSpace(row.UserDirectory))
            .ToDictionary(row => row.Id, row => row.UserDirectory!.Trim(), StringComparer.Ordinal);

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
            Rows = plans
                .Select(plan => previous.TryGetValue(plan.Id, out var existing) && existing.Plan.State == plan.State
                    ? new ComponentPlanRow(plan)
                    {
                        DownloadConsented = existing.DownloadConsented,
                        UserDirectory = existing.UserDirectory,
                    }
                    : new ComponentPlanRow(plan))
                .ToList();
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

    /// <inheritdoc />
    public override string? Validate()
    {
        var missing = Rows.Where(row => !row.IsSatisfied).Select(row => $"'{row.Id}'").ToList();
        return missing.Count == 0
            ? null
            : $"Choose how to provide {string.Join(", ", missing)}: tick Download, point at an existing installation, or import a bundle.";
    }

    /// <inheritdoc />
    public override void Reset()
    {
        foreach (var row in Rows)
        {
            row.ResetChoice();
        }
    }

    [RelayCommand]
    private async Task UseExistingAsync(ComponentPlanRow row)
    {
        var picked = await _folderPicker
            .PickFolderAsync($"Where is the existing {row.Id} installation? (the folder that contains its binaries)")
            .ConfigureAwait(true);
        if (picked is not null)
        {
            row.UserDirectory = picked;
            row.DownloadConsented = false;
        }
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
    private void ClearChoice(ComponentPlanRow row)
    {
        row.ResetChoice();
    }
}
