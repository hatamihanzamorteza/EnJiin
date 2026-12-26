using System.Text.Json;
using GameStudio.Application;
using GameStudio.Desktop.Cli;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The headless update commands: exit codes, prose, JSON and the
/// policy refusals, all against fakes of the update port.
/// </summary>
public class UpdateCliTests
{
    private readonly FakeUpdateService _service = new();
    private readonly FakeStateStore _state = new();
    private readonly StringWriter _output = new();

    private UpdateCli CreateCli(string? policyMode = null, string? userMode = null, bool offline = false)
    {
        var coordinator = new UpdateCoordinator(_service, _state);
        return new UpdateCli(_service, coordinator, _state, policyMode, userMode, offline, _output);
    }

    private string Output => _output.ToString();

    private JsonDocument OutputJson() => JsonDocument.Parse(Output);

    [Fact]
    public void Check_reports_up_to_date_and_exits_zero()
    {
        _service.AvailableVersion = null;

        var exit = CreateCli().Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("is up to date", Output);
        Assert.NotNull(_state.Record.LastCheckUtc);
    }

    [Fact]
    public void Check_reports_an_available_update_and_exits_three()
    {
        var exit = CreateCli().Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(3, exit);
        Assert.Contains("0.1.0 -> 0.1.1", Output);
    }

    [Fact]
    public void Check_json_names_the_available_version()
    {
        _service.ReleaseNotes = "## 0.1.1\nFixes.";

        var exit = CreateCli().Check(new UpdateCliOptions(Json: true), CancellationToken.None);

        Assert.Equal(3, exit);
        using var json = OutputJson();
        var root = json.RootElement;
        Assert.Equal("check", root.GetProperty("command").GetString());
        Assert.Equal("Stable", root.GetProperty("channel").GetString());
        Assert.True(root.GetProperty("updateAvailable").GetBoolean());
        Assert.Equal("0.1.1", root.GetProperty("availableVersion").GetString());
        Assert.Equal("0.1.0", root.GetProperty("currentVersion").GetString());
        Assert.Equal("## 0.1.1\nFixes.", root.GetProperty("notes").GetString());
    }

    [Fact]
    public void Check_fails_quietly_when_the_feed_is_unreachable()
    {
        _service.CheckFailure = "404 (Not Found)";

        var exit = CreateCli().Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("Update feed unavailable: 404 (Not Found)", Output);
        Assert.DoesNotContain("Exception", Output);
        Assert.Equal(1, _state.Record.ConsecutiveFailures);
    }

    [Fact]
    public void Check_refuses_when_updates_are_disabled_by_machine_policy()
    {
        var exit = CreateCli(policyMode: "disabled").Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("disabled by machine policy", Output);
        Assert.Equal(0, _service.CheckCalls);
    }

    [Fact]
    public void Check_refuses_when_the_offline_policy_is_set()
    {
        var exit = CreateCli(offline: true).Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("offline policy", Output);
        Assert.Equal(0, _service.CheckCalls);
    }

    [Fact]
    public void Check_reports_not_installed_without_contacting_the_feed()
    {
        _service.IsInstalled = false;

        var exit = CreateCli().Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(4, exit);
        Assert.Contains("not an installed application", Output);
        Assert.Equal(0, _service.CheckCalls);
    }

    [Fact]
    public void Check_skips_an_offered_version_below_the_minimum_supported()
    {
        _service.AvailableVersion = "0.0.9";

        var exit = CreateCli().Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("below the minimum supported", Output);
    }

    [Fact]
    public void A_user_disabled_setting_does_not_block_an_explicit_command()
    {
        var exit = CreateCli(userMode: "disabled").Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(3, exit);
        Assert.Equal(1, _service.CheckCalls);
    }

