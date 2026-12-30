using GameStudio.Application;
using GameStudio.Desktop.FirstRun;
using GameStudio.Desktop.Startup;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels.FirstRun;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The unattended first run behind <c>--first-run
/// --accept-defaults</c>: the command line is the explicit consent, so
/// the wizard's own view models are driven with the defaults and the
/// process reports what happened. The first startup segment and the
/// wizard's ports are fakes; the persistence, the bootstrap pointer
/// and the wizard's own navigation logic are real.
/// </summary>
public sealed class HeadlessFirstRunTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    private readonly StringWriter _stdout = new();
    private readonly StringWriter _stderr = new();
    private readonly FakeComponentService _components = new();
    private readonly FakeProvisioner _provisioner = new();

    public HeadlessFirstRunTests()
    {
        Directory.CreateDirectory(StateRoot);
        Directory.CreateDirectory(Anchor);
    }

    private string Root => _root;

    private string Anchor => Path.Combine(_root, "anchor");

    private string StateRoot => Path.Combine(_root, "state");

    private string ComponentsRoot => Path.Combine(_root, "components");

    private string WorkspaceRoot => Path.Combine(_root, "workspace");

    private ResolvedStorage Storage() => new(
        Anchor,
        StateRoot,
        ComponentsRoot,
        WorkspaceRoot,
        StorageSource.Default,
        StorageSource.Default,
        StorageSource.Default);

    private Task<int> RunAsync(bool firstRun = true, Action<StartupContext>? arrange = null)
    {
        var runner = new HeadlessFirstRunRunner(
            singleInstance =>
            {
                Assert.NotNull(singleInstance); // the slot is owned by the runner
                return new StartupPipeline([new FakeSegmentStep(firstRun, Storage(), arrange)]);
            },
            (context, _) => new FirstRunWizardViewModel(
                FirstRunEntryKind.FirstRun,
                context.Settings ?? AppSettings.Default,
                context.Storage ?? Storage(),
                _ => new JsonSettingsService(StateRoot),
                _ => new GameStudio.Infrastructure.FileSecretStore(StateRoot),
                new WelcomeStepViewModel(),
                new StorageStepViewModel(
                    Storage(),
                    new NullPicker(),
                    new StorageLocationValidator(),
                    Path.Combine(_root, "app")),
                new ComponentsStepViewModel(_ => _components, new NullPicker(), ComponentsRoot),
                new DatabaseStepViewModel(null),
                new ProvisioningStepViewModel(_provisioner)),
            _stdout,
            _stderr);
        return runner.RunAsync(offline: false);
    }

    [Fact]
    public async Task A_fresh_machine_is_provisioned_through_the_wizards_own_view_models()
    {
        _components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.WillDownload,
                "17.12.0",
                ComponentOrigin.Managed,
                Path: null,
                25_000_000,
                "Not installed; the catalog offers 17.12.0."),
        ];

        var exit = await RunAsync();

        Assert.Equal(0, exit);
        Assert.Contains("set up with the default locations", _stdout.ToString(), StringComparison.Ordinal);

        // The plan was requested and the flow passed the components
        // step - which only happens when the command line's consent
        // was given to the offered download.
        Assert.Equal(1, _components.Planned);

        // The wizard's own persistence ran: the defaults are recorded
        // as a completed first run and the bootstrap pointer pins the
        // resolved roots.
        var settings = new JsonSettingsService(StateRoot).Load();
        Assert.True(settings.FirstRunCompleted);
        Assert.Equal(DatabaseMode.Managed, settings.DatabaseMode);

        var bootstrap = BootstrapState.Load(Anchor);
        Assert.Equal(Path.GetFullPath(StateRoot), bootstrap.StateRoot);
        Assert.Equal(Path.GetFullPath(ComponentsRoot), bootstrap.ComponentsRoot);
        Assert.Equal(Path.GetFullPath(WorkspaceRoot), bootstrap.WorkspaceRoot);

        // The tail of the pipeline ran with the persisted choices.
        var attempt = Assert.Single(_provisioner.Attempts);
        Assert.Equal(DatabaseMode.Managed, attempt.Settings.DatabaseMode);
        Assert.Equal(Path.GetFullPath(StateRoot), attempt.Storage.StateRoot);
    }

    [Fact]
    public async Task An_already_set_up_machine_is_a_no_op_that_exits_zero()
    {
        var exit = await RunAsync(firstRun: false);

        Assert.Equal(0, exit);
        Assert.Contains("nothing to do", _stdout.ToString(), StringComparison.Ordinal);
        Assert.Empty(_provisioner.Attempts);
        Assert.Equal(0, _components.Planned);
    }

    [Fact]
    public async Task A_failing_first_segment_exits_one_with_the_reason()
    {
        var runner = new HeadlessFirstRunRunner(
            _ => new StartupPipeline([new FailingStep()]),
            (_, _) => throw new InvalidOperationException("the wizard must not be built"),
            _stdout,
            _stderr);

        var exit = await runner.RunAsync(offline: false);

        Assert.Equal(1, exit);
        Assert.Contains("storage is broken", _stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_component_that_cannot_be_downloaded_fails_with_the_wizard_guidance()
    {
        _components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.NotAvailable,
                Version: null,
                Origin: null,
                Path: null,
                DownloadSizeBytes: null,
                "The component catalog could not be loaded; an offline import can still be used."),
        ];

        var exit = await RunAsync();

        Assert.Equal(1, exit);
        Assert.Contains("stopped at 'Components'", _stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("without --accept-defaults", _stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(_provisioner.Attempts);
    }

    [Fact]
    public async Task A_failing_provisioning_names_the_step_and_the_wizard_guidance()
    {
        _components.Plans =
        [
            new ComponentPlan(
                "postgresql",
                ComponentPlanState.FoundExisting,
                "17.12.0",
                ComponentOrigin.External,
                Path.Combine(_root, "postgres"),
                DownloadSizeBytes: null,
                "Found on this machine."),
        ];
        _provisioner.Outcome = _ => FirstRunOutcome.Failure(
            "Starting the database",
            "The managed database did not start.",
            "redacted diagnostics");

        var exit = await RunAsync();

        Assert.Equal(1, exit);
        Assert.Contains("stopped at 'Starting the database'", _stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("The managed database did not start.", _stderr.ToString(), StringComparison.Ordinal);
        Assert.Contains("without --accept-defaults", _stderr.ToString(), StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _stdout.Dispose();
        _stderr.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // The test never created it.
        }
    }

    /// <summary>A first startup segment that only fills the context.</summary>
    private sealed class FakeSegmentStep(bool firstRun, ResolvedStorage storage, Action<StartupContext>? arrange)
        : IStartupStep
    {
        public string Name => "Faked first segment";

        public Task<StartupStepResult> RunAsync(StartupContext context)
        {
            context.Storage = storage;
            context.Settings = new AppSettings(
                Path.Combine(storage.WorkspaceRoot),
                DatabaseMode.Managed,
                AppSettings.ExternalDatabaseSecretKeyName,
                IThemeService.SystemMode,
                AppSettings.DefaultUpdateChannel,
                FirstRunCompleted: false);
            context.IsFirstRun = firstRun;
            arrange?.Invoke(context);
            return Task.FromResult(StartupStepResult.Success);
        }
    }

    private sealed class FailingStep : IStartupStep
    {
        public string Name => "Failing step";

        public Task<StartupStepResult> RunAsync(StartupContext context)
        {
            return Task.FromResult(StartupStepResult.Failure("The storage is broken."));
        }
    }

    private sealed class NullPicker : IFolderPicker
    {
        public Task<string?> PickFolderAsync(string title)
        {
            return Task.FromResult<string?>(null);
        }

        public Task<string?> PickFileAsync(string title)
        {
            return Task.FromResult<string?>(null);
        }
    }

    /// <summary>
    /// Component service fake: the plan is configured per test and
    /// each request is counted; the rest is inert.
    /// </summary>
    private sealed class FakeComponentService : IComponentService
    {
        public IReadOnlyList<ComponentPlan> Plans { get; set; } = [];

        public int Planned { get; private set; }

        public Task<IReadOnlyList<ComponentStatus>> ReconcileAsync(DatabaseMode databaseMode, CancellationToken cancellationToken, ComponentReconcileOptions? options = null)
        {
            return Task.FromResult<IReadOnlyList<ComponentStatus>>([]);
        }

        public void RemoveFromStore(string id, string version)
        {
        }

        public Task<IReadOnlyList<ComponentPlan>> PlanAsync(DatabaseMode databaseMode, CancellationToken cancellationToken)
        {
            Planned++;
            return Task.FromResult(Plans);
        }

        public IReadOnlyList<ComponentStatus> ListInstalled()
        {
            return [];
        }

        public Task<bool> VerifyAsync(string id)
        {
            return Task.FromResult(true);
        }

        public Task<ComponentStatus> ImportAsync(string id, string version, string sourcePath, string entryPoint, CancellationToken cancellationToken)
        {
            return Task.FromResult(new ComponentStatus(id, version, ComponentOrigin.Managed, sourcePath, true, "Imported."));
        }

        public int CollectGarbage()
        {
            return 0;
        }

        public string DescribeCatalog()
        {
            return "baseline (sequence 1, signed: True)";
        }

        public Task<IReadOnlyList<ComponentScanReport>> ScanAsync(
            DatabaseMode databaseMode,
            CancellationToken cancellationToken,
            string? id = null)
        {
            return Task.FromResult<IReadOnlyList<ComponentScanReport>>([]);
        }

        public Task<ComponentPathProbe> ProbePathAsync(string id, string path, CancellationToken cancellationToken)
        {
            return Task.FromResult(new ComponentPathProbe(false, null, $"No component found at '{path}'.", ComponentScanReport.Empty(id)));
        }

        public Task<ComponentStatus> ImportFromUrlAsync(
            string id,
            string version,
            string url,
            string sha256,
            string entryPoint,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new ComponentStatus(id, version, ComponentOrigin.Managed, null, true, "Imported."));
        }

        public Task<ComponentStatus> DownloadToAsync(
            string id,
            string targetFolder,
            CancellationToken cancellationToken,
            IProgress<ComponentDownloadProgress>? progress = null)
        {
            return Task.FromResult(new ComponentStatus(id, "17.5.0", ComponentOrigin.External, targetFolder, true, $"Downloaded into {targetFolder}."));
        }
    }

    private sealed class FakeProvisioner : IFirstRunProvisioner
    {
        public Func<FirstRunChoices, FirstRunOutcome> Outcome { get; set; } =
            _ => FirstRunOutcome.Success("Host=provisioned", []);

        public List<FirstRunChoices> Attempts { get; } = [];

        public Task<FirstRunOutcome> ProvisionAsync(
            FirstRunChoices choices,
            IProgress<string> progress,
            CancellationToken cancellationToken)
        {
            Attempts.Add(choices);
            return Task.FromResult(Outcome(choices));
        }
    }
}
