using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.Infrastructure;
using GameStudio.UI.Services;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The recovery panel of the startup failure window: the choices a user
/// makes when startup failed persist to the settings file and the secret
/// store, and the retry request is raised exactly once per save. Also the
/// component step's behaviour when reconciliation cannot satisfy a
/// requirement: a failure that names the recovery options, never a dead
/// end pointing at a Settings window that cannot open anymore.
/// </summary>
public sealed class StartupRecoveryTests : IDisposable
{
    private readonly string _stateRoot =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    private AppSettings Current() => new(
        Path.Combine(_stateRoot, "workspace"),
        DatabaseMode.Managed,
        AppSettings.ExternalDatabaseSecretKeyName,
        IThemeService.SystemMode,
        AppSettings.DefaultUpdateChannel,
        FirstRunCompleted: true);

    private (StartupRecoveryViewModel ViewModel, JsonSettingsService Settings) NewViewModel(AppSettings current)
    {
        Directory.CreateDirectory(_stateRoot);
        var settings = new JsonSettingsService(_stateRoot);
        var secretStore = new FileSecretStore(_stateRoot);
        return (new StartupRecoveryViewModel(current, settings, secretStore), settings);
    }

    [Fact]
    public async Task SaveAsync_switches_the_database_mode_in_the_settings_file()
    {
        var (viewModel, settings) = NewViewModel(Current());
        viewModel.UseExternalDatabase = true;

        await viewModel.SaveAsync();

        var reloaded = settings.Load();
        Assert.Equal(DatabaseMode.External, reloaded.DatabaseMode);
    }

    [Fact]
    public async Task SaveAsync_stores_the_external_connection_string_in_the_secret_store()
    {
        var (viewModel, _) = NewViewModel(Current());
        viewModel.UseExternalDatabase = true;
        viewModel.ExternalConnectionString = "Host=db.local;Port=5432;Database=gamestudio;Username=enjiin;Password=hunter2";

        await viewModel.SaveAsync();

        var secret = await new FileSecretStore(_stateRoot).LoadAsync(SecretKeys.ExternalDatabase);
        Assert.Equal("Host=db.local;Port=5432;Database=gamestudio;Username=enjiin;Password=hunter2", secret);

        // The settings file itself never contains the string.
        var settingsText = File.ReadAllText(Path.Combine(_stateRoot, "settings.json"));
        Assert.DoesNotContain("hunter2", settingsText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_does_not_overwrite_a_stored_secret_with_an_empty_string()
    {
        var (viewModel, _) = NewViewModel(Current());
        await new FileSecretStore(_stateRoot).SaveAsync(SecretKeys.ExternalDatabase, "Host=existing;Port=5432");
        viewModel.UseExternalDatabase = true;
        viewModel.ExternalConnectionString = "   ";

        await viewModel.SaveAsync();

        var secret = await new FileSecretStore(_stateRoot).LoadAsync(SecretKeys.ExternalDatabase);
        Assert.Equal("Host=existing;Port=5432", secret);
    }

    [Fact]
    public async Task SaveAsync_points_the_postgresql_requirement_at_a_user_chosen_directory()
    {
        var (viewModel, settings) = NewViewModel(Current());
        var directory = Path.Combine(_stateRoot, "postgres-install");
        viewModel.PostgresDirectory = directory;

        await viewModel.SaveAsync();

        var reloaded = settings.Load();
        Assert.Equal(directory, reloaded.ComponentPaths!["postgresql"]);
    }

    [Fact]
    public async Task SaveAsync_clears_a_previously_chosen_postgres_directory()
    {
        var current = Current() with
        {
            ComponentPaths = new Dictionary<string, string> { ["postgresql"] = "/opt/postgres" },
        };
        var (viewModel, settings) = NewViewModel(current);
        Assert.Equal("/opt/postgres", viewModel.PostgresDirectory);
        viewModel.PostgresDirectory = string.Empty;

        await viewModel.SaveAsync();

        var reloaded = settings.Load();
        Assert.Null(reloaded.ComponentPaths);
    }

    [Fact]
    public async Task SaveAndRetryAsync_raises_the_retry_event_once()
    {
        var (viewModel, _) = NewViewModel(Current());
        var raised = 0;
        viewModel.RetryRequested += (_, _) => raised++;

        await viewModel.SaveAndRetryAsync();

        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task ReconcileComponents_fails_with_recovery_options_not_a_dead_end()
    {
        var storage = ResolvedState(_stateRoot);
        var context = new StartupContext
        {
            Storage = storage,
            Settings = Current(),
        };

        var step = new ReconcileComponentsStep(_ => Task.FromResult<IReadOnlyList<ComponentStatus>>(
        [
            new ComponentStatus(
                "postgresql",
                null,
                null,
                null,
                IsUsable: false,
                "The component catalog could not be loaded or verified; nothing can be downloaded."),
        ]));

        var result = await step.RunAsync(context);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.FailureMessage);
        Assert.Contains("required component is not usable", result.FailureMessage);
        Assert.Contains("point EnJiin at an existing installation", result.FailureMessage);
        Assert.DoesNotContain("Open Settings", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReconcileComponents_succeeds_when_nothing_applies()
    {
        var storage = ResolvedState(_stateRoot);
        var context = new StartupContext
        {
            Storage = storage,
            Settings = Current() with { DatabaseMode = DatabaseMode.External },
        };

        var step = new ReconcileComponentsStep(_ => Task.FromResult<IReadOnlyList<ComponentStatus>>([]));

        var result = await step.RunAsync(context);

        Assert.True(result.Succeeded);
        Assert.Empty(context.ComponentStatuses!);
    }

    [Fact]
    public void Merged_user_paths_prefer_the_machine_policy()
    {
        var settings = Current() with
        {
            ComponentPaths = new Dictionary<string, string> { ["postgresql"] = "/user/postgres" },
        };
        var policy = new GameStudio.Platform.Policy.MachinePolicy(
            null, null, null, null, null, null, null, null, null, null, null,
            ComponentPaths: new Dictionary<string, string> { ["postgresql"] = "/it/postgres" });

        var merged = ReconcileComponentsStep.MergeUserPaths(settings, policy);

        Assert.Equal("/it/postgres", merged!["postgresql"]);
    }

    [Fact]
    public void Merged_user_paths_are_null_when_nobody_chose_any()
    {
        Assert.Null(ReconcileComponentsStep.MergeUserPaths(Current(), GameStudio.Platform.Policy.MachinePolicy.None));
    }

    private static GameStudio.Platform.Storage.ResolvedStorage ResolvedState(string stateRoot) => new(
        Path.Combine(Path.GetTempPath(), "enjiin-tests", "anchor"),
        stateRoot,
        Path.Combine(stateRoot, "components"),
        Path.Combine(stateRoot, "workspace"),
        GameStudio.Platform.Storage.StorageSource.Default,
        GameStudio.Platform.Storage.StorageSource.Default,
        GameStudio.Platform.Storage.StorageSource.Default);

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_stateRoot))
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
    }
}
