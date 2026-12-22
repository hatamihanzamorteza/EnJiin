using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The "Restart to update" banner: what the shell shows when the update
/// coordinator found an update and the effective mode says the user
/// decides. Restart downloads the update (if not already downloaded)
/// with progress, then applies it and relaunches. Dismiss hides the
/// banner until the next check finds an update again. The view model
/// knows nothing about Velopack; it drives the application port.
/// </summary>
public sealed partial class UpdateBannerViewModel : ViewModelBase
{
    private readonly IUpdateService? _updateService;

    /// <summary>
    /// Initializes the banner.
    /// </summary>
    /// <param name="updateService">The update port, when the shell provides one; null in tests and designer runs.</param>
    public UpdateBannerViewModel(IUpdateService? updateService = null)
    {
        _updateService = updateService;
    }

    /// <summary>Gets or sets a value indicating whether the banner is shown.</summary>
    [ObservableProperty]
    private bool _isVisible;

    /// <summary>Gets or sets the version the banner offers.</summary>
    [ObservableProperty]
    private string _version = string.Empty;

    /// <summary>Gets or sets the release notes of the offered version.</summary>
    [ObservableProperty]
    private string _releaseNotes = string.Empty;

    /// <summary>Gets or sets a value indicating whether the update already downloaded and applies on exit.</summary>
    [ObservableProperty]
    private bool _appliesOnExit;

    /// <summary>Gets or sets a value indicating whether a download is running.</summary>
    [ObservableProperty]
    private bool _isDownloading;

    /// <summary>Gets or sets the download progress, 0-100.</summary>
    [ObservableProperty]
    private int _downloadProgress;

    /// <summary>Gets or sets the status line under the banner title.</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>Gets the command that applies the update and restarts.</summary>
    [RelayCommand]
    private async Task RestartToUpdateAsync()
    {
        if (_updateService is null)
        {
            return;
        }

        try
        {
            // An update that already downloaded (pending restart) applies
            // immediately; otherwise download first, with progress.
            if (AppliesOnExit)
            {
                IsDownloading = false;
                StatusText = "Restarting to update...";
                _updateService.ApplyAndRestart();
                return;
            }

            IsDownloading = true;
            StatusText = "Downloading the update...";
            var downloaded = await Task.Run(() =>
                _updateService.DownloadUpdateAsync(
                    progress => DownloadProgress = progress,
                    CancellationToken.None)).ConfigureAwait(true);

            IsDownloading = false;
            if (downloaded)
            {
                StatusText = "Restarting to update...";
                _updateService.ApplyAndRestart();
            }
            else
            {
                // The download failed; the next scheduled check retries.
                StatusText = "The download did not finish. EnJiin will try again later.";
            }
        }
        catch (Exception)
        {
            IsDownloading = false;
            StatusText = "The update could not be applied. EnJiin will try again later.";
        }
    }

    /// <summary>Gets the command that hides the banner.</summary>
    [RelayCommand]
    private void Dismiss() => IsVisible = false;

    /// <summary>
    /// Shows the banner for an available update.
    /// </summary>
    /// <param name="availability">What the check found.</param>
    public void ShowFor(UpdateAvailability availability)
    {
        ArgumentNullException.ThrowIfNull(availability);

        if (!availability.UpdateAvailable)
        {
            IsVisible = false;
            return;
        }

        Version = availability.AvailableVersion ?? string.Empty;
        ReleaseNotes = availability.ReleaseNotes ?? string.Empty;
        AppliesOnExit = availability.PendingRestart;
        StatusText = availability.PendingRestart
            ? "The update is downloaded and applies when EnJiin exits."
            : $"Version {Version} is available.";
        IsVisible = true;
    }
}
