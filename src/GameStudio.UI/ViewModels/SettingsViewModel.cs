using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;
using DbMode = GameStudio.Application.DatabaseMode;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The settings page: storage, database, theme and updates. Secrets are
/// handled by the secret store; the external connection string never lands
/// in the settings file.
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IThemeService _themeService;
    private readonly ISecretStore _secretStore;

    /// <summary>Initializes a new instance of the <see cref="SettingsViewModel"/> class.</summary>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="themeService">The theme service.</param>
    /// <param name="secretStore">The secret store persisting the external connection string.</param>
    public SettingsViewModel(
        ISettingsService settingsService,
        IThemeService themeService,
        ISecretStore secretStore)
    {
        _settingsService = settingsService;
        _themeService = themeService;
        _secretStore = secretStore;
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Settings";

    /// <summary>Gets the selectable theme modes.</summary>
    public IReadOnlyList<string> ThemeModes { get; } =
    [
        IThemeService.SystemMode,
        IThemeService.LightMode,
        IThemeService.DarkMode,
    ];

    /// <summary>Gets the selectable database modes.</summary>
    public IReadOnlyList<string> DatabaseModes { get; } =
    [
        DatabaseModeNames.Managed,
        DatabaseModeNames.External,
    ];

    /// <summary>Gets or sets the root folder of the generated project workspaces.</summary>
    [ObservableProperty]
    private string _workspaceRoot = string.Empty;

    /// <summary>Gets or sets the selected database mode.</summary>
    [ObservableProperty]
    private string _databaseMode = DatabaseModeNames.Managed;

    /// <summary>
    /// Gets or sets the external connection string. It is stored in the
    /// secret store when saving; blank keeps the stored one.
    /// </summary>
    [ObservableProperty]
    private string _externalConnectionString = string.Empty;

    /// <summary>Gets or sets the theme mode.</summary>
    [ObservableProperty]
    private string _themeMode = AppSettings.Default.ThemeMode;

    /// <summary>Gets or sets the update channel.</summary>
    [ObservableProperty]
    private string _updateChannel = AppSettings.DefaultUpdateChannel;

    /// <summary>Gets a value indicating whether the external connection settings apply.</summary>
    public bool IsExternalDatabase => DatabaseMode == DatabaseModeNames.External;

    /// <summary>Gets the selectable update channels.</summary>
    public IReadOnlyList<string> UpdateChannels { get; } =
    [
        AppSettings.DefaultUpdateChannel,
        "Beta",
        "Nightly",
    ];

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = _settingsService.Load();
        WorkspaceRoot = settings.WorkspaceRoot;
        DatabaseMode = settings.DatabaseMode == DbMode.External
            ? DatabaseModeNames.External
            : DatabaseModeNames.Managed;
        ThemeMode = settings.ThemeMode;
        UpdateChannel = settings.UpdateChannel;
        ExternalConnectionString = await _secretStore.LoadAsync(settings.ExternalDatabaseSecretKey)
            ?? string.Empty;
        StatusMessage = string.Empty;
    }

    /// <summary>Persists the settings, applies the theme and stores the connection string.</summary>
    /// <returns>A command that saves the settings.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        var mode = DatabaseMode == DatabaseModeNames.External
            ? DbMode.External
            : DbMode.Managed;

        var settings = new AppSettings(
            WorkspaceRoot.Trim(),
            mode,
            AppSettings.ExternalDatabaseSecretKeyName,
            ThemeMode,
            UpdateChannel.Trim(),
            FirstRunCompleted: true);
        _settingsService.Save(settings);

        if (mode == DbMode.External && !string.IsNullOrWhiteSpace(ExternalConnectionString))
        {
            await _secretStore.SaveAsync(
                settings.ExternalDatabaseSecretKey,
                ExternalConnectionString.Trim());
        }

        _themeService.Apply(ThemeMode);
        StatusMessage = "Settings saved.";
    }

    partial void OnThemeModeChanged(string value)
    {
        // Apply immediately so the user sees the effect before saving.
        if (ThemeModes.Contains(value, StringComparer.Ordinal))
        {
            _themeService.Apply(value);
        }
    }

    partial void OnDatabaseModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsExternalDatabase));
    }

    /// <summary>Display names of the database modes.</summary>
    public static class DatabaseModeNames
    {
        /// <summary>The private local instance.</summary>
        public const string Managed = "Managed (local)";

        /// <summary>An existing server supplied by the user.</summary>
        public const string External = "External server";
    }
}
