using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.UI.Services;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The recovery behaviours after the failure window was folded into
/// the first-run wizard: a reconciliation that cannot satisfy a
/// requirement fails with a message that names the recovery options,
/// never a dead end pointing at a Settings window that cannot open
/// anymore; and the component directories the user and the
/// administrator chose merge with the machine policy winning.
/// The persistence half of the recovery (mode, connection string,
/// PostgreSQL directory) is covered by the wizard view model tests in
/// GameStudio.UI.Tests.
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

        var merged = ComponentServiceBuilder.MergeUserPaths(settings, policy);

        Assert.Equal("/it/postgres", merged!["postgresql"]);
    }

    [Fact]
    public void Merged_user_paths_are_null_when_nobody_chose_any()
    {
        Assert.Null(ComponentServiceBuilder.MergeUserPaths(Current(), GameStudio.Platform.Policy.MachinePolicy.None));
    }

    [Fact]
    public void Merged_user_paths_skip_blank_entries()
    {
        var settings = Current() with
        {
            ComponentPaths = new Dictionary<string, string> { ["postgresql"] = "  " },
        };

        Assert.Null(ComponentServiceBuilder.MergeUserPaths(settings, GameStudio.Platform.Policy.MachinePolicy.None));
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
        try
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // The test never created it.
        }
    }
}
