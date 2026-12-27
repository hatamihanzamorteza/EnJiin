using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The settings page: general settings (workspace, theme) plus the
/// sections that own their own persistence - the component storage
/// table, updates, the database, about and diagnostics. Each section is
/// a view model behind the same command-line and component services the
/// rest of the application uses; the view contains no logic.
/// </summary>
public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly IThemeService _themeService;

    /// <summary>
    /// Initializes the settings page.
    /// </summary>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="themeService">The theme service.</param>
    /// <param name="storage">The component storage section.</param>
    /// <param name="updates">The updates section.</param>
    /// <param name="database">The database section.</param>
    /// <param name="about">The about section.</param>
    /// <param name="diagnostics">The diagnostics section.</param>
    public SettingsViewModel(
        ISettingsService settingsService,
        IThemeService themeService,
        ComponentStorageViewModel storage,
        UpdatesSettingsViewModel updates,
        DatabaseSettingsViewModel database,
        AboutViewModel about,
        DiagnosticsViewModel diagnostics)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _themeService = themeService ?? throw new ArgumentNullException(nameof(themeService));
        Storage = storage ?? throw new ArgumentNullException(nameof(storage));
        Updates = updates ?? throw new ArgumentNullException(nameof(updates));
        Database = database ?? throw new ArgumentNullException(nameof(database));
        About = about ?? throw new ArgumentNullException(nameof(about));
        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Settings";

    /// <summary>Gets the component storage section.</summary>
    public ComponentStorageViewModel Storage { get; }

    /// <summary>Gets the updates section.</summary>
    public UpdatesSettingsViewModel Updates { get; }

    /// <summary>Gets the database section.</summary>
    public DatabaseSettingsViewModel Database { get; }

    /// <summary>Gets the about section.</summary>
    public AboutViewModel About { get; }

    /// <summary>Gets the diagnostics section.</summary>
    public DiagnosticsViewModel Diagnostics { get; }

    /// <summary>Gets the selectable theme modes.</summary>
    public IReadOnlyList<string> ThemeModes { get; } =
    [
        IThemeService.SystemMode,
        IThemeService.LightMode,
        IThemeService.DarkMode,
    ];

    /// <summary>Gets or sets the root folder of the generated project workspaces.</summary>
    [ObservableProperty]
    private string _workspaceRoot = string.Empty;

    /// <summary>Gets or sets the theme mode.</summary>
    [ObservableProperty]
    private string _themeMode = AppSettings.Default.ThemeMode;

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = _settingsService.Load();
        WorkspaceRoot = settings.WorkspaceRoot;
        ThemeMode = settings.ThemeMode;
        Storage.DatabaseMode = settings.DatabaseMode;
        await Task.WhenAll(
            Storage.LoadAsync(cancellationToken),
            Updates.LoadAsync(cancellationToken),
            Database.LoadAsync(cancellationToken),
            About.LoadAsync(cancellationToken),
            Diagnostics.LoadAsync(cancellationToken)).ConfigureAwait(true);
    }

    /// <summary>Persists the general settings and applies the theme.</summary>
    /// <returns>A command that saves the settings.</returns>
    [RelayCommand]
    private void Save()
    {
        var settings = _settingsService.Load();
        _settingsService.Save(settings with { WorkspaceRoot = WorkspaceRoot.Trim() });
        _themeService.Apply(ThemeMode);
        StatusMessage = "Settings saved. The workspace applies to new projects.";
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
