using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// The database step: the managed local instance (a private
/// PostgreSQL EnJiin owns and starts on demand), or an external
/// server the user already has, with the connection string tested
/// before it is accepted. The string is stored in the operating
/// system's credential handling, never in the settings file.
/// </summary>
public sealed partial class DatabaseStepViewModel : WizardStepViewModelBase
{
    private readonly IExternalDatabaseTester _tester;
    private readonly Func<Task<string?>>? _existingSecretLoader;
    private bool _prefilled;

    /// <summary>
    /// Initializes the step.
    /// </summary>
    /// <param name="tester">Tests an external connection string; null skips the test.</param>
    /// <param name="existingSecretLoader">Loads the stored external connection string to prefill, when there is one.</param>
    public DatabaseStepViewModel(IExternalDatabaseTester? tester, Func<Task<string?>>? existingSecretLoader = null)
    {
        _tester = tester ?? new NoDatabaseTester();
        _existingSecretLoader = existingSecretLoader;
    }

    /// <inheritdoc />
    public override string StepTitle => "Database";

    /// <summary>Gets or sets a value indicating whether the managed local database is selected.</summary>
    [ObservableProperty]
    private bool _useManaged = true;

    /// <summary>Gets or sets a value indicating whether an external server is selected.</summary>
    [ObservableProperty]
    private bool _useExternal;

    /// <summary>Gets or sets the external connection string candidate.</summary>
    [ObservableProperty]
    private string _externalConnectionString = string.Empty;

    /// <summary>Gets or sets a value indicating whether the connection test is running.</summary>
    [ObservableProperty]
    private bool _isTesting;

    /// <summary>Gets the selected database mode.</summary>
    public DatabaseMode SelectedMode => UseExternal ? DatabaseMode.External : DatabaseMode.Managed;

    /// <inheritdoc />
    public override async Task OnEnteredAsync()
    {
        // A stored connection string prefill is offered once, so the
        // recovery flow starts from what the machine already knows.
        if (_prefilled || _existingSecretLoader is null)
        {
            return;
        }

        _prefilled = true;
        var existing = await _existingSecretLoader().ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(existing) && string.IsNullOrWhiteSpace(ExternalConnectionString))
        {
            ExternalConnectionString = existing;
        }
    }

    /// <inheritdoc />
    public override async Task<string?> ValidateAsync()
    {
        if (UseManaged)
        {
            return null;
        }

        var candidate = ExternalConnectionString.Trim();
        if (candidate.Length == 0)
        {
            return "Enter the connection string of your PostgreSQL server, or go back and use the managed local database.";
        }

        IsTesting = true;
        try
        {
            var failure = await _tester.TestAsync(candidate, CancellationToken.None).ConfigureAwait(true);
            return failure;
        }
        finally
        {
            IsTesting = false;
        }
    }

    partial void OnUseManagedChanged(bool value)
    {
        if (value)
        {
            UseExternal = false;
        }
    }

    partial void OnUseExternalChanged(bool value)
    {
        if (value)
        {
            UseManaged = false;
        }
    }

    private sealed class NoDatabaseTester : IExternalDatabaseTester
    {
        public Task<string?> TestAsync(string connectionString, CancellationToken cancellationToken)
        {
            return Task.FromResult<string?>(null);
        }
    }
}
