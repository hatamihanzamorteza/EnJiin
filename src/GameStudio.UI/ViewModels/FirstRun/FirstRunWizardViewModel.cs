using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// How the wizard was opened: on a real first run, or from the failure
/// flow when a required component became unavailable.
/// </summary>
public enum FirstRunEntryKind
{
    /// <summary>No settings exist yet; the full flow runs.</summary>
    FirstRun,

    /// <summary>Something the app needs is missing or broken; the same screens offer the alternatives.</summary>
    Recovery,
}

/// <summary>
/// The first-run setup wizard: Welcome -> Storage locations ->
/// Components (with explicit consent before any download) -> Database
/// mode -> Provisioning. It replaces the silent application of default
/// folders, and the same screens open from the failure flow whenever a
/// required component becomes unavailable. The confirmed choices are
/// persisted through the bootstrap pointer, the settings file and the
/// secret store, so the app and the command line honour them on every
/// later launch. <c>--first-run --accept-defaults</c> keeps skipping
/// the wizard; it counts as explicit consent.
/// </summary>
public sealed partial class FirstRunWizardViewModel : ViewModelBase
{
    private readonly AppSettings _currentSettings;
    private readonly Func<string, ISettingsService> _settingsFactory;
    private readonly Func<string, ISecretStore> _secretStoreFactory;
    private readonly TimeProvider _timeProvider;
    private ResolvedStorage _storage;
    private readonly TaskCompletionSource<FirstRunOutcome?> _completion = new();

