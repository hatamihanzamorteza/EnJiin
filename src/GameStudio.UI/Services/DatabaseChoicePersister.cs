using GameStudio.Application;

namespace GameStudio.UI.Services;

/// <summary>
/// Persists the database choices of the first-run wizard and the
/// recovery flow with the safety rules the startup recovery flow
/// established: the external connection string only ever goes to the
/// secret store (never the settings file), a blank connection string
/// keeps the stored secret instead of overwriting it, and a
/// user-chosen component directory is recorded in - or removed from -
/// the component paths. The machine policy's own paths always win at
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
    /// <param name="postgresDirectory">A user-chosen PostgreSQL directory; blank removes a previously chosen one.</param>
    /// <returns>A task that completes when everything is persisted.</returns>
    public static async Task SaveAsync(
        ISettingsService settingsService,
        ISecretStore secretStore,
        AppSettings current,
        DatabaseMode mode,
        string externalConnectionString,
        string postgresDirectory)
    {
        ArgumentNullException.ThrowIfNull(settingsService);
        ArgumentNullException.ThrowIfNull(secretStore);
        ArgumentNullException.ThrowIfNull(current);

        IReadOnlyDictionary<string, string>? componentPaths = current.ComponentPaths;
        var directory = postgresDirectory.Trim();
        if (directory.Length > 0)
        {
            var withPostgres = new Dictionary<string, string>(current.ComponentPaths ?? EmptyPaths, StringComparer.Ordinal)
            {
                ["postgresql"] = directory,
            };
            componentPaths = withPostgres;
        }
        else if (current.ComponentPaths?.ContainsKey("postgresql") == true)
        {
            var withoutPostgres = new Dictionary<string, string>(current.ComponentPaths);
            withoutPostgres.Remove("postgresql");
            componentPaths = withoutPostgres.Count > 0 ? withoutPostgres : null;
        }

        settingsService.Save(current with
        {
            DatabaseMode = mode,
            ComponentPaths = componentPaths,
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
