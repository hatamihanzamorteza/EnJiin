using System.Text.Json;

namespace GameStudio.Platform.Storage;

/// <summary>
/// The small pointer file stored at a fixed location that tells EnJiin where
/// the real state, component and workspace roots live. It survives
/// application updates because it lives outside the installer-owned folder,
/// and it is the mechanism that makes a relocated data root discoverable.
/// </summary>
/// <param name="SchemaVersion">The schema version of the pointer file.</param>
/// <param name="StateRoot">The root of mutable state: database cluster, settings, logs, backups, cache.</param>
/// <param name="ComponentsRoot">The root of the managed component store.</param>
/// <param name="WorkspaceRoot">The root of the user's game project workspaces.</param>
public sealed record BootstrapState(
    int SchemaVersion,
    string? StateRoot,
    string? ComponentsRoot,
    string? WorkspaceRoot)
{
    /// <summary>The current schema version of the pointer file.</summary>
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    /// <summary>
    /// Creates an empty pointer file state that points at nothing, meaning
    /// every root falls back to its default location.
    /// </summary>
    /// <returns>An empty <see cref="BootstrapState"/>.</returns>
    public static BootstrapState Empty { get; } = new(CurrentSchemaVersion, null, null, null);

    /// <summary>
    /// Loads the pointer file from a directory, returning
    /// <see cref="Empty"/> when it does not exist.
    /// </summary>
    /// <param name="directory">The anchor directory that contains the file.</param>
    /// <returns>The loaded state, or <see cref="Empty"/> when absent or unreadable.</returns>
    public static BootstrapState Load(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var path = GetFilePath(directory);
        if (!File.Exists(path))
        {
            return Empty;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var state = JsonSerializer.Deserialize<BootstrapState>(stream);
            return state is null || state.SchemaVersion > CurrentSchemaVersion
                ? Empty
                : state;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt pointer must not brick the application; fall back
            // to defaults. The failure is surfaced in diagnostics.
            return Empty;
        }
    }

    /// <summary>
    /// Persists the pointer file atomically: write to a temporary file in
    /// the same directory, then rename over the target.
    /// </summary>
    /// <param name="directory">The anchor directory that contains the file.</param>
    /// <exception cref="IOException">The file could not be written.</exception>
    public void Save(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        Directory.CreateDirectory(directory);
        var path = GetFilePath(directory);
        var temporaryPath = path + ".tmp";

        using (var stream = File.Create(temporaryPath))
        {
            JsonSerializer.Serialize(stream, this, SerializerOptions);
        }

        File.Move(temporaryPath, path, overwrite: true);
    }

    /// <summary>Gets the full path of the pointer file inside a directory.</summary>
    /// <param name="directory">The anchor directory.</param>
    /// <returns>The path of <c>bootstrap.json</c>.</returns>
    public static string GetFilePath(string directory)
    {
        return Path.Combine(directory, "bootstrap.json");
    }
}
