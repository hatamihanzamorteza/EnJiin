using System.Text.Json;

namespace GameStudio.UI.Services;

/// <summary>
/// Persists the settings as JSON at
/// <c>%APPDATA%/EnJiin/settings.json</c> (the platform application-data
/// directory with a sensible fallback).
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _settingsPath;

    /// <summary>Initializes a new instance of the <see cref="JsonSettingsService"/> class.</summary>
    public JsonSettingsService()
    {
        _settingsPath = Path.Combine(GetSettingsDirectory(), "settings.json");
    }

    /// <inheritdoc />
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return AppSettings.Default;
            }

            using var stream = File.OpenRead(_settingsPath);
            return JsonSerializer.Deserialize<AppSettings>(stream) ?? AppSettings.Default;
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

        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, SerializerOptions));
    }

    private static string GetSettingsDirectory()
    {
        return Path.Combine(GetApplicationDataDirectory(), "EnJiin");
    }

    /// <summary>
    /// Gets the platform application-data directory. On Linux the runtime
    /// resolves this to the XDG data home (typically <c>~/.config</c>); when
    /// no home directory is available, the application base directory is
    /// used instead.
    /// </summary>
    /// <returns>The directory that hosts user-specific application data.</returns>
    private static string GetApplicationDataDirectory()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return string.IsNullOrWhiteSpace(folder) ? AppContext.BaseDirectory : folder;
    }
}
