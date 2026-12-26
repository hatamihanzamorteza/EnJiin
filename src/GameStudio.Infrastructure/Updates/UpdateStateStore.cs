using System.Text.Json;
using GameStudio.Application;

namespace GameStudio.Infrastructure.Updates;

/// <summary>
/// Persists the update subsystem state as a small JSON file
/// (<c>update-state.json</c>) under the state root. Writes go through a
/// temporary file and an atomic rename, so a crash can never leave a
/// half-written state behind.
/// </summary>
public sealed class UpdateStateStore : IUpdateStateStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string _path;

    /// <summary>
    /// Initializes the store at a state root.
    /// </summary>
    /// <param name="stateRoot">The resolved state root directory.</param>
    public UpdateStateStore(string stateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        _path = Path.Combine(stateRoot, "update-state.json");
    }

    /// <inheritdoc />
    public UpdateStateRecord Load()
    {
        if (!File.Exists(_path))
        {
            return new UpdateStateRecord();
        }

        try
        {
            using var stream = File.OpenRead(_path);
            return JsonSerializer.Deserialize<UpdateStateRecord>(stream, SerializerOptions) ?? new UpdateStateRecord();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // An unreadable state behaves like a fresh one; the next check
            // simply runs sooner than the interval suggests.
            return new UpdateStateRecord();
        }
    }

    /// <inheritdoc />
    public void Save(UpdateStateRecord state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(state, SerializerOptions));
        File.Move(temporary, _path, overwrite: true);
    }
}

/// <summary>
/// Tracks whether a newly installed version ever reached "healthy" (the
/// main window stayed up), so a crash-looping version is detectable:
/// the state records the launch, and only a healthy launch clears it.
/// Automatic rollback is not possible with Velopack once a version is
/// applied (ADR 0008); the record surfaces in diagnostics, and previous
/// installers stay downloadable for manual recovery.
/// </summary>
public sealed class UpdateHealthTracker
{
    private readonly IUpdateStateStore _store;

    /// <summary>
    /// Initializes the tracker.
    /// </summary>
    /// <param name="store">The persisted update state.</param>
    public UpdateHealthTracker(IUpdateStateStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    /// <summary>
    /// Records that a version is launching. Returns the previous version
    /// that launched but never became healthy, when there is one.
    /// </summary>
    /// <param name="currentVersion">The version this run is on.</param>
    /// <returns>The unhealthy previous version, or null.</returns>
    public string? BeginLaunch(string currentVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

        var state = _store.Load();
        var unhealthy = state.LaunchingVersion is { } launching
            && !string.Equals(launching, currentVersion, StringComparison.Ordinal)
            && !string.Equals(launching, state.HealthyVersion, StringComparison.Ordinal)
                ? launching
                : null;

        _store.Save(state with
        {
            LaunchingVersion = currentVersion,
            LaunchingSinceUtc = DateTimeOffset.UtcNow,
        });

        return unhealthy;
    }

    /// <summary>
    /// Marks the launching version healthy: the app is up and usable.
    /// </summary>
    /// <param name="currentVersion">The version this run is on.</param>
    public void MarkHealthy(string currentVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

        var state = _store.Load();
        _store.Save(state with
        {
            HealthyVersion = currentVersion,
            HealthySinceUtc = DateTimeOffset.UtcNow,
        });
    }
}
