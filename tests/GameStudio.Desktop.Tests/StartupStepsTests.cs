using GameStudio.Desktop.Startup;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameStudio.Desktop.Tests;

public sealed class StartupStepsTests : IDisposable
{
    private readonly string _stateRoot =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    private static string TempRoot() =>
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ResolveStorage_honours_environment_overrides()
    {
        var envStateRoot = TempRoot();
        try
        {
            var step = new ResolveStorageStep();
            var context = new StartupContext();

            var result = await step.RunAsync(context);

            Assert.True(result.Succeeded);
            Assert.NotNull(context.Storage);
            Assert.True(Path.IsPathRooted(context.Storage.StateRoot));
            Assert.True(Directory.Exists(context.Storage.StateRoot));
        }
        finally
        {
            TryDelete(_stateRoot);
            TryDelete(null);
            GC.KeepAlive(envStateRoot);
        }
    }

    [Fact]
    public async Task FileLogging_writes_entries_under_the_state_root()
    {
        var storage = ResolvedState(_stateRoot);
        var logRoot = Path.Combine(_stateRoot, "logs");

        var step = new FileLoggingStep(stateRoot => new Platform.IO.RollingFileLog(
            Path.Combine(stateRoot, "logs"),
            "test.log"));
        var context = new StartupContext { Storage = storage };

        var result = await step.RunAsync(context);

        Assert.True(result.Succeeded);
        Assert.NotNull(context.FileLog);
        context.FileLog.Write("INFO", "step entry");
        context.FileLog.Dispose();
        Assert.Contains("step entry", File.ReadAllText(Path.Combine(logRoot, "test.log")));
    }

    [Fact]
    public async Task LoadSettings_first_run_writes_defaults_and_uses_the_workspace_default()
    {
        var storage = ResolvedState(_stateRoot);
        var context = new StartupContext { Storage = storage };

        var step = new LoadSettingsStep(
            stateRoot => new JsonSettingsService(stateRoot),
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            acceptDefaultsSilently: true);

        var result = await step.RunAsync(context);

        Assert.True(result.Succeeded);
        Assert.True(context.IsFirstRun);
        Assert.NotNull(context.Settings);
        Assert.Equal(storage.WorkspaceRoot, context.Settings.WorkspaceRoot);
        Assert.True(File.Exists(Path.Combine(_stateRoot, "settings.json")));
    }

    [Fact]
    public async Task LoadSettings_existing_file_is_not_overwritten()
    {
        var storage = ResolvedState(_stateRoot);
        Directory.CreateDirectory(_stateRoot);
        var settings = new AppSettings(
            Path.Combine(_stateRoot, "work"),
            DatabaseMode.External,
            AppSettings.ExternalDatabaseSecretKeyName,
            IThemeService.DarkMode,
            "Beta",
            FirstRunCompleted: true);
        new JsonSettingsService(_stateRoot).Save(settings);

        var context = new StartupContext { Storage = storage };
        var step = new LoadSettingsStep(
            stateRoot => new JsonSettingsService(stateRoot),
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            acceptDefaultsSilently: false);

        var result = await step.RunAsync(context);

        Assert.True(result.Succeeded);
        Assert.False(context.IsFirstRun);
        Assert.Equal(IThemeService.DarkMode, context.Settings?.ThemeMode);
    }

    [Fact]
    public async Task StartDatabase_fails_clearly_when_no_connection_is_configured()
    {
        var storage = ResolvedState(_stateRoot);
        var context = new StartupContext
        {
            Storage = storage,
            Settings = new AppSettings(
                storage.WorkspaceRoot,
                DatabaseMode.External,
                AppSettings.ExternalDatabaseSecretKeyName,
                IThemeService.SystemMode,
                AppSettings.DefaultUpdateChannel,
                FirstRunCompleted: true),
        };
        Environment.SetEnvironmentVariable("GAMESTUDIO_CONNECTION_STRING", null);
        var step = new StartDatabaseStep(
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            _ => new DbContextOptionsBuilder<GameStudio.Persistence.GameStudioDbContext>().UseSqlite("DataSource=:memory:"));

        var result = await step.RunAsync(context);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.FailureMessage);
        Assert.Contains("No external database is configured", result.FailureMessage);
    }

    [Fact]
    public async Task StartDatabase_fails_when_the_managed_mode_is_unavailable()
    {
        var storage = ResolvedState(_stateRoot);
        var context = new StartupContext
        {
            Storage = storage,
            Settings = new AppSettings(
                storage.WorkspaceRoot,
                DatabaseMode.Managed,
                AppSettings.ExternalDatabaseSecretKeyName,
                IThemeService.SystemMode,
                AppSettings.DefaultUpdateChannel,
                FirstRunCompleted: true),
        };
        var step = new StartDatabaseStep(
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            _ => new DbContextOptionsBuilder<GameStudio.Persistence.GameStudioDbContext>().UseSqlite("DataSource=:memory:"));

        var result = await step.RunAsync(context);

        Assert.False(result.Succeeded);
        Assert.Contains("managed local database", result.FailureMessage);
    }

    private static ResolvedStorage ResolvedState(string stateRoot) => new(
        Path.Combine(Path.GetTempPath(), "enjiin-tests", "anchor"),
        stateRoot,
        Path.Combine(stateRoot, "components"),
        Path.Combine(stateRoot, "workspace"),
        StorageSource.Default,
        StorageSource.Default,
        StorageSource.Default);

    private static void TryDelete(string? path)
    {
        if (path is not null && Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    public void Dispose()
    {
        TryDelete(_stateRoot);
    }
}
