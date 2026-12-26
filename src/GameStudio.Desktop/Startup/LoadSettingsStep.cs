using System.Text.Json;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Loads the settings from the state root, running the first-run defaults
/// (and the one-time migration of pre-2.0 settings) when no settings file
/// exists yet. The interactive first-run wizard layers on top of this step
/// in the UI phase; this step guarantees a usable settings object exists
/// either way.
/// </summary>
public sealed class LoadSettingsStep(
    Func<string, ISettingsService> settingsFactory,
    Func<string, ISecretStore> secretStoreFactory,
    bool acceptDefaultsSilently) : IStartupStep
{
    /// <summary>Gets the step display name.</summary>
    public string Name => "Loading settings";

    /// <summary>
    /// Initializes the step with injectable factories.
    /// </summary>
    /// <param name="settingsFactory">Creates the settings service for a state root.</param>
    /// <param name="secretStoreFactory">Creates the secret store for a state root.</param>
    /// <param name="acceptDefaultsSilently">When true, a first run writes defaults without interaction (used by the unattended --accept-defaults mode).</param>
    public LoadSettingsStep() : this(
        stateRoot => new JsonSettingsService(stateRoot),
        stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
        acceptDefaultsSilently: false)
    {
    }

    /// <summary>
    /// Initializes the step with the production factories and the
    /// unattended-mode flag.
    /// </summary>
    /// <param name="acceptDefaultsSilently">When true, a first run writes defaults without interaction.</param>
    public LoadSettingsStep(bool acceptDefaultsSilently) : this(
        stateRoot => new JsonSettingsService(stateRoot),
        stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
        acceptDefaultsSilently)
    {
    }

    /// <inheritdoc />
    public async Task<StartupStepResult> RunAsync(StartupContext context)
    {
        if (context.Storage is null)
        {
            return StartupStepResult.Failure("Storage must be resolved before settings can load.");
        }

        var stateRoot = context.Storage.StateRoot;
        ISettingsService settings = settingsFactory(stateRoot);

        context.IsFirstRun = !settings.Exists();
        if (context.IsFirstRun && !acceptDefaultsSilently)
        {
            // The interactive wizard (later phase) takes over from here;
            // for now the default choice is recorded so the app can also
            // start headlessly in tests and CI.
            context.Log("INFO", "First run detected; applying default settings.");
        }

        var loaded = settings.Load();
        if (string.IsNullOrWhiteSpace(loaded.WorkspaceRoot))
        {
            loaded = loaded with { WorkspaceRoot = context.Storage.WorkspaceRoot };
        }

        // The pre-2.0 settings file could carry an external connection
        // string in plain text; move it into the secret store exactly once.
        if (loaded.DatabaseMode == DatabaseMode.External)
        {
            var secretStore = secretStoreFactory(stateRoot);
            if (await secretStore.LoadAsync(SecretKeys.ExternalDatabase).ConfigureAwait(false) is null)
            {
                var legacy = TryReadLegacyConnectionString();
                if (legacy is not null)
                {
                    await secretStore.SaveAsync(SecretKeys.ExternalDatabase, legacy)
                        .ConfigureAwait(false);
                    context.Log("INFO", "Migrated the legacy connection string into the secret store.");
                }
            }
        }

        if (context.IsFirstRun)
        {
            settings.Save(loaded);
        }

        context.Settings = loaded;
        return StartupStepResult.Success;
    }

    private static string? TryReadLegacyConnectionString()
    {
        var legacyDirectory = Environment.GetFolderPath(
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(legacyDirectory))
        {
            return null;
        }

        try
        {
            var path = Path.Combine(legacyDirectory, "EnJiin", "settings.json");
            if (!File.Exists(path))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("ConnectionString", out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                var connectionString = value.GetString();
                return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
