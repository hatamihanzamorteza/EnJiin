using CommunityToolkit.Mvvm.ComponentModel;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// The provisioning step: runs everything the application needs with
/// the confirmed choices - component reconciliation, the database and
/// the migrations - showing one line of progress per step. The user
/// can cancel while it runs, retry after a failure (also after going
/// back and changing the choices), and read the full redacted
/// diagnostics of any failure.
/// </summary>
public sealed partial class ProvisioningStepViewModel : WizardStepViewModelBase
{
    private readonly IFirstRunProvisioner _provisioner;
    private CancellationTokenSource? _cancellation;

    /// <summary>
    /// Initializes the step with the provisioner.
    /// </summary>
    /// <param name="provisioner">Runs the post-confirmation setup.</param>
    public ProvisioningStepViewModel(IFirstRunProvisioner provisioner)
    {
        _provisioner = provisioner ?? throw new ArgumentNullException(nameof(provisioner));
        _progressLines = [];
        _progress = new Progress<string>(line =>
        {
            CurrentActivity = line;
            ProgressLines = [.. ProgressLines, line];
        });
    }

    /// <inheritdoc />
    public override string StepTitle => "Provisioning";

    private readonly IProgress<string> _progress;

    /// <summary>Gets or sets the activity line currently running.</summary>
    [ObservableProperty]
    private string _currentActivity = string.Empty;

    /// <summary>Gets the progress lines shown so far.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _progressLines;

    /// <summary>Gets or sets a value indicating whether provisioning is running.</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>Gets or sets a value indicating whether provisioning completed successfully.</summary>
    [ObservableProperty]
    private bool _isCompleted;

    /// <summary>Gets or sets the display name of the failing step, when one failed.</summary>
    [ObservableProperty]
    private string? _failedStep;

    /// <summary>Gets or sets the plain-language failure message, when one failed.</summary>
    [ObservableProperty]
    private string? _failureMessage;

    /// <summary>Gets or sets the redacted failure diagnostics, when a failure happened.</summary>
    [ObservableProperty]
    private string _failureDiagnostics = string.Empty;

    /// <summary>Gets or sets a value indicating whether the diagnostics are expanded.</summary>
    [ObservableProperty]
    private bool _showDiagnostics;

    /// <summary>Gets the outcome of the last run.</summary>
    public FirstRunOutcome? Outcome { get; private set; }

    /// <summary>
    /// Gets the task of the current (or last) provisioning run, so hosts
    /// and tests can await its completion; never fails, because every
    /// failure is reported through <see cref="Outcome"/>.
    /// </summary>
    public Task CurrentRun { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Starts provisioning with the confirmed choices; a previous
    /// failure state is cleared first.
    /// </summary>
    /// <param name="choices">The confirmed choices.</param>
    /// <returns>A task that completes when the run finishes.</returns>
    public Task RunAsync(FirstRunChoices choices)
    {
        CurrentRun = RunCoreAsync(choices);
        return CurrentRun;
    }

    private async Task RunCoreAsync(FirstRunChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);

        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        IsRunning = true;
        IsCompleted = false;
        FailedStep = null;
        FailureMessage = null;
        FailureDiagnostics = string.Empty;
        ShowDiagnostics = false;
        ProgressLines = [];
        CurrentActivity = "Starting";

        try
        {
            Outcome = await Task.Run(
                () => _provisioner.ProvisionAsync(choices, _progress, _cancellation.Token),
                CancellationToken.None).ConfigureAwait(true);

            if (Outcome.Succeeded)
            {
                IsCompleted = true;
                CurrentActivity = "Done";
            }
            else
            {
                FailedStep = Outcome.FailedStep;
                FailureMessage = Outcome.FailureMessage;
                FailureDiagnostics = Outcome.Diagnostics;
            }
        }
        catch (OperationCanceledException)
        {
            CurrentActivity = "Cancelled";
        }
        catch (Exception ex)
        {
            FailureMessage = "Provisioning failed unexpectedly: " + ex.Message;
            FailureDiagnostics = ex.ToString();
        }
        finally
        {
            IsRunning = false;
        }
    }

    /// <summary>
    /// Cancels a running provisioning attempt; the user can change the
    /// choices and start again.
    /// </summary>
    public void CancelProvisioning()
    {
        _cancellation?.Cancel();
    }
}
