using GameStudio.Application;
using GameStudio.Persistence;
using GameStudio.Platform.Processes;
using GameStudio.UI.Services;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Starts the database the application will use: the managed local
/// instance in managed mode, or a connection to the user's external server
/// in external mode. In this delivery phase the managed provisioner is not
/// wired yet, so managed mode resolves to a clear, actionable failure; the
/// external mode is fully functional and validated.
/// </summary>
public sealed class StartDatabaseStep(
    Func<string, ISecretStore> secretStoreFactory,
    Func<string, DbContextOptionsBuilder<GameStudioDbContext>> optionsBuilderFactory) : IStartupStep
{
    /// <summary>Gets the step display name.</summary>
    public string Name => "Starting the database";

    /// <summary>
    /// Initializes the step with injectable factories for tests.
    /// </summary>
    /// <param name="secretStoreFactory">Creates the secret store for a state root.</param>
    /// <param name="optionsBuilderFactory">Creates the EF options builder for a connection string.</param>
    public StartDatabaseStep()
        : this(
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            connectionString => new DbContextOptionsBuilder<GameStudioDbContext>()
                .UseNpgsql(connectionString))
    {
    }

    /// <summary>
    /// Gets the connection string this step validated; the host uses it to
    /// build the application's DbContext registrations.
    /// </summary>
    internal string? ConnectionString { get; private set; }

    /// <inheritdoc />
    public async Task<StartupStepResult> RunAsync(StartupContext context)
    {
        if (context.Storage is null || context.Settings is null)
        {
            return StartupStepResult.Failure("Storage and settings must load before the database step.");
        }

        if (context.Settings.DatabaseMode == DatabaseMode.Managed)
        {
            // The managed local instance arrives with the component
            // subsystem. Failing loudly beats silently connecting to a
            // server that was never configured.
            return StartupStepResult.Failure(
                "The managed local database is not available in this build. " +
                "Open Settings, choose 'External server' and enter the connection string, " +
                "or start the development stack with 'docker compose up -d'.");
        }

        var secretStore = secretStoreFactory(context.Storage.StateRoot);
        var connectionString = await secretStore.LoadAsync(SecretKeys.ExternalDatabase)
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            // Development and CI escape hatch: GAMESTUDIO_CONNECTION_STRING
            // never ships in a settings file and is documented in
            // docs/getting-started.md.
            connectionString = Environment.GetEnvironmentVariable("GAMESTUDIO_CONNECTION_STRING");
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return StartupStepResult.Failure(
                "No external database is configured. Open Settings and enter the " +
                "connection string of your PostgreSQL server (for the development stack: " +
                "docker compose up -d, then Host=localhost;Port=5432;Database=gamestudio;...");
        }

        try
        {
            var options = optionsBuilderFactory(connectionString).Options;
            await using var probe = new GameStudioDbContext(options);
            var canConnect = await probe.Database.CanConnectAsync(context.CancellationToken)
                .ConfigureAwait(false);

            if (!canConnect)
            {
                return StartupStepResult.Failure(
                    "The database server is not reachable. Check that PostgreSQL is running " +
                    "and that the connection settings in Settings are correct. The server " +
                    "reported no connection.");
            }
        }
        catch (Exception ex)
        {
            return StartupStepResult.Failure(
                "The database server rejected the connection: " + ex.Message +
                " Check that PostgreSQL is running and that the connection settings in " +
                "Settings are correct.", ex);
        }

        ConnectionString = connectionString;
        context.DatabaseConnectionString = connectionString;
        context.Log("INFO", "Database connection validated.");
        return StartupStepResult.Success;
    }
}
