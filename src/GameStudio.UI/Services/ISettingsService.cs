namespace GameStudio.UI.Services;

/// <summary>
/// Persists the application settings of the desktop client.
/// </summary>
public interface ISettingsService
{
    /// <summary>Loads the settings; a missing or unreadable file yields <see cref="AppSettings.Default"/>.</summary>
    /// <returns>The current settings.</returns>
    AppSettings Load();

    /// <summary>Saves the settings, creating the settings directory when needed.</summary>
    /// <param name="settings">The settings to persist.</param>
    void Save(AppSettings settings);
}
