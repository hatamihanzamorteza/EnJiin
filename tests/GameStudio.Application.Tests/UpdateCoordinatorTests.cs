using GameStudio.Application;
using Xunit;

namespace GameStudio.Application.Tests;

/// <summary>
/// The update coordinator's policy: mode resolution (machine policy wins),
/// rate limiting, quiet failure backoff, the minimum supported version
/// floor, and what each mode does with an available update. Everything
/// runs against fakes: no Velopack, no timers, no network.
/// </summary>
public class UpdateCoordinatorTests
{
    private readonly FakeUpdateService _service = new();
    private readonly FakeStateStore _state = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));

    private UpdateCoordinator NewCoordinator() => new(_service, _state, _clock);

    [Fact]
    public void ResolveMode_prefers_the_policy_over_the_user_setting()
    {
        Assert.Equal(UpdateMode.Disabled, UpdateCoordinator.ResolveMode("disabled", "automatic"));
        Assert.Equal(UpdateMode.Automatic, UpdateCoordinator.ResolveMode(null, "automatic"));
        Assert.Equal(UpdateMode.Prompt, UpdateCoordinator.ResolveMode(null, null));
        Assert.Equal(UpdateMode.Prompt, UpdateCoordinator.ResolveMode("nonsense", null));
    }

    [Fact]
    public async Task A_development_run_never_checks_the_feed()
    {
        _service.IsInstalled = false;
        _service.AvailableVersion = "1.0.0";

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Automatic, CancellationToken.None);

        Assert.False(outcome.Availability.Checked);
        Assert.Equal(UpdateAction.None, outcome.Action);
        Assert.Equal(0, _service.CheckCalls);
    }

    [Fact]
    public async Task Disabled_and_manual_modes_do_not_check_on_schedule()
    {
        _service.IsInstalled = true;
        var coordinator = NewCoordinator();

        var disabled = await coordinator.RunScheduledCheckAsync(UpdateMode.Disabled, CancellationToken.None);
        var manual = await coordinator.RunScheduledCheckAsync(UpdateMode.Manual, CancellationToken.None);

        Assert.False(disabled.Availability.Checked);
        Assert.False(manual.Availability.Checked);
        Assert.Equal(0, _service.CheckCalls);
    }

    [Fact]
    public async Task A_recent_check_is_not_repeated()
    {
        _service.IsInstalled = true;
        _state.Record = _state.Record with { LastCheckUtc = _clock.GetUtcNow() };

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Prompt, CancellationToken.None);

        Assert.False(outcome.Availability.Checked);
        Assert.Contains("recent", outcome.Availability.SkippedReason, StringComparison.Ordinal);
        Assert.Equal(0, _service.CheckCalls);
    }

    [Fact]
    public async Task The_interval_elapses_back_into_a_check()
    {
        _service.IsInstalled = true;
        _state.Record = _state.Record with { LastCheckUtc = _clock.GetUtcNow() - UpdateCoordinator.CheckInterval };

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Prompt, CancellationToken.None);

        Assert.True(outcome.Availability.Checked);
        Assert.Equal(1, _service.CheckCalls);
    }

    [Fact]
    public void Failures_back_off_by_doubling()
    {
        _service.IsInstalled = true;
        var coordinator = NewCoordinator();

        // One failure: the next check waits double the interval.
        _state.Record = _state.Record with
        {
            LastCheckUtc = _clock.GetUtcNow() - UpdateCoordinator.CheckInterval,
            ConsecutiveFailures = 1,
        };
        Assert.False(coordinator.IsCheckDue(_state.Record));

        _clock.Advance(UpdateCoordinator.CheckInterval);
        Assert.True(coordinator.IsCheckDue(_state.Record));

        // Four failures: capped at the maximum backoff.
        _state.Record = _state.Record with { ConsecutiveFailures = 4 };
        _clock.Advance(UpdateCoordinator.MaxBackoff);
        Assert.True(coordinator.IsCheckDue(_state.Record));
    }

    [Fact]
    public async Task A_failed_check_is_quiet_but_recorded()
    {
        _service.IsInstalled = true;
        _service.CheckFailure = "the remote server returned an error: (404) Not Found";

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Prompt, CancellationToken.None);

        Assert.False(outcome.Availability.Checked);
        Assert.Equal(UpdateAction.None, outcome.Action);
        Assert.Contains("404", outcome.Availability.FailureReason, StringComparison.Ordinal);
        Assert.Equal(1, _state.Record.ConsecutiveFailures);
        Assert.NotNull(_state.Record.LastCheckUtc);
    }

    [Fact]
    public async Task A_successful_check_resets_the_failure_count()
    {
        _service.IsInstalled = true;
        // Far enough back that even the failure backoff has elapsed.
        _state.Record = _state.Record with
        {
            ConsecutiveFailures = 3,
            LastFailureReason = "old",
            LastCheckUtc = _clock.GetUtcNow() - UpdateCoordinator.MaxBackoff - UpdateCoordinator.CheckInterval,
        };

        await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Prompt, CancellationToken.None);

        Assert.Equal(0, _state.Record.ConsecutiveFailures);
        Assert.Null(_state.Record.LastFailureReason);
    }

    [Fact]
    public async Task Prompt_mode_notifies_the_user_without_downloading()
    {
        _service.IsInstalled = true;
        _service.AvailableVersion = "1.1.0";
        _service.ReleaseNotes = "Fixes the import dialog.";

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Prompt, CancellationToken.None);

        Assert.True(outcome.Availability.UpdateAvailable);
        Assert.Equal(UpdateAction.NotifyUser, outcome.Action);
        Assert.Equal(0, _service.DownloadCalls);
    }

    [Fact]
    public async Task Automatic_mode_downloads_and_applies_on_exit()
    {
        _service.IsInstalled = true;
        _service.AvailableVersion = "1.1.0";
        _service.DownloadSucceeds = true;

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Automatic, CancellationToken.None);

        Assert.Equal(UpdateAction.AppliedOnExit, outcome.Action);
        Assert.Equal(1, _service.DownloadCalls);
        Assert.Equal(1, _service.ApplyOnExitCalls);
        Assert.Equal(0, _service.ApplyAndRestartCalls);
    }

    [Fact]
    public async Task A_failed_download_in_automatic_mode_is_quiet()
    {
        _service.IsInstalled = true;
        _service.AvailableVersion = "1.1.0";
        _service.DownloadSucceeds = false;

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Automatic, CancellationToken.None);

        Assert.Equal(UpdateAction.None, outcome.Action);
        Assert.Equal(1, _service.DownloadCalls);
        Assert.Equal(0, _service.ApplyOnExitCalls);
    }

    [Fact]
    public async Task An_offered_version_below_the_minimum_is_refused()
    {
        _service.IsInstalled = true;
        _service.AvailableVersion = "0.0.9";

        var outcome = await NewCoordinator().RunScheduledCheckAsync(UpdateMode.Automatic, CancellationToken.None);

        Assert.False(outcome.Availability.UpdateAvailable);
        Assert.Contains("minimum supported", outcome.Availability.SkippedReason, StringComparison.Ordinal);
        Assert.Equal(0, _service.DownloadCalls);
    }

    [Fact]
    public async Task A_manual_check_bypasses_the_interval_but_not_a_disabled_policy()
    {
        _service.IsInstalled = true;
        _state.Record = _state.Record with { LastCheckUtc = _clock.GetUtcNow() };

        var fresh = await NewCoordinator().CheckNowAsync(null, CancellationToken.None);
        Assert.True(fresh.Availability.Checked);
        Assert.Equal(1, _service.CheckCalls);

        var disabled = await NewCoordinator().CheckNowAsync("disabled", CancellationToken.None);
        Assert.False(disabled.Availability.Checked);
        Assert.Contains("machine policy", disabled.Availability.SkippedReason, StringComparison.Ordinal);
        Assert.Equal(1, _service.CheckCalls);
    }

    private sealed class FakeUpdateService : IUpdateService
    {
        public bool IsInstalled { get; set; }

        public string? CurrentVersion { get; set; } = "1.0.0";

        public string? AvailableVersion { get; set; }

        public string? ReleaseNotes { get; set; }

        public string? CheckFailure { get; set; }

        public bool DownloadSucceeds { get; set; } = true;

        public int CheckCalls { get; private set; }

        public int DownloadCalls { get; private set; }

        public int ApplyOnExitCalls { get; private set; }

        public int ApplyAndRestartCalls { get; private set; }

        public Task<UpdateAvailability> CheckForUpdateAsync(CancellationToken cancellationToken)
        {
            CheckCalls++;
            if (CheckFailure is not null)
            {
                return Task.FromResult(UpdateAvailability.Failed(CheckFailure));
            }

            if (AvailableVersion is null)
            {
                return Task.FromResult(new UpdateAvailability(
                    Checked: true, IsInstalled: true, UpdateAvailable: false,
                    CurrentVersion: CurrentVersion, AvailableVersion: null, ReleaseNotes: null,
                    IsDowngrade: false, PendingRestart: false));
            }

            return Task.FromResult(new UpdateAvailability(
                Checked: true, IsInstalled: true, UpdateAvailable: true,
                CurrentVersion: CurrentVersion, AvailableVersion: AvailableVersion,
                ReleaseNotes: ReleaseNotes, IsDowngrade: false, PendingRestart: false));
        }

        public Task<bool> DownloadUpdateAsync(Action<int>? progress, CancellationToken cancellationToken)
        {
            DownloadCalls++;
            progress?.Invoke(100);
            return Task.FromResult(DownloadSucceeds);
        }

        public void ApplyAndRestart() => ApplyAndRestartCalls++;

        public void ApplyOnExit() => ApplyOnExitCalls++;
    }

    private sealed class FakeStateStore : IUpdateStateStore
    {
        public UpdateStateRecord Record { get; set; } = new();

        public UpdateStateRecord Load() => Record;

        public void Save(UpdateStateRecord state) => Record = state;
    }

    private sealed class FakeClock : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FakeClock(DateTimeOffset start) => _utcNow = start;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan time) => _utcNow += time;
    }
}
