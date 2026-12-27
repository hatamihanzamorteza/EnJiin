using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The updates page of the settings: the channel, the update behaviour,
/// when the last check happened, a Check-now button with the result and
/// the offered release notes. Checking runs through the same update
/// service the banner and the command line use; no logic lives in the
/// view.
/// </summary>
public sealed partial class UpdatesSettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IUpdateSettingsService _updates;

    /// <summary>
    /// Initializes the updates page.
    /// </summary>
    /// <param name="settingsService">Persists the channel and the update behaviour.</param>
    /// <param name="updates">Checks the feed and reports the last check.</param>
    public UpdatesSettingsViewModel(ISettingsService settingsService, IUpdateSettingsService updates)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _updates = updates ?? throw new ArgumentNullException(nameof(updates));
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Updates";

    /// <summary>Gets the selectable update channels.</summary>
    public IReadOnlyList<string> UpdateChannels { get; } =
    [
        AppSettings.DefaultUpdateChannel,
        "Beta",
        "Nightly",
    ];

    /// <summary>Gets the selectable update behaviours in display order.</summary>
    public IReadOnlyList<string> UpdateBehaviours { get; } =
    [
        UpdateBehaviourNames.Automatic,
        UpdateBehaviourNames.Prompt,
        UpdateBehaviourNames.Manual,
        UpdateBehaviourNames.Disabled,
    ];

    /// <summary>Gets or sets the update channel.</summary>
    [ObservableProperty]
    private string _updateChannel = AppSettings.DefaultUpdateChannel;

    /// <summary>Gets or sets the update behaviour.</summary>
    [ObservableProperty]
    private string _updateBehaviour = UpdateBehaviourNames.Prompt;

    /// <summary>Gets or sets the text of the last check, in plain language.</summary>
    [ObservableProperty]
    private string _lastCheckText = "Never checked.";

    /// <summary>Gets or sets the offered release notes, when a check found an update.</summary>
    [ObservableProperty]
    private string _releaseNotes = string.Empty;


    /// <summary>
    /// Gets a value indicating whether release notes are available to
    /// show.
    /// </summary>
    public bool HasReleaseNotes => ReleaseNotes.Length > 0;

    /// <inheritdoc />
    public override Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = _settingsService.Load();
        UpdateChannel = string.IsNullOrWhiteSpace(settings.UpdateChannel)
            ? AppSettings.DefaultUpdateChannel
            : settings.UpdateChannel;
        UpdateBehaviour = settings.UpdateMode switch
        {
            "Automatic" => UpdateBehaviourNames.Automatic,
            "Manual" => UpdateBehaviourNames.Manual,
            "Disabled" => UpdateBehaviourNames.Disabled,
            _ => UpdateBehaviourNames.Prompt,
        };
        LastCheckText = _updates.LastCheckUtc is { } lastCheck
            ? $"Last checked {lastCheck.ToLocalTime():yyyy-MM-dd HH:mm}."
            : "Never checked.";
        return Task.CompletedTask;
    }

    /// <summary>Persists the channel and the behaviour.</summary>
    /// <returns>A command that saves the settings.</returns>
    [RelayCommand]
    private void Save()
    {
        var settings = _settingsService.Load();
        _settingsService.Save(settings with
        {
            UpdateChannel = UpdateChannel,
            UpdateMode = UpdateBehaviour switch
            {
                UpdateBehaviourNames.Automatic => "Automatic",
                UpdateBehaviourNames.Manual => "Manual",
                UpdateBehaviourNames.Disabled => "Disabled",
                _ => null,
            },
        });

        StatusMessage = "Update settings saved.";
    }

    /// <summary>Checks the feed now and shows what it found.</summary>
    /// <returns>A command that runs the check.</returns>
    [RelayCommand]
    private async Task CheckNowAsync()
    {
        IsBusy = true;
        StatusMessage = "Checking for updates...";
        try
        {
            var availability = await _updates.CheckNowAsync(CancellationToken.None).ConfigureAwait(true);

            LastCheckText = _updates.LastCheckUtc is { } lastCheck
                ? $"Last checked {lastCheck.ToLocalTime():yyyy-MM-dd HH:mm}."
                : "Never checked.";

            if (availability.UpdateAvailable && availability.AvailableVersion is { } version)
            {
                StatusMessage = $"EnJiin {version} is available.";
                ReleaseNotes = availability.ReleaseNotes ?? string.Empty;
            }
            else if (availability.SkippedReason is { } skipped)
            {
                StatusMessage = "The check was skipped: " + skipped;
                ReleaseNotes = string.Empty;
            }
            else if (availability.FailureReason is { } failed)
            {
                StatusMessage = "The check failed: " + failed;
                ReleaseNotes = string.Empty;
            }
            else if (availability.PendingRestart)
            {
                StatusMessage = "An update is downloaded and applies the next time EnJiin starts.";
                ReleaseNotes = string.Empty;
            }
            else
            {
                StatusMessage = "EnJiin is up to date.";
                ReleaseNotes = string.Empty;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnReleaseNotesChanged(string value)
    {
        OnPropertyChanged(nameof(HasReleaseNotes));
    }

    /// <summary>Display names of the update behaviours.</summary>
    public static class UpdateBehaviourNames
    {
        /// <summary>Download and apply on exit without asking.</summary>
        public const string Automatic = "Download and apply automatically";

        /// <summary>Download and ask before applying. The default.</summary>
        public const string Prompt = "Download, then ask before applying";

        /// <summary>Only check when requested here.</summary>
        public const string Manual = "Only check when I ask";

        /// <summary>Never check.</summary>
        public const string Disabled = "Never check";
    }
}