    [Fact]
    public void Check_reports_a_pending_restart_as_an_unapplied_update()
    {
        _service.PendingRestart = true;

        var exit = CreateCli().Check(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(3, exit);
        Assert.Contains("applies the next time EnJiin exits", Output);
    }

    [Fact]
    public void Download_downloads_the_update_and_exits_zero()
    {
        var exit = CreateCli().Download(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(1, _service.DownloadCalls);
        Assert.Contains("Downloaded EnJiin 0.1.1", Output);
        Assert.Contains("100%", Output);
    }

    [Fact]
    public void Download_json_has_no_progress_lines()
    {
        var exit = CreateCli().Download(new UpdateCliOptions(Json: true), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain("%", Output);
        using var json = OutputJson();
        Assert.Equal("download", json.RootElement.GetProperty("command").GetString());
        Assert.Equal("0.1.1", json.RootElement.GetProperty("availableVersion").GetString());
    }

    [Fact]
    public void Download_fails_quietly_when_the_feed_is_unreachable()
    {
        _service.CheckFailure = "connection refused";

        var exit = CreateCli().Download(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Equal(0, _service.DownloadCalls);
        Assert.Contains("Update feed unavailable: connection refused", Output);
    }

    [Fact]
    public void Download_reports_nothing_to_do_when_current()
    {
        _service.AvailableVersion = null;

        var exit = CreateCli().Download(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(0, _service.DownloadCalls);
        Assert.Contains("already up to date", Output);
    }

    [Fact]
    public void Download_reports_an_already_downloaded_update()
    {
        _service.PendingRestart = true;

        var exit = CreateCli().Download(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(0, _service.DownloadCalls);
        Assert.Contains("already downloaded", Output);
    }

    [Fact]
    public void Download_refuses_when_not_installed()
    {
        _service.IsInstalled = false;

        var exit = CreateCli().Download(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(4, exit);
        Assert.Equal(0, _service.DownloadCalls);
    }

    [Fact]
    public void Apply_stages_the_update_on_exit_with_no_restart()
    {
        var exit = CreateCli().Apply(new UpdateCliOptions(NoRestart: true), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.True(_service.ApplyOnExitCalled);
        Assert.False(_service.ApplyAndRestartCalled);
        Assert.Equal(1, _service.DownloadCalls);
        Assert.Contains("will be applied when this EnJiin process exits", Output);
    }

    [Fact]
    public void Apply_applies_and_restarts_by_default()
    {
        var exit = CreateCli().Apply(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.True(_service.ApplyAndRestartCalled);
        Assert.False(_service.ApplyOnExitCalled);
        Assert.Contains("restarts as the new version", Output);
    }

    [Fact]
    public void Apply_reports_already_current_without_touching_the_feed()
    {
        _service.AvailableVersion = null;

        var exit = CreateCli().Apply(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(0, _service.DownloadCalls);
        Assert.False(_service.ApplyOnExitCalled);
        Assert.Contains("already up to date", Output);
    }

    [Fact]
    public void Apply_does_not_download_or_apply_twice_when_a_restart_is_pending()
    {
        _service.PendingRestart = true;

        var exit = CreateCli().Apply(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal(0, _service.DownloadCalls);
        Assert.False(_service.ApplyAndRestartCalled);
        Assert.False(_service.ApplyOnExitCalled);
        Assert.Contains("already downloaded", Output);
    }

    [Fact]
    public void Apply_fails_quietly_when_the_download_fails()
    {
        _service.DownloadSucceeds = false;

        var exit = CreateCli().Apply(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.False(_service.ApplyAndRestartCalled);
        Assert.False(_service.ApplyOnExitCalled);
        Assert.Contains("did not download", Output);
    }

    [Fact]
    public void Apply_refuses_when_updates_are_disabled_by_machine_policy()
    {
        var exit = CreateCli(policyMode: "off").Apply(new UpdateCliOptions(), CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Equal(0, _service.CheckCalls);
        Assert.False(_service.ApplyAndRestartCalled);
    }

    [Fact]
    public void Status_reports_versions_channel_and_state()
    {
        _state.Record = _state.Record with { LastCheckUtc = new DateTimeOffset(2026, 12, 26, 6, 0, 0, TimeSpan.Zero), HealthyVersion = "0.1.0" };

        var exit = CreateCli().Status(new UpdateCliOptions());

        Assert.Equal(0, exit);
        Assert.Contains("Installed: yes", Output);
        Assert.Contains("Current version: 0.1.0", Output);
        Assert.Contains("Update channel: Stable", Output);
        Assert.Contains("Update mode: prompt", Output);
        Assert.Contains("Last update check: 2026-12-26 06:00 UTC", Output);
        Assert.Contains("Last healthy version: 0.1.0", Output);
    }

    [Fact]
    public void Status_json_names_the_versions_and_state()
    {
        var exit = CreateCli().Status(new UpdateCliOptions(Channel: "Beta", Json: true));

        Assert.Equal(0, exit);
        using var json = OutputJson();
        var root = json.RootElement;
        Assert.Equal("status", root.GetProperty("command").GetString());
        Assert.Equal("Beta", root.GetProperty("channel").GetString());
        Assert.True(root.GetProperty("installed").GetBoolean());
        Assert.Equal("0.1.0", root.GetProperty("currentVersion").GetString());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("productVersion").GetString()));
        Assert.Equal("prompt", root.GetProperty("updateMode").GetString());
    }

    [Fact]
    public void Status_reports_a_development_copy_without_contacting_the_feed()
    {
        _service.IsInstalled = false;
        _service.CurrentVersion = null;

        var exit = CreateCli().Status(new UpdateCliOptions());

        Assert.Equal(0, exit);
        Assert.Contains("Installed: no", Output);
        Assert.Contains("unknown (not installed)", Output);
        Assert.Equal(0, _service.CheckCalls);
    }

    private sealed class FakeUpdateService : IUpdateService
    {
        public bool IsInstalled { get; set; } = true;

        public string? CurrentVersion { get; set; } = "0.1.0";

        public string? AvailableVersion { get; set; } = "0.1.1";

        public string? ReleaseNotes { get; set; }

        public string? CheckFailure { get; set; }

        public bool DownloadSucceeds { get; set; } = true;

        public bool PendingRestart { get; set; }

        public int CheckCalls { get; private set; }

        public int DownloadCalls { get; private set; }

        public bool ApplyOnExitCalled { get; private set; }

        public bool ApplyAndRestartCalled { get; private set; }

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
                    CurrentVersion, AvailableVersion: null, ReleaseNotes: null,
                    IsDowngrade: false, PendingRestart: false));
            }

            return Task.FromResult(new UpdateAvailability(
                Checked: true, IsInstalled: true, UpdateAvailable: true,
                CurrentVersion, AvailableVersion, ReleaseNotes,
                IsDowngrade: false, PendingRestart));
        }

        public Task<bool> DownloadUpdateAsync(Action<int>? progress, CancellationToken cancellationToken)
        {
            DownloadCalls++;
            progress?.Invoke(100);
            return Task.FromResult(DownloadSucceeds);
        }

        public void ApplyAndRestart() => ApplyAndRestartCalled = true;

        public void ApplyOnExit() => ApplyOnExitCalled = true;
    }

    private sealed class FakeStateStore : IUpdateStateStore
    {
        public UpdateStateRecord Record { get; set; } = new();

        public UpdateStateRecord Load() => Record;

        public void Save(UpdateStateRecord state) => Record = state;
    }
}
