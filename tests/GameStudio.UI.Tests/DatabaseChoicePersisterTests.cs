using GameStudio.Application;
using GameStudio.UI.Services;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// The persistence rules of the wizard's database choice, carried over
/// from the recovery panel the wizard replaced: the mode and the
/// component directories go to the settings file, the external
/// connection string only ever goes to the secret store, a blank
/// string keeps a stored secret instead of overwriting it, and a
/// cleared PostgreSQL directory removes the previous choice.
/// </summary>
public sealed class DatabaseChoicePersisterTests : IDisposable
{
    private readonly string _stateRoot =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    private readonly InMemorySecretStore _secrets = new();
    private readonly JsonSettingsService _settings;

    public DatabaseChoicePersisterTests()
    {
        Directory.CreateDirectory(_stateRoot);
        _settings = new JsonSettingsService(_stateRoot);
    }

    private AppSettings Current() => new(
        Path.Combine(_stateRoot, "workspace"),
        DatabaseMode.Managed,
        AppSettings.ExternalDatabaseSecretKeyName,
        IThemeService.SystemMode,
        AppSettings.DefaultUpdateChannel,
        FirstRunCompleted: true);

    [Fact]
    public async Task SaveAsync_switches_the_database_mode_in_the_settings_file()
    {
        await DatabaseChoicePersister.SaveAsync(
            _settings, _secrets, Current(), DatabaseMode.External, externalConnectionString: string.Empty, NoDirectories());

        Assert.Equal(DatabaseMode.External, _settings.Load().DatabaseMode);
    }

    [Fact]
    public async Task SaveAsync_stores_the_external_connection_string_in_the_secret_store_only()
    {
        var connectionString = "Host=db.local;Port=5432;Database=gamestudio;Username=enjiin;Password=hunter2";

        await DatabaseChoicePersister.SaveAsync(
            _settings, _secrets, Current(), DatabaseMode.External, connectionString, NoDirectories());

        Assert.Equal(connectionString, await _secrets.LoadAsync(SecretKeys.ExternalDatabase));

        // The settings file itself never contains the string.
        var settingsText = File.ReadAllText(Path.Combine(_stateRoot, "settings.json"));
        Assert.DoesNotContain("hunter2", settingsText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_does_not_overwrite_a_stored_secret_with_an_empty_string()
    {
        await _secrets.SaveAsync(SecretKeys.ExternalDatabase, "Host=existing;Port=5432");

        await DatabaseChoicePersister.SaveAsync(
            _settings, _secrets, Current(), DatabaseMode.External, "   ", NoDirectories());

        Assert.Equal("Host=existing;Port=5432", await _secrets.LoadAsync(SecretKeys.ExternalDatabase));
    }

    [Fact]
    public async Task SaveAsync_keeps_the_stored_secret_when_the_managed_database_is_chosen()
    {
        await _secrets.SaveAsync(SecretKeys.ExternalDatabase, "Host=existing;Port=5432");

        await DatabaseChoicePersister.SaveAsync(
            _settings, _secrets, Current(), DatabaseMode.Managed, "Host=stale;Port=5432", NoDirectories());

        // Switching back to managed never touches the secret: the user
        // may switch again without re-entering it.
        Assert.Equal("Host=existing;Port=5432", await _secrets.LoadAsync(SecretKeys.ExternalDatabase));
    }

    [Fact]
    public async Task SaveAsync_points_a_requirement_at_a_user_chosen_directory()
    {
        var directory = Path.Combine(_stateRoot, "postgres-install");

        await DatabaseChoicePersister.SaveAsync(
            _settings, _secrets, Current(), DatabaseMode.Managed, string.Empty,
            new Dictionary<string, string> { ["postgresql"] = directory });

        Assert.Equal(directory, _settings.Load().ComponentPaths!["postgresql"]);
    }

    [Fact]
    public async Task SaveAsync_keeps_directories_of_other_components_and_adds_new_ones()
    {
        var current = Current() with
        {
            ComponentPaths = new Dictionary<string, string> { ["another"] = "/opt/other" },
        };

        await DatabaseChoicePersister.SaveAsync(
            _settings, _secrets, current, DatabaseMode.Managed, string.Empty,
            new Dictionary<string, string> { ["postgresql"] = "/opt/postgres" });

        var paths = _settings.Load().ComponentPaths!;
        Assert.Equal("/opt/postgres", paths["postgresql"]);
        Assert.Equal("/opt/other", paths["another"]);
    }

    [Fact]
    public async Task SaveAsync_clears_a_previously_chosen_postgres_directory()
    {
        var current = Current() with
        {
            ComponentPaths = new Dictionary<string, string> { ["postgresql"] = "/opt/postgres" },
        };

        await DatabaseChoicePersister.SaveAsync(
            _settings, _secrets, current, DatabaseMode.Managed, string.Empty,
            new Dictionary<string, string> { ["postgresql"] = string.Empty });

        Assert.Null(_settings.Load().ComponentPaths);
    }

    private static IReadOnlyDictionary<string, string> NoDirectories() =>
        new Dictionary<string, string>();

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // The test never created it.
        }
    }
}
