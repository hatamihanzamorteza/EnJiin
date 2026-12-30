using GameStudio.Application;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels.FirstRun;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// The first-run wizard driven through its view models, exactly as the
/// host drives it: the full journey from welcome to provisioning, the
/// validation rules that block a step, the explicit consent before any
/// download, the tested external connection string, the persistence
/// through the bootstrap pointer and the settings file, and the
/// recovery entry that opens the same screens when a component becomes
/// unavailable.
/// </summary>
public sealed class FirstRunWizardViewModelTests : IDisposable
{
    private readonly WizardHarness _harness = new();

    [Fact]
    public async Task The_full_journey_with_defaults_provisions_and_completes()
    {
        var wizard = _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                "17.5.0",
                ComponentOrigin.Managed,
                Path: null,
                DownloadSizeBytes: 25_000_000,
                "Not installed; the catalog offers 17.5.0."),
        ];

        // Welcome
        Assert.Equal("Welcome", wizard.CurrentStep.StepTitle);
        await wizard.NextCommand.ExecuteAsync(null);

        // Storage: the defaults pass validation and are written to the
        // bootstrap pointer, so later launches resolve the same roots.
        Assert.Equal("Storage locations", wizard.CurrentStep.StepTitle);
        await wizard.NextCommand.ExecuteAsync(null);
        var bootstrap = BootstrapState.Load(_harness.Anchor);
        Assert.Equal(Path.GetFullPath(_harness.StateRoot), bootstrap.StateRoot);
        Assert.Equal(Path.GetFullPath(_harness.ComponentsRoot), bootstrap.ComponentsRoot);
        Assert.Equal(Path.GetFullPath(_harness.WorkspaceRoot), bootstrap.WorkspaceRoot);

        // Components: nothing is downloaded without consent.
        Assert.Equal("Components", wizard.CurrentStep.StepTitle);
        var row = Assert.Single(wizard.Components.Rows);
        Assert.False(row.IsSatisfied);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Contains("Choose how to provide 'postgresql'", wizard.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(2, wizard.CurrentIndex);

        row.DownloadConsented = true;
        Assert.Equal(25_000_000, wizard.Components.ConsentedDownloadBytes);
        await wizard.NextCommand.ExecuteAsync(null);

        // Database: managed mode is the default and needs no test.
        Assert.Equal("Database", wizard.CurrentStep.StepTitle);
        Assert.Empty(_harness.Tester.Tested);
        await wizard.NextCommand.ExecuteAsync(null);

        // Provisioning runs with the confirmed choices and completes.
        Assert.Equal("Provisioning", wizard.CurrentStep.StepTitle);
        await wizard.Provisioning.CurrentRun;
        Assert.True(wizard.Provisioning.IsCompleted);
        Assert.Contains("Step one", wizard.Provisioning.ProgressLines);

        var choices = Assert.Single(_harness.Provisioner.Attempts);
        Assert.Equal(_harness.StateRoot, choices.Storage.StateRoot);
        Assert.Equal(DatabaseMode.Managed, choices.Settings.DatabaseMode);

        // The persisted settings record a completed first run.
        var persisted = _harness.Settings.Load();
        Assert.True(persisted.FirstRunCompleted);
        Assert.Equal(DatabaseMode.Managed, persisted.DatabaseMode);

        // Finish settles the host's completion task with the outcome.
        Assert.True(wizard.FinishCommand.CanExecute(null));
        wizard.FinishCommand.Execute(null);
        var outcome = await wizard.Completion;
        Assert.NotNull(outcome);
        Assert.True(outcome.Succeeded);
        Assert.Equal("Host=provisioned", outcome.DatabaseConnectionString);
    }

    [Fact]
    public async Task An_external_connection_string_is_tested_and_only_stored_in_the_secret_store()
    {
        var wizard = await WizardOnDatabaseStepAsync();

        wizard.Database.UseExternal = true;

        // A blank string blocks the step without contacting any server.
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(3, wizard.CurrentIndex);
        Assert.Empty(_harness.Tester.Tested);

        wizard.Database.ExternalConnectionString = "Host=db.local;Port=5432;Password=hunter2";
        _harness.Tester.Failure = "The server refused the connection: wrong password.";
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(3, wizard.CurrentIndex);
        Assert.Equal("The server refused the connection: wrong password.", wizard.StatusMessage);

        _harness.Tester.Failure = null;
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(4, wizard.CurrentIndex);

        // The string reaches the secret store only; the settings file
        // never sees the password.
        var secret = await _harness.Secrets.LoadAsync(SecretKeys.ExternalDatabase);
        Assert.Equal("Host=db.local;Port=5432;Password=hunter2", secret);
        Assert.DoesNotContain(
            "hunter2",
            File.ReadAllText(Path.Combine(_harness.StateRoot, "settings.json")),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_stored_connection_string_prefills_the_database_step_once()
    {
        await _harness.Secrets.SaveAsync(SecretKeys.ExternalDatabase, "Host=prefilled;Port=5432");
        var wizard = await WizardOnDatabaseStepAsync();

        Assert.Equal("Host=prefilled;Port=5432", wizard.Database.ExternalConnectionString);

        // The prefill is offered once; changing the text keeps it.
        wizard.Database.ExternalConnectionString = string.Empty;
        await wizard.Database.OnEnteredAsync();
        Assert.Equal(string.Empty, wizard.Database.ExternalConnectionString);
    }

    [Fact]
    public async Task Storage_validation_blocks_an_unwritable_location_and_explains_why()
    {
        var wizard = _harness.Wizard();
        await wizard.NextCommand.ExecuteAsync(null);

        _harness.Validator.Writable = false;
        wizard.Storage.StateRoot = Path.Combine(_harness.Root, "denied");

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(1, wizard.CurrentIndex);
        Assert.Contains("not writable", wizard.StatusMessage, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_harness.Anchor, "bootstrap.json")));
    }

    [Fact]
    public async Task Storage_validation_blocks_a_location_inside_the_application_folder()
    {
        var wizard = _harness.Wizard();
        await wizard.NextCommand.ExecuteAsync(null);

        _harness.Validator.InsideAppFolder = true;

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(1, wizard.CurrentIndex);
        Assert.Contains("must not be inside the application folder", wizard.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_network_location_is_allowed_with_a_warning()
    {
        var wizard = _harness.Wizard();
        await wizard.NextCommand.ExecuteAsync(null);

        _harness.Validator.NetworkPath = true;

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(2, wizard.CurrentIndex);
        Assert.Contains(wizard.Storage.Warnings, warning => warning.Contains("network", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_user_chosen_existing_installation_replaces_the_download()
    {
        var wizard = _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                "17.5.0",
                ComponentOrigin.Managed,
                Path: null,
                25_000_000,
                "Not installed; the catalog offers 17.5.0."),
        ];
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);

        var row = Assert.Single(wizard.Components.Rows);
        var existing = Path.Combine(_harness.Root, "postgres-install");

        // The picker path is probed immediately; the folder must hold a
        // usable installation before the choice persists.
        _harness.Components.ProbePathResult = new ComponentPathProbe(
            true,
            "17.5.0",
            $"Found postgresql 17.5.0 at {existing}.",
            ComponentScanReport.Empty("postgresql"));
        _harness.Picker.QueueFolder(existing);
        await wizard.Components.UseExistingCommand.ExecuteAsync(row);

        Assert.Equal(existing, row.UserDirectory);
        Assert.True(row.UserDirectoryUsable);
        Assert.True(row.IsSatisfied);
        Assert.Equal(0, wizard.Components.ConsentedDownloadBytes);

        // The choice persists into the settings file's component paths.
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.Provisioning.CurrentRun;
        var persisted = _harness.Settings.Load();
        Assert.Equal(existing, persisted.ComponentPaths!["postgresql"]);
    }

    [Fact]
    public async Task An_offline_bundle_is_imported_through_the_component_service()
    {
        var wizard = _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.NotAvailable,
                Version: null,
                Origin: null,
                Path: null,
                DownloadSizeBytes: null,
                "The component catalog could not be loaded; an existing installation or an offline import can still be used."),
        ];
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);

        var row = Assert.Single(wizard.Components.Rows);
        Assert.False(row.CanDownload);
        Assert.True(row.RequiresChoice);

        wizard.Components.ToggleImportCommand.Execute(row);
        row.ImportPath = Path.Combine(_harness.Root, "postgres.zip");
        row.ImportVersion = "17.5.0";
        _harness.Components.ImportResult = new ComponentStatus(
            "postgresql",
            "17.5.0",
            ComponentOrigin.Managed,
            Path.Combine(_harness.Root, "imported"),
            IsUsable: true,
            "Imported.");

        await wizard.Components.ConfirmImportCommand.ExecuteAsync(row);

        var imported = Assert.Single(_harness.Components.Imports);
        Assert.Equal(("postgresql", "17.5.0", Path.Combine(_harness.Root, "postgres.zip"), "postgres"), imported);
        Assert.False(row.IsImporting);
        Assert.Contains("Imported postgresql 17.5.0.", wizard.Components.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_provisioning_can_be_fixed_by_going_back_and_changing_the_choices()
    {
        _harness.Provisioner.Outcome = _ => FirstRunOutcome.Failure(
            "Starting the database",
            "The managed database did not start.",
            "redacted diagnostics");
        var wizard = await DriveToProvisioningAsync(wizard: null);

        await wizard.Provisioning.CurrentRun;
        Assert.False(wizard.Provisioning.IsCompleted);

        // The user goes back, switches to an external server, and moves
        // on again: the choices are re-persisted and provisioning reruns.
        wizard.BackCommand.Execute(null);
        Assert.Equal(3, wizard.CurrentIndex);
        wizard.Database.UseExternal = true;
        wizard.Database.ExternalConnectionString = "Host=db.local;Port=5432;Password=hunter2";

        _harness.Provisioner.Outcome = _ => FirstRunOutcome.Success("Host=db.local", []);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.Provisioning.CurrentRun;

        Assert.True(wizard.Provisioning.IsCompleted);
        Assert.Equal(2, _harness.Provisioner.Attempts.Count);
        Assert.Equal(DatabaseMode.External, _harness.Provisioner.Attempts[1].Settings.DatabaseMode);
        Assert.Equal(DatabaseMode.External, _harness.Settings.Load().DatabaseMode);
    }

    [Fact]
    public async Task Provisioning_failure_shows_the_step_message_and_diagnostics()
    {
        _harness.Provisioner.Outcome = _ => FirstRunOutcome.Failure(
            "Starting the database",
            "The managed database did not start.",
            "redacted diagnostics");
        var wizard = await DriveToProvisioningAsync(wizard: null);

        await wizard.Provisioning.CurrentRun;

        Assert.False(wizard.Provisioning.IsCompleted);
        Assert.False(wizard.FinishCommand.CanExecute(null));
        Assert.Equal("Starting the database", wizard.Provisioning.FailedStep);
        Assert.Equal("The managed database did not start.", wizard.Provisioning.FailureMessage);
        Assert.Equal("redacted diagnostics", wizard.Provisioning.FailureDiagnostics);
    }

    [Fact]
    public async Task Provisioning_can_be_cancelled_and_started_over()
    {
        _harness.Provisioner.Delay = TimeSpan.FromSeconds(30);
        var wizard = await DriveToProvisioningAsync(wizard: null);

        Assert.True(wizard.Provisioning.IsRunning);
        wizard.CancelProvisioningCommand.Execute(null);
        await wizard.Provisioning.CurrentRun;

        Assert.False(wizard.Provisioning.IsRunning);
        Assert.False(wizard.Provisioning.IsCompleted);
        Assert.Equal("Cancelled", wizard.Provisioning.CurrentActivity);

        // A retry starts over from the confirmed choices.
        _harness.Provisioner.Delay = null;
        wizard.RetryProvisioningCommand.Execute(null);
        await wizard.Provisioning.CurrentRun;

        Assert.True(wizard.Provisioning.IsCompleted);
        Assert.Equal(2, _harness.Provisioner.Attempts.Count);
    }

    [Fact]
    public async Task Exiting_the_wizard_settles_the_host_completion_without_an_outcome()
    {
        var wizard = _harness.Wizard();
        await wizard.NextCommand.ExecuteAsync(null);

        Assert.True(wizard.ExitCommand.CanExecute(null));
        wizard.ExitCommand.Execute(null);

        Assert.Null(await wizard.Completion);
    }

    [Fact]
    public async Task Closing_the_window_without_a_decision_settles_the_completion()
    {
        var wizard = _harness.Wizard();

        wizard.WindowClosed();

        Assert.True(wizard.Completion.IsCompleted);
        Assert.Null(await wizard.Completion);
    }

    [Fact]
    public async Task The_recovery_entry_opens_on_the_components_step_with_the_failure_visible()
    {
        var wizard = _harness.Wizard(FirstRunEntryKind.Recovery);
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.NotAvailable,
                Version: null,
                Origin: null,
                Path: null,
                DownloadSizeBytes: null,
                "The component is required but not installed."),
        ];

        wizard.ShowRecoveryFailure("Checking required components", "A required component is not usable.", "diagnostics");

        Assert.Equal("EnJiin needs setup", wizard.Title);
        Assert.Equal(2, wizard.CurrentIndex);
        Assert.NotNull(wizard.Components.ErrorContext);
        Assert.Equal("EnJiin stopped at: Checking required components", wizard.RecoveryHeading);
        Assert.Equal("A required component is not usable.", wizard.RecoveryMessage);
        Assert.Equal("diagnostics", wizard.RecoveryDiagnostics);
    }

    [Fact]
    public async Task Going_back_after_changing_storage_refreshes_the_component_plan_root()
    {
        var wizard = _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                "17.5.0",
                ComponentOrigin.Managed,
                Path: null,
                25_000_000,
                "Not installed; the catalog offers 17.5.0."),
        ];
        await wizard.NextCommand.ExecuteAsync(null);

        var relocated = Path.Combine(_harness.Root, "relocated-components");
        wizard.Storage.ComponentsRoot = relocated;
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null); // components: nothing consented, blocked
        Assert.Equal(2, wizard.CurrentIndex);

        // Back to storage, then forward again: the plan must be
        // requested against the confirmed root, not the first one.
        wizard.BackCommand.Execute(null);
        Assert.Equal(1, wizard.CurrentIndex);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(2, wizard.CurrentIndex);

        var bootstrap = BootstrapState.Load(_harness.Anchor);
        Assert.Equal(Path.GetFullPath(relocated), bootstrap.ComponentsRoot);
        Assert.Contains(_harness.ServiceRoots, root => root == relocated);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _harness.Dispose();
    }

    private async Task<FirstRunWizardViewModel> WizardOnDatabaseStepAsync()
    {
        var wizard = _harness.Wizard();
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        return wizard;
    }

    private async Task<FirstRunWizardViewModel> DriveToProvisioningAsync(FirstRunWizardViewModel? wizard)
    {
        wizard ??= _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.FoundExisting,
                "17.5.0",
                ComponentOrigin.External,
                Path.Combine(_harness.Root, "postgres"),
                DownloadSizeBytes: null,
                "Found on this machine."),
        ];

        await wizard.NextCommand.ExecuteAsync(null); // storage
        await wizard.NextCommand.ExecuteAsync(null); // components (found: satisfied)
        await wizard.NextCommand.ExecuteAsync(null); // database (managed)
        await wizard.NextCommand.ExecuteAsync(null); // persists and provisions
        Assert.Equal(4, wizard.CurrentIndex);
        return wizard;
    }

    /// <summary>
    /// Everything the wizard needs on a temporary directory tree: real
    /// settings and secret services, fake pickers, testers and
    /// provisioners. The factory functions hand the wizard one instance
    /// per root, like the desktop host does.
    /// </summary>
    /// <summary>
    /// The wizard records one standing consent per ticked download row -
    /// the major and the exact approved size - so later launches may
    /// download the same component again without asking, and anything
    /// larger or newer asks again (ADR: standing consent).
    /// </summary>
    [Fact]
    public async Task Ticked_download_rows_become_standing_consents_in_the_settings()
    {
        using var harness = new WizardHarness();
        harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                Version: "17.5.0",
                Origin: null,
                Path: null,
                DownloadSizeBytes: 500_000,
                Message: "Not installed; the catalog offers 17.5.0."),
            new ComponentPlan(
                "unrelated",
                ComponentPlanState.FoundExisting,
                Version: "3.1.0",
                Origin: GameStudio.Application.ComponentOrigin.External,
                Path: "/opt/unrelated",
                DownloadSizeBytes: null,
                Message: "Found."),
        ];

        var wizard = harness.Wizard();
        await wizard.NextCommand.ExecuteAsync(null); // welcome -> storage
        await wizard.NextCommand.ExecuteAsync(null); // storage -> components
        await wizard.Components.EnteredCompletion; // the plans load

        var row = Assert.Single(wizard.Components.Rows, candidate => candidate.Id == "postgresql");
        row.DownloadConsented = true;

        await wizard.NextCommand.ExecuteAsync(null); // components -> database
        await wizard.NextCommand.ExecuteAsync(null); // database -> provisioning persists

        var saved = harness.Settings.Load();
        Assert.NotNull(saved.ComponentConsents);
        var consent = Assert.Single(saved.ComponentConsents!);
        Assert.Equal("postgresql", consent.Key);
        Assert.Equal(17, consent.Value.Major);
        Assert.Equal(500_000, consent.Value.MaxDownloadBytes);
        Assert.False(string.IsNullOrWhiteSpace(consent.Value.ConsentedUtc));
    }

    /// <summary>
    /// A row the user never ticked records no consent: nothing may be
    /// downloaded later without asking.
    /// </summary>
    [Fact]
    public async Task Unticked_rows_record_no_consent()
    {
        using var harness = new WizardHarness();
        harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                Version: "17.5.0",
                Origin: null,
                Path: null,
                DownloadSizeBytes: 500_000,
                Message: "Not installed; the catalog offers 17.5.0."),
        ];

        var wizard = harness.Wizard();
        await wizard.NextCommand.ExecuteAsync(null); // welcome -> storage
        await wizard.NextCommand.ExecuteAsync(null); // storage -> components
        await wizard.Components.EnteredCompletion;

        await wizard.NextCommand.ExecuteAsync(null); // components -> database
        await wizard.NextCommand.ExecuteAsync(null); // database -> provisioning persists

        var saved = harness.Settings.Load();
        Assert.Null(saved.ComponentConsents);
    }

    [Fact]
    public async Task A_found_installation_is_applied_with_one_click_and_persists()
    {
        var wizard = _harness.Wizard();
        var existing = Path.Combine(_harness.Root, "postgres-install");
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                "17.5.0",
                ComponentOrigin.Managed,
                Path: null,
                25_000_000,
                "Not installed; the catalog offers 17.5.0.",
                Scan: new ComponentScanReport(
                    "postgresql",
                    [
                        new ComponentScanProbe("folder", existing, "found"),
                    ],
                    [
                        new ComponentScanInstallation(
                            Path.Combine(existing, "bin", "postgres.exe"),
                            "17.5.0",
                            ComponentScanFit.Usable,
                            "inside the required range"),
                    ])),
        ];
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);

        var row = Assert.Single(wizard.Components.Rows);
        Assert.True(row.HasScan);
        Assert.Contains("Where I looked (1 locations)", row.ScanHeader, StringComparison.Ordinal);

        // The live validation re-probes the applied folder, so the fake
        // answers usable for it.
        _harness.Components.ProbePathResult = new ComponentPathProbe(
            true,
            "17.5.0",
            $"Found postgresql 17.5.0 at {Path.Combine(existing, "bin")}.",
            ComponentScanReport.Empty("postgresql"));

        var installation = Assert.Single(row.FoundInstallations);
        Assert.True(installation.IsUsable);
        row.UseFoundCommand.Execute(installation);

        Assert.Equal(Path.Combine(existing, "bin"), row.UserDirectory);
        Assert.True(row.UserDirectoryUsable);
        Assert.True(row.IsSatisfied);

        // The one-click choice persists like a picked folder.
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.Provisioning.CurrentRun;
        var persisted = _harness.Settings.Load();
        Assert.Equal(Path.Combine(existing, "bin"), persisted.ComponentPaths!["postgresql"]);
    }

    [Fact]
    public async Task A_consent_with_a_chosen_download_folder_flows_to_provisioning_and_settings()
    {
        var wizard = _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                "17.5.0",
                ComponentOrigin.Managed,
                Path: null,
                25_000_000,
                "Not installed; the catalog offers 17.5.0."),
        ];
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);

        var row = Assert.Single(wizard.Components.Rows);
        Assert.Equal(_harness.ComponentsRoot, row.DownloadFolder);
        Assert.False(row.DownloadFolderChanged);

        var chosen = Path.Combine(_harness.Root, "my-downloads", "postgresql");
        _harness.Picker.QueueFolder(chosen);
        await wizard.Components.ChooseDownloadFolderCommand.ExecuteAsync(row);

        Assert.Equal(chosen, row.DownloadFolder);
        Assert.True(row.DownloadFolderChanged);
        row.DownloadConsented = true;
        Assert.Equal(chosen, wizard.Components.DownloadFolders["postgresql"]);

        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.Provisioning.CurrentRun;

        // The provisioning attempt carries the chosen folder, and the
        // settings record it as the component's future location.
        var choices = Assert.Single(_harness.Provisioner.Attempts);
        Assert.Equal(chosen, choices.Downloads["postgresql"]);
        var persisted = _harness.Settings.Load();
        Assert.Equal(chosen, persisted.ComponentPaths!["postgresql"]);
    }

    [Fact]
    public async Task A_typed_folder_is_validated_and_blocks_the_step_until_usable()
    {
        var wizard = _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                "17.5.0",
                ComponentOrigin.Managed,
                Path: null,
                25_000_000,
                "Not installed; the catalog offers 17.5.0."),
        ];
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);

        var row = Assert.Single(wizard.Components.Rows);
        row.UserDirectory = Path.Combine(_harness.Root, "not-there");
        await wizard.Components.RecheckDirectoryCommand.ExecuteAsync(row);

        Assert.False(row.UserDirectoryUsable);
        Assert.StartsWith("Not usable: ", row.UserDirectoryVerdict, StringComparison.Ordinal);

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(2, wizard.CurrentIndex);
        Assert.Contains("The folder given for 'postgresql' is not usable", wizard.StatusMessage, StringComparison.Ordinal);

        // A folder that probes usable unblocks the step.
        var good = Path.Combine(_harness.Root, "good-install");
        _harness.Components.ProbePathResult = new ComponentPathProbe(
            true,
            "17.5.0",
            $"Found postgresql 17.5.0 at {good}.",
            ComponentScanReport.Empty("postgresql"));
        row.UserDirectory = good;
        await wizard.Components.RecheckDirectoryCommand.ExecuteAsync(row);

        Assert.True(row.UserDirectoryUsable);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(3, wizard.CurrentIndex);
    }

    [Fact]
    public async Task An_advanced_address_download_is_verified_through_the_service()
    {
        var wizard = _harness.Wizard();
        _harness.Components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.NotAvailable,
                Version: null,
                Origin: null,
                Path: null,
                DownloadSizeBytes: null,
                "The catalog could not be reached; an existing installation, an offline import or an address with its hash can still be used."),
        ];
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);

        var row = Assert.Single(wizard.Components.Rows);
        wizard.Components.ToggleAdvancedCommand.Execute(row);
        Assert.True(row.IsAdvancedOpen);

        // The offered version prefills the advanced form.
        Assert.Equal(string.Empty, row.AdvancedVersion);

        await wizard.Components.ConfirmAdvancedCommand.ExecuteAsync(row);
        Assert.Contains("needs the download address and its SHA-256", wizard.Components.StatusMessage, StringComparison.Ordinal);

        row.AdvancedUrl = "https://example.com/postgresql-17.5.0.zip";
        row.AdvancedSha256 = "not-a-hash";
        row.AdvancedVersion = "17.5.0";
        await wizard.Components.ConfirmAdvancedCommand.ExecuteAsync(row);
        Assert.Single(_harness.Components.UrlImports);
    }

    private sealed class WizardHarness : IDisposable
    {
        public WizardHarness()
        {
            Root = Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(StateRoot);
            Directory.CreateDirectory(Anchor);
            Settings = new JsonSettingsService(StateRoot);
        }

        public string Root { get; }

        public string Anchor => Path.Combine(Root, "anchor");

        public string StateRoot => Path.Combine(Root, "state");

        public string ComponentsRoot => Path.Combine(Root, "components");

        public string WorkspaceRoot => Path.Combine(Root, "workspace");

        public string AppBase => Path.Combine(Root, "app");

        public JsonSettingsService Settings { get; }

        public InMemorySecretStore Secrets { get; } = new();

        public FakeComponentService Components { get; } = new();

        /// <summary>Gets the component roots the service factory was asked to build for.</summary>
        public List<string> ServiceRoots { get; } = [];

        public FakeFolderPicker Picker { get; } = new();

        public FakeExternalDatabaseTester Tester { get; } = new();

        public FakeFirstRunProvisioner Provisioner { get; } = new();

        public FakeStorageLocationValidator Validator { get; } = new();

        public ResolvedStorage Storage() => new(
            Anchor,
            StateRoot,
            ComponentsRoot,
            WorkspaceRoot,
            StorageSource.Default,
            StorageSource.Default,
            StorageSource.Default);

        public FirstRunWizardViewModel Wizard(
            FirstRunEntryKind entry = FirstRunEntryKind.FirstRun,
            AppSettings? settings = null)
        {
            return new FirstRunWizardViewModel(
                entry,
                settings ?? new AppSettings(
                    WorkspaceRoot,
                    DatabaseMode.Managed,
                    AppSettings.ExternalDatabaseSecretKeyName,
                    IThemeService.SystemMode,
                    AppSettings.DefaultUpdateChannel,
                    FirstRunCompleted: false),
                Storage(),
                _ => Settings,
                _ => Secrets,
                new WelcomeStepViewModel(),
                new StorageStepViewModel(Storage(), Picker, Validator, AppBase),
                new ComponentsStepViewModel(
                    root =>
                    {
                        ServiceRoots.Add(root);
                        return Components;
                    },
                    Picker,
                    ComponentsRoot),
                new DatabaseStepViewModel(Tester, () => Secrets.LoadAsync(SecretKeys.ExternalDatabase)),
                new ProvisioningStepViewModel(Provisioner));
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (DirectoryNotFoundException)
            {
                // The test never created it.
            }
        }
    }
}
