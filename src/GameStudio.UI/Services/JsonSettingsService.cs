using System.Text.Json;
using GameStudio.Application;

namespace GameStudio.UI.Services;

/// <summary>
/// Persists the settings as JSON under
/// <c>&lt;state root&gt;/settings.json</c> (the OS-standard per-user local
/// location), with one-time migration from the pre-2.0 location. Settings
/// are written atomically, and a corrupt file falls back to the defaults
/// instead of failing startup.
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _settingsPath;
    private readonly string? _legacySettingsPath;

    /// <summary>
    /// Initializes the service rooted at the state directory.
    /// </summary>
    /// <param name="stateRoot">The resolved state root.</param>
    public JsonSettingsService(string stateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        _settingsPath = Path.Combine(stateRoot, "settings.json");

        // Pre-2.0 builds stored settings under the roaming profile; used
        // only for the one-time migration.
        var legacyDirectory = Environment.GetFolderPath(
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        _legacySettingsPath = string.IsNullOrWhiteSpace(legacyDirectory)
            ? null
            : Path.Combine(legacyDirectory, "EnJiin", "settings.json");
    }

    /// <inheritdoc />
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                var migrated = TryLoadLegacy();
                if (migrated is not null)
                {
                    Save(migrated);
                    return migrated;
                }

                return AppSettings.Default;
            }

            using var stream = File.OpenRead(_settingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(stream);
            return Normalize(settings);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return AppSettings.Default;
        }
    }

    /// <inheritdoc />
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var directory = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _settingsPath + ".tmp";
        using (var stream = File.Create(temporaryPath))
        {
            JsonSerializer.Serialize(stream, settings, SerializerOptions);
        }

        File.Move(temporaryPath, _settingsPath, overwrite: true);
    }

    /// <inheritdoc />
    public bool Exists()
    {
        return File.Exists(_settingsPath);
    }

    private AppSettings? TryLoadLegacy()
    {
        if (_legacySettingsPath is null || !File.Exists(_legacySettingsPath))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(_legacySettingsPath);
            var legacy = JsonSerializer.Deserialize<LegacyAppSettings>(stream);
            if (legacy is null)
            {
                return null;
            }

            // The legacy file could carry a connection string with a
            // password; the caller stores it in the secret store. The
            // settings file itself keeps only the key.
            return new AppSettings(
                legacy.WorkspaceRoot ?? string.Empty,
                string.IsNullOrWhiteSpace(legacy.ConnectionString)
                    ? DatabaseMode.Managed
                    : DatabaseMode.External,
                AppSettings.ExternalDatabaseSecretKeyName,
                string.IsNullOrWhiteSpace(legacy.ThemeMode) ? IThemeService.SystemMode : legacy.ThemeMode,
                AppSettings.DefaultUpdateChannel,
                FirstRunCompleted: true);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static AppSettings Normalize(AppSettings? settings)
    {
        if (settings is null)
        {
            return AppSettings.Default;
        }

        return settings with
        {
            WorkspaceRoot = settings.WorkspaceRoot ?? string.Empty,
            ExternalDatabaseSecretKey = string.IsNullOrWhiteSpace(settings.ExternalDatabaseSecretKey)
                ? AppSettings.ExternalDatabaseSecretKeyName
                : settings.ExternalDatabaseSecretKey,
            ThemeMode = string.IsNullOrWhiteSpace(settings.ThemeMode)
                ? IThemeService.SystemMode
                : settings.ThemeMode,
            UpdateChannel = string.IsNullOrWhiteSpace(settings.UpdateChannel)
                ? AppSettings.DefaultUpdateChannel
                : settings.UpdateChannel,
        };
    }

    /// <summary>
    /// The pre-2.0 settings shape, used only to read the legacy file once.
    /// </summary>
    private sealed record LegacyAppSettings(
        string? WorkspaceRoot,
        string? ConnectionString,
        bool? ApplyMigrationsOnStartup,
        string? ThemeMode);
}
