using GameStudio.Application;
using GameStudio.Persistence;
using GameStudio.Platform.Processes;
using GameStudio.UI.Services;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Starts the database the application will use: the managed local
/// instance in managed mode (provisioned from the reconciled PostgreSQL
/// component, loopback-only, random port, passwords in the secret
/// store), or a connection to the user's external server in external
/// mode. Either way the connection is validated before the pipeline
/// continues.
/// </summary>
public sealed class StartDatabaseStep(
    Func<string, ISecretStore> secretStoreFactory,
    Func<string, DbContextOptionsBuilder<GameStudioDbContext>> optionsBuilderFactory,
    Func<StartupContext, IDatabaseProvisioner> provisionerFactory) : IStartupStep
{
    /// <summary>Gets the step display name.</summary>
    public string Name => "Starting the database";

    /// <summary>
    /// Initializes the step with injectable factories for tests.
    /// </summary>
    /// <param name="secretStoreFactory">Creates the secret store for a state root.</param>
    /// <param name="optionsBuilderFactory">Creates the EF options builder for a connection string.</param>
    /// <param name="provisionerFactory">Creates the managed database provisioner when managed mode is used.</param>
    public StartDatabaseStep()
        : this(
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            connectionString => new DbContextOptionsBuilder<GameStudioDbContext>()
                .UseNpgsql(connectionString),
            context => new GameStudio.Infrastructure.Database.ManagedPostgresProvisioner(
                context.Storage!.StateRoot,
                () => LocatePostgres(context),
                new GameStudio.Infrastructure.FileSecretStore(context.Storage.StateRoot),
                new GameStudio.Platform.Processes.SystemProcessRunner(),
                ComponentServiceBuilder.EmbeddedDatabaseRange()))
    {
    }

    /// <summary>
    /// The PostgreSQL location reconciliation produced (ADR 0006): the
    /// install root and the bin directory as resolved, never
    /// reconstructed with a hard-coded layout. The resolved version
    /// travels along, so the provisioner can verify the binary's major
    /// before it touches the cluster.
    /// </summary>
    private static ComponentLocation? LocatePostgres(StartupContext context)
    {
        var status = context.ComponentStatuses?.FirstOrDefault(
            component => component.Id == "postgresql" && component.IsUsable);

        if (status?.Path is null || status.BinDirectory is null)
        {
            return null;
        }

        return new ComponentLocation(status.Id, status.Path, status.BinDirectory, status.Version);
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
            return await StartManagedAsync(context);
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
                "No external database is configured. Enter the connection string of your " +
                "PostgreSQL server below and retry (for the development stack: docker compose " +
                "up -d, then Host=localhost;Port=5432;Database=gamestudio;...), or switch back " +
                "to the managed local database.");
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
                    "and that the connection string below is correct. The server reported no " +
                    "connection.");
            }
        }
        catch (Exception ex)
        {
            return StartupStepResult.Failure(
                "The database server rejected the connection: " + ex.Message +
                " Check that PostgreSQL is running and that the connection string below is " +
                "correct.", ex);
        }

        ConnectionString = connectionString;
        context.DatabaseConnectionString = connectionString;
        context.Log("INFO", "Database connection validated.");
        return StartupStepResult.Success;
    }

    private async Task<StartupStepResult> StartManagedAsync(StartupContext context)
    {
        var postgres = context.ComponentStatuses?.FirstOrDefault(
            component => component.Id == "postgresql" && component.IsUsable);
        if (postgres is null)
        {
            return StartupStepResult.Failure(
                "The managed database needs a usable PostgreSQL component, and component " +
                "reconciliation did not provide one. Point EnJiin at an existing PostgreSQL " +
                "installation or import one below, or switch to an external server.");
        }

        var provisioner = provisionerFactory(context);
        try
        {
            var provisioned = await provisioner.ProvisionAsync(context.CancellationToken)
                .ConfigureAwait(false);

            var options = optionsBuilderFactory(provisioned.ConnectionString).Options;
            await using var probe = new GameStudioDbContext(options);
            var canConnect = await probe.Database.CanConnectAsync(context.CancellationToken)
                .ConfigureAwait(false);

            if (!canConnect)
            {
                await provisioner.StopAsync(CancellationToken.None).ConfigureAwait(false);
                return StartupStepResult.Failure(
                    "The managed database started but did not accept connections. " +
                    "Retry, or switch to an external server below.");
            }

            context.DatabaseProvisioner = provisioner;
            ConnectionString = provisioned.ConnectionString;
            context.DatabaseConnectionString = provisioned.ConnectionString;
            context.Log("INFO", $"Managed database running on 127.0.0.1:{provisioned.Port}.");
            return StartupStepResult.Success;
        }
        catch (ProvisioningException ex)
        {
            context.Log("ERROR", "Managed database provisioning failed: " + ex.Log);
            return StartupStepResult.Failure(ex.Message, ex);
        }
        catch (Exception ex)
        {
            return StartupStepResult.Failure(
                "Starting the managed database failed: " + ex.Message, ex);
        }
    }
}
