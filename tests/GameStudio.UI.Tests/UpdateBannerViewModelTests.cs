using GameStudio.Application;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// The "Restart to update" banner: what it shows for an available
/// update, dismissal, and the restart flow through a fake update port -
/// including the already-downloaded path and a failed download that
/// leaves a quiet status line instead of an error.
/// </summary>
public class UpdateBannerViewModelTests
{
    [Fact]
    public void ShowFor_hides_the_banner_when_no_update_is_available()
    {
        var banner = new UpdateBannerViewModel();

        banner.ShowFor(NoUpdate());

        Assert.False(banner.IsVisible);
    }

    [Fact]
    public void ShowFor_displays_version_and_notes()
    {
        var banner = new UpdateBannerViewModel();

        banner.ShowFor(new UpdateAvailability(
            Checked: true, IsInstalled: true, UpdateAvailable: true,
            CurrentVersion: "1.0.0", AvailableVersion: "1.1.0",
            ReleaseNotes: "Fixes the import dialog.", IsDowngrade: false,
            PendingRestart: false));

        Assert.True(banner.IsVisible);
        Assert.Equal("1.1.0", banner.Version);
        Assert.Equal("Fixes the import dialog.", banner.ReleaseNotes);
        Assert.False(banner.AppliesOnExit);
        Assert.Contains("1.1.0", banner.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowFor_marks_an_already_downloaded_update()
    {
        var banner = new UpdateBannerViewModel();

        banner.ShowFor(new UpdateAvailability(
            Checked: true, IsInstalled: true, UpdateAvailable: true,
            CurrentVersion: "1.0.0", AvailableVersion: "1.1.0",
            ReleaseNotes: null, IsDowngrade: false, PendingRestart: true));

        Assert.True(banner.AppliesOnExit);
        Assert.Contains("exits", banner.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void Dismiss_hides_the_banner()
    {
        var banner = new UpdateBannerViewModel();
        banner.ShowFor(Available());

        banner.DismissCommand.Execute(null);

        Assert.False(banner.IsVisible);
    }

    [Fact]
    public async Task RestartToUpdate_downloads_and_restarts()
    {
        var service = new FakeUpdateService { DownloadSucceeds = true };
        var banner = new UpdateBannerViewModel(service);
        banner.ShowFor(Available());

        await banner.RestartToUpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, service.DownloadCalls);
        Assert.Equal(1, service.ApplyAndRestartCalls);
        Assert.False(banner.IsDownloading);
    }

    [Fact]
    public async Task RestartToUpdate_applies_without_downloading_when_ready()
    {
        var service = new FakeUpdateService();
        var banner = new UpdateBannerViewModel(service);
        banner.ShowFor(new UpdateAvailability(
            Checked: true, IsInstalled: true, UpdateAvailable: true,
            CurrentVersion: "1.0.0", AvailableVersion: "1.1.0",
            ReleaseNotes: null, IsDowngrade: false, PendingRestart: true));

        await banner.RestartToUpdateCommand.ExecuteAsync(null);

        Assert.Equal(0, service.DownloadCalls);
        Assert.Equal(1, service.ApplyAndRestartCalls);
    }

    [Fact]
    public async Task A_failed_download_leaves_a_quiet_status()
    {
        var service = new FakeUpdateService { DownloadSucceeds = false };
        var banner = new UpdateBannerViewModel(service);
        banner.ShowFor(Available());

        await banner.RestartToUpdateCommand.ExecuteAsync(null);

        Assert.Equal(1, service.DownloadCalls);
        Assert.Equal(0, service.ApplyAndRestartCalls);
        Assert.False(banner.IsDownloading);
        Assert.Contains("try again", banner.StatusText, StringComparison.Ordinal);
    }

    private static UpdateAvailability Available() => new(
        Checked: true, IsInstalled: true, UpdateAvailable: true,
        CurrentVersion: "1.0.0", AvailableVersion: "1.1.0",
        ReleaseNotes: null, IsDowngrade: false, PendingRestart: false);

    private static UpdateAvailability NoUpdate() => new(
        Checked: true, IsInstalled: true, UpdateAvailable: false,
        CurrentVersion: "1.0.0", AvailableVersion: null,
        ReleaseNotes: null, IsDowngrade: false, PendingRestart: false);

    private sealed class FakeUpdateService : IUpdateService
    {
        public bool DownloadSucceeds { get; set; } = true;

        public int DownloadCalls { get; private set; }

        public int ApplyAndRestartCalls { get; private set; }

        public bool IsInstalled => true;

        public string? CurrentVersion => "1.0.0";

        public Task<UpdateAvailability> CheckForUpdateAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Available());

        public Task<bool> DownloadUpdateAsync(Action<int>? progress, CancellationToken cancellationToken)
        {
            DownloadCalls++;
            progress?.Invoke(100);
            return Task.FromResult(DownloadSucceeds);
        }

        public void ApplyAndRestart() => ApplyAndRestartCalls++;

        public void ApplyOnExit() => throw new InvalidOperationException("the banner restarts, it does not apply on exit");
    }
}
