using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The settings page: workspace root, connection string, startup migrations
/// and the theme mode. Theme changes apply immediately.
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IThemeService _themeService;

    /// <summary>Initializes a new instance of the <see cref="SettingsViewModel"/> class.</summary>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="themeService">The theme service.</param>
    public SettingsViewModel(ISettingsService settingsService, IThemeService themeService)
    {
        _settingsService = settingsService;
        _themeService = themeService;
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

    /// <summary>Gets or sets the root folder of the generated project workspaces.</summary>
    [ObservableProperty]
    private string _workspaceRoot = AppSettings.Default.WorkspaceRoot;

    /// <summary>Gets or sets the database connection string.</summary>
    [ObservableProperty]
    private string _connectionString = AppSettings.Default.ConnectionString;

    /// <summary>Gets or sets a value indicating whether migrations run on startup.</summary>
    [ObservableProperty]
    private bool _applyMigrationsOnStartup = AppSettings.Default.ApplyMigrationsOnStartup;

    /// <summary>Gets or sets the theme mode.</summary>
    [ObservableProperty]
    private string _themeMode = AppSettings.Default.ThemeMode;

    /// <inheritdoc />
    public override Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = _settingsService.Load();
        WorkspaceRoot = settings.WorkspaceRoot;
        ConnectionString = settings.ConnectionString;
        ApplyMigrationsOnStartup = settings.ApplyMigrationsOnStartup;
        ThemeMode = settings.ThemeMode;
        StatusMessage = string.Empty;
        return Task.CompletedTask;
    }

    /// <summary>Persists the settings and applies the selected theme.</summary>
    /// <returns>A command that saves the settings.</returns>
    [RelayCommand]
    private void Save()
    {
        var settings = new AppSettings(WorkspaceRoot.Trim(), ConnectionString.Trim(), ApplyMigrationsOnStartup, ThemeMode);
        _settingsService.Save(settings);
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
}