    /// <summary>
    /// Initializes the wizard with its steps and persistence factories.
    /// </summary>
    /// <param name="entry">How the wizard was opened.</param>
    /// <param name="currentSettings">The settings as currently loaded.</param>
    /// <param name="storage">The storage as resolved by the startup pipeline.</param>
    /// <param name="settingsFactory">Builds the settings service for a state root.</param>
    /// <param name="secretStoreFactory">Builds the secret store for a state root.</param>
    /// <param name="welcome">The welcome step.</param>
    /// <param name="storageStep">The storage step.</param>
    /// <param name="components">The components step.</param>
    /// <param name="database">The database step.</param>
    /// <param name="provisioning">The provisioning step.</param>
    /// <param name="timeProvider">The clock for consent timestamps; defaults to the system clock.</param>
    public FirstRunWizardViewModel(
        FirstRunEntryKind entry,
        AppSettings currentSettings,
        ResolvedStorage storage,
        Func<string, ISettingsService> settingsFactory,
        Func<string, ISecretStore> secretStoreFactory,
        WelcomeStepViewModel welcome,
        StorageStepViewModel storageStep,
        ComponentsStepViewModel components,
        DatabaseStepViewModel database,
        ProvisioningStepViewModel provisioning,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(currentSettings);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(settingsFactory);
        ArgumentNullException.ThrowIfNull(secretStoreFactory);

        Entry = entry;
        Title = entry == FirstRunEntryKind.FirstRun ? "Set up EnJiin" : "EnJiin needs setup";
        _currentSettings = currentSettings;
        _storage = storage;
        _settingsFactory = settingsFactory;
        _secretStoreFactory = secretStoreFactory;
        _timeProvider = timeProvider ?? TimeProvider.System;

        Welcome = welcome;
        Storage = storageStep;
        Components = components;
        Database = database;
        Provisioning = provisioning;
        Steps = [welcome, storageStep, components, database, provisioning];
        CurrentStep = welcome;

        // The navigation buttons follow the provisioning state; without
        // this the commands would not refresh their CanExecute.
        provisioning.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not (nameof(ProvisioningStepViewModel.IsRunning)
                or nameof(ProvisioningStepViewModel.IsCompleted)))
            {
                return;
            }

            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoNext));
            NextCommand.NotifyCanExecuteChanged();
            BackCommand.NotifyCanExecuteChanged();
            FinishCommand.NotifyCanExecuteChanged();
            RetryProvisioningCommand.NotifyCanExecuteChanged();
        };

        if (entry == FirstRunEntryKind.Recovery)
        {
            Components.ErrorContext = currentSettings.DatabaseMode == DatabaseMode.External
                ? null
                : "A component EnJiin needs is not available. The choices below repair it; nothing you have is touched.";
        }

        GoToStep(entry == FirstRunEntryKind.Recovery ? ComponentsIndex : 0);
    }

    private const int ComponentsIndex = 2;
    private const int DatabaseIndex = 3;
    private const int ProvisioningIndex = 4;

    /// <summary>Gets the entry kind.</summary>
    public FirstRunEntryKind Entry { get; }

    /// <inheritdoc />
    public override string Title { get; }

    /// <summary>Gets the welcome step.</summary>
    public WelcomeStepViewModel Welcome { get; }

    /// <summary>Gets the storage step.</summary>
    public StorageStepViewModel Storage { get; }

    /// <summary>Gets the components step.</summary>
    public ComponentsStepViewModel Components { get; }

    /// <summary>Gets the database step.</summary>
    public DatabaseStepViewModel Database { get; }

    /// <summary>Gets the provisioning step.</summary>
    public ProvisioningStepViewModel Provisioning { get; }

    /// <summary>Gets the wizard's steps.</summary>
    public IReadOnlyList<WizardStepViewModelBase> Steps { get; }

    /// <summary>Gets the current step.</summary>
    [ObservableProperty]
    private WizardStepViewModelBase _currentStep;

    /// <summary>Gets the index of the current step.</summary>
    [ObservableProperty]
    private int _currentIndex;

    /// <summary>
    /// Gets the task that completes with the provisioning outcome when
    /// the user finishes, or null when the user exits the wizard.
    /// </summary>
    public Task<FirstRunOutcome?> Completion => _completion.Task;

    /// <summary>Gets whether the last step is the current one.</summary>
    public bool IsLastStep => CurrentIndex == Steps.Count - 1;

    /// <summary>Gets whether the user can go back.</summary>
    public bool CanGoBack => CurrentIndex > 0 && !Provisioning.IsRunning;

    /// <summary>Gets the heading of the failure that opened the wizard in recovery mode, when any.</summary>
    [ObservableProperty]
    private string? _recoveryHeading;

    /// <summary>Gets the plain-language failure message of the recovery entry, when any.</summary>
    [ObservableProperty]
    private string? _recoveryMessage;

    /// <summary>Gets the redacted diagnostics of the recovery entry, when any.</summary>
    [ObservableProperty]
    private string _recoveryDiagnostics = string.Empty;

    /// <summary>Gets or sets a value indicating whether the recovery diagnostics are expanded.</summary>
    [ObservableProperty]
    private bool _showRecoveryDiagnostics;

    /// <summary>
    /// Gets or sets the directory containing the log files, for the
    /// recovery banner's open-logs button; set by the host when the
    /// wizard is built.
    /// </summary>
    public string? LogDirectory { get; set; }

    /// <summary>Gets whether the user can go forward.</summary>
    public bool CanGoNext => CurrentIndex < Steps.Count - 1 && !Provisioning.IsRunning;

    /// <summary>Gets the step progress text.</summary>
    public string StepProgress => $"Step {CurrentIndex + 1} of {Steps.Count}";

    private FirstRunChoices? _pendingChoices;

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync()
    {
        var error = await CurrentStep.ValidateAsync().ConfigureAwait(true);
        if (error is not null)
        {
            StatusMessage = error;
            return;
        }

        if (CurrentStep == Storage)
        {
            _storage = Storage.Apply();
            GoToStep(CurrentIndex + 1);
            return;
        }

        if (CurrentStep == Database)
        {
            IsBusy = true;
            try
            {
                _pendingChoices = await PersistChoicesAsync().ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                StatusMessage = "The choices could not be saved: " + ex.Message;
                return;
            }
            finally
            {
                IsBusy = false;
            }

            GoToStep(CurrentIndex + 1);
            return;
        }

        GoToStep(CurrentIndex + 1);
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        GoToStep(CurrentIndex - 1);
    }

    private bool CanFinish => Provisioning.IsCompleted;

    [RelayCommand(CanExecute = nameof(CanFinish))]
    private void Finish()
    {
        if (_completion.TrySetResult(Provisioning.Outcome))
        {
            CloseRequested?.Invoke(this, true);
        }
    }

    private bool CanExit => !Provisioning.IsRunning;

    [RelayCommand(CanExecute = nameof(CanExit))]
    private void Exit()
    {
        if (_completion.TrySetResult(null))
        {
            CloseRequested?.Invoke(this, false);
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void RetryProvisioning()
    {
        if (_pendingChoices is not null)
        {
            _ = Provisioning.RunAsync(_pendingChoices);
        }
    }

    [RelayCommand]
    private void CancelProvisioning()
    {
        Provisioning.CancelProvisioning();
    }

    /// <summary>
    /// Occurs when the user finished or exited; the window closes with
    /// the result.
    /// </summary>
    public event EventHandler<bool>? CloseRequested;

    /// <summary>
    /// Shows the failure that opened the wizard in recovery mode: the
    /// stopped-at step, the message and the redacted diagnostics stay
    /// visible above every step until provisioning succeeds.
    /// </summary>
    /// <param name="failedStep">The display name of the step that failed.</param>
    /// <param name="message">The plain-language failure message.</param>
    /// <param name="diagnostics">The redacted diagnostics text.</param>
    public void ShowRecoveryFailure(string failedStep, string message, string diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failedStep);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(diagnostics);

        RecoveryHeading = $"EnJiin stopped at: {failedStep}";
        RecoveryMessage = message;
        RecoveryDiagnostics = diagnostics;
    }

    /// <summary>
    /// Notifies the view model that its window closed, so a close
    /// without the finish button completes as an exit.
    /// </summary>
    public void WindowClosed()
    {
        _completion.TrySetResult(null);
    }

    private async Task<FirstRunChoices> PersistChoicesAsync()
    {
        Components.DatabaseMode = Database.SelectedMode;
        var updated = _currentSettings with
        {
            DatabaseMode = Database.SelectedMode,
            WorkspaceRoot = _storage.WorkspaceRoot,
            FirstRunCompleted = true,
            ComponentConsents = CollectStandingConsents(),
        };

        var settingsService = _settingsFactory(_storage.StateRoot);
        var secretStore = _secretStoreFactory(_storage.StateRoot);

        // The chosen directories carry every row (blank = no choice), and
        // a download pointed at the user's own folder records that folder
        // as the component's location: the download during provisioning
        // unpacks it there, and later launches find it as a remembered
        // location.
        var chosenDirectories = new Dictionary<string, string>(Components.ChosenDirectories, StringComparer.Ordinal);
        foreach (var (id, folder) in Components.DownloadFolders)
        {
            chosenDirectories[id] = folder;
        }

        await DatabaseChoicePersister.SaveAsync(
            settingsService,
            secretStore,
            updated,
            Database.SelectedMode,
            Database.ExternalConnectionString,
            chosenDirectories).ConfigureAwait(true);

        // Downloads the user pointed at their own folder are installed
        // there during provisioning and recorded as that component's
        // location; everything else downloads into the managed store.
        var downloadFolders = Components.DownloadFolders;
        var external = Database.ExternalConnectionString.Trim();
        return new FirstRunChoices(
            _storage,
            settingsService.Load(),
            external.Length == 0 ? null : external,
            downloadFolders.Count > 0 ? downloadFolders : null);
    }

    /// <summary>
    /// The standing consents the user's ticked download boxes translate
    /// into: one record per component that was approved for download,
    /// carrying the major version and the exact approved size. Later
    /// launches may download the same component again - same major, no
    /// more bytes - without asking; anything else reopens this step.
    /// </summary>
    /// <returns>Consent records by component id, or null when nothing was approved.</returns>
    private IReadOnlyDictionary<string, ComponentConsent>? CollectStandingConsents()
    {
        Dictionary<string, ComponentConsent>? consents = null;
        foreach (var row in Components.Rows)
        {
            if (!row.DownloadConsented
                || row.Plan.DownloadSizeBytes is not { } size
                || string.IsNullOrWhiteSpace(row.Plan.Version)
                || !TryParseMajor(row.Plan.Version, out var major))
            {
                continue;
            }

            consents ??= new Dictionary<string, ComponentConsent>(StringComparer.Ordinal);
            consents[row.Id] = new ComponentConsent(
                major,
                size,
                _timeProvider.GetUtcNow().ToString("O"));
        }

        return consents;
    }

    private static bool TryParseMajor(string version, out int major)
    {
        var dot = version.IndexOf('.');
        var head = dot < 0 ? version : version[..dot];
        return int.TryParse(head, out major) && major > 0;
    }

    private void GoToStep(int index)
    {
        CurrentIndex = index;
        for (var i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsCurrent = i == index;
        }

        var step = Steps[index];
        if (step == Components)
        {
            // The plan follows the database mode the user last chose and
            // the components root the storage step confirmed; going back
            // and changing either refreshes the rows on return.
            Components.DatabaseMode = Database.SelectedMode;
            Components.SetComponentsRoot(_storage.ComponentsRoot);
        }

        StatusMessage = string.Empty;
        CurrentStep = step;

        if (step == Provisioning && _pendingChoices is not null)
        {
            Provisioning.RunAsync(_pendingChoices);
        }
        else
        {
            // The step's own task is tracked so hosts and tests can
            // await the data being ready; failures inside the step are
            // reported through its status, never thrown.
            step.EnteredCompletion = step.OnEnteredAsync();
        }
    }

    partial void OnCurrentIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(StepProgress));
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
    }
}
