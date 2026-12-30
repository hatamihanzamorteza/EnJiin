using GameStudio.Application;

namespace GameStudio.UI.Services;

/// <summary>
/// Persists the database choices of the first-run wizard and the
/// recovery flow with the safety rules the startup recovery flow
/// established: the external connection string only ever goes to the
/// secret store (never the settings file), a blank connection string
/// keeps the stored secret instead of overwriting it, and user-chosen
/// component directories are recorded in - or removed from - the
/// component paths. The machine policy's own paths always win at
/// reconciliation time; nothing here can override them.
/// </summary>
public static class DatabaseChoicePersister
{
    /// <summary>
    /// Saves the choices.
    /// </summary>
    /// <param name="settingsService">The settings service rooted at the state directory.</param>
    /// <param name="secretStore">The secret store rooted at the state directory.</param>
    /// <param name="current">The settings as currently loaded.</param>
    /// <param name="mode">The selected database mode.</param>
    /// <param name="externalConnectionString">The external connection string; blank keeps the stored secret.</param>
    /// <param name="chosenDirectories">The user-chosen component directories by id; a missing or blank entry removes that component's previously chosen one.</param>
    /// <returns>A task that completes when everything is persisted.</returns>
    public static async Task SaveAsync(
        ISettingsService settingsService,
        ISecretStore secretStore,
        AppSettings current,
        DatabaseMode mode,
        string externalConnectionString,
        IReadOnlyDictionary<string, string> chosenDirectories)
    {
        ArgumentNullException.ThrowIfNull(settingsService);
        ArgumentNullException.ThrowIfNull(secretStore);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(chosenDirectories);

        var paths = new Dictionary<string, string>(current.ComponentPaths ?? EmptyPaths, StringComparer.Ordinal);
        foreach (var (id, directory) in chosenDirectories)
        {
            if (!string.IsNullOrWhiteSpace(directory))
            {
                paths[id] = directory.Trim();
            }
            else
            {
                paths.Remove(id);
            }
        }

        settingsService.Save(current with
        {
            DatabaseMode = mode,
            ComponentPaths = paths.Count > 0 ? paths : null,
        });

        var connectionString = externalConnectionString.Trim();
        if (mode == DatabaseMode.External && connectionString.Length > 0)
        {
            await secretStore.SaveAsync(SecretKeys.ExternalDatabase, connectionString).ConfigureAwait(false);
        }
    }

    private static readonly IReadOnlyDictionary<string, string> EmptyPaths =
        new Dictionary<string, string>();
}
