using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// The storage step: where EnJiin keeps its state, its components and
/// the generated projects. The defaults are pre-filled from the
/// operating system's user folders; "Change..." opens the folder
/// picker, and every candidate location is checked (writable, not
/// inside the application folder, enough free space) with plain
/// warnings for slow or risky choices. The confirmed locations are
/// written to the bootstrap pointer so both the app and the command
/// line honour them on every later launch.
/// </summary>
public sealed partial class StorageStepViewModel : WizardStepViewModelBase
{
    private const long StateMinimumBytes = 500L * 1000 * 1000;
    private const long ComponentsMinimumBytes = 2_000L * 1000 * 1000;
    private const long WorkspaceMinimumBytes = 500L * 1000 * 1000;

    private readonly IFolderPicker _folderPicker;
    private readonly IStorageLocationValidator _validator;
    private readonly string _appBaseDirectory;
    private readonly ResolvedStorage _current;

    /// <summary>
    /// Initializes the step with the resolved defaults.
    /// </summary>
    /// <param name="current">The storage as resolved by the startup pipeline.</param>
    /// <param name="folderPicker">The folder picker.</param>
    /// <param name="validator">The location validator.</param>
    /// <param name="appBaseDirectory">The application's own folder, which storage must not live in.</param>
    public StorageStepViewModel(
        ResolvedStorage current,
        IFolderPicker folderPicker,
        IStorageLocationValidator validator,
        string appBaseDirectory)
    {
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _folderPicker = folderPicker ?? throw new ArgumentNullException(nameof(folderPicker));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _appBaseDirectory = appBaseDirectory ?? throw new ArgumentNullException(nameof(appBaseDirectory));
        _stateRoot = current.StateRoot;
        _componentsRoot = current.ComponentsRoot;
        _workspaceRoot = current.WorkspaceRoot;
        _warnings = [];
    }

    /// <inheritdoc />
    public override string StepTitle => "Storage locations";

    /// <summary>Gets or sets the state directory (settings, logs, credentials, the managed database).</summary>
    [ObservableProperty]
    private string _stateRoot;

    /// <summary>Gets or sets the components directory (the managed component store).</summary>
    [ObservableProperty]
    private string _componentsRoot;

    /// <summary>Gets or sets the workspace directory (the generated projects).</summary>
    [ObservableProperty]
    private string _workspaceRoot;

    /// <summary>Gets the warnings of the last validation, shown but not blocking.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _warnings;

    /// <summary>Gets whether the last validation produced warnings.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    partial void OnWarningsChanged(IReadOnlyList<string> value)
    {
        OnPropertyChanged(nameof(HasWarnings));
    }

    /// <summary>
    /// Gets whether any location was changed from the resolved default.
    /// </summary>
    public bool ChangedFromDefault =>
        !string.Equals(StateRoot, _current.StateRoot, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(ComponentsRoot, _current.ComponentsRoot, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(WorkspaceRoot, _current.WorkspaceRoot, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override string? Validate()
    {
        Warnings = [];
        var errors = new List<string>();
        var warnings = new List<string>();

        ValidateLocation(StateRoot, "State", StateMinimumBytes, errors, warnings);
        ValidateLocation(ComponentsRoot, "Components", ComponentsMinimumBytes, errors, warnings);
        ValidateLocation(WorkspaceRoot, "Projects", WorkspaceMinimumBytes, errors, warnings);

        Warnings = warnings;
        return errors.Count == 0 ? null : string.Join(" ", errors);
    }

    /// <summary>
    /// Persists the confirmed locations: the bootstrap pointer is
    /// written and the directories are created, so every later launch -
    /// the app and the command line - resolves the same roots.
    /// </summary>
    /// <returns>The storage as now resolved.</returns>
    public ResolvedStorage Apply()
    {
        var stateRoot = Path.GetFullPath(StateRoot.Trim());
        var componentsRoot = Path.GetFullPath(ComponentsRoot.Trim());
        var workspaceRoot = Path.GetFullPath(WorkspaceRoot.Trim());

        Directory.CreateDirectory(stateRoot);
        Directory.CreateDirectory(componentsRoot);
        Directory.CreateDirectory(workspaceRoot);

        new BootstrapState(
            BootstrapState.CurrentSchemaVersion,
            stateRoot,
            componentsRoot,
            workspaceRoot).Save(_current.AnchorDirectory);

        return new ResolvedStorage(
            _current.AnchorDirectory,
            stateRoot,
            componentsRoot,
            workspaceRoot,
            StorageSource.Bootstrap,
            StorageSource.Bootstrap,
            StorageSource.Bootstrap);
    }

    private void ValidateLocation(
        string path,
        string title,
        long minimumBytes,
        List<string> errors,
        List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
        {
            errors.Add($"The {title} location must be an absolute folder path.");
            return;
        }

        var assessment = _validator.Assess(path, minimumBytes, _appBaseDirectory);
        if (!assessment.IsWritable)
        {
            errors.Add($"The {title} location '{assessment.Path}' is not writable.");
        }

        if (assessment.IsInsideAppFolder)
        {
            errors.Add($"The {title} location must not be inside the application folder; an update would destroy it.");
        }

        if (!assessment.HasEnoughFreeSpace)
        {
            errors.Add($"The {title} location has {assessment.FreeBytes / 1_000_000_000.0:0.#} GB free, but at least {minimumBytes / 1_000_000_000.0:0.#} GB is expected.");
        }

        if (assessment.IsNetworkPath)
        {
            warnings.Add($"The {title} location is on a network share; EnJiin will not be able to use it while offline.");
        }

        if (assessment.IsVeryLongPath)
        {
            warnings.Add($"The {title} location path is very long, which some tools still refuse; a shorter path is safer.");
        }
    }

    [RelayCommand]
    private async Task ChangeStateRootAsync()
    {
        var picked = await _folderPicker.PickFolderAsync("Where should EnJiin keep its state (settings, logs, credentials)?").ConfigureAwait(true);
        if (picked is not null)
        {
            StateRoot = picked;
        }
    }

    [RelayCommand]
    private async Task ChangeComponentsRootAsync()
    {
        var picked = await _folderPicker.PickFolderAsync("Where should EnJiin keep downloaded components?").ConfigureAwait(true);
        if (picked is not null)
        {
            ComponentsRoot = picked;
        }
    }

    [RelayCommand]
    private async Task ChangeWorkspaceRootAsync()
    {
        var picked = await _folderPicker.PickFolderAsync("Where should EnJiin generate your game projects?").ConfigureAwait(true);
        if (picked is not null)
        {
            WorkspaceRoot = picked;
        }
    }
}
