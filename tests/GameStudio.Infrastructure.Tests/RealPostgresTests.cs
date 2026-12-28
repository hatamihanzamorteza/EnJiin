using System.Diagnostics;
using GameStudio.Application;
using GameStudio.Components.Model;
using GameStudio.Domain;
using GameStudio.Infrastructure.Database;
using GameStudio.Persistence;
using GameStudio.Platform.Processes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using Xunit.Abstractions;
using GamePlatform = GameStudio.Domain.Platform;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Runs one test class against a real PostgreSQL server whenever the
/// environment names one: set <c>ENJIIN_TEST_POSTGRES</c> to a
/// connection string with permission to create databases (the
/// real-postgres workflow does this with a service container). Without
/// the variable the tests report as skipped, so the per-push suite
/// stays fast; the weekly and release-dry-run workflows always run
/// them.
/// </summary>
public sealed class RealPostgresFactAttribute : FactAttribute
{
    public RealPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES")))
        {
            Skip = "A real PostgreSQL server is required: set ENJIIN_TEST_POSTGRES to a connection string that may create databases.";
        }
    }
}

/// <summary>
/// One disposable database on the real server: created from the admin
/// connection string, uniquely named, dropped on dispose.
/// </summary>
internal sealed class RealPostgresDatabase : IDisposable
{
    private readonly string _adminConnectionString;
    private readonly string _databaseName;

    public RealPostgresDatabase()
    {
        _adminConnectionString = Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES")!;
        _databaseName = "enjiin_test_" + Guid.NewGuid().ToString("N")[..12];

        using var connection = new NpgsqlConnection(AdminConnectionString);
        connection.Open();
        using var create = new NpgsqlCommand($"CREATE DATABASE \"{_databaseName}\"", connection);
        create.ExecuteNonQuery();
    }

    private string AdminConnectionString =>
        new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = "postgres" }.ConnectionString;

    /// <summary>Gets the connection string of the test database.</summary>
    public string ConnectionString =>
        new NpgsqlConnectionStringBuilder(_adminConnectionString) { Database = _databaseName }.ConnectionString;

    /// <summary>
    /// Creates a context with the audit interceptor wired in, like the
    /// application host builds it.
    /// </summary>
    /// <returns>The database context.</returns>
    public GameStudioDbContext CreateContext()
    {
        return new GameStudioDbContext(
            new DbContextOptionsBuilder<GameStudioDbContext>()
                .UseNpgsql(ConnectionString)
                .AddInterceptors(new AuditSaveChangesInterceptor(
                    new FakeCurrentUserContext("user-1", "tester"),
                    new FakeClock(TestData.Now)))
                .Options);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            using var connection = new NpgsqlConnection(AdminConnectionString);
            connection.Open();
            using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
            drop.ExecuteNonQuery();
        }
        catch (NpgsqlException)
        {
            // The test database is uniquely named; a failed drop leaks a
            // database on a throwaway container, not on a user machine.
        }
    }
}

/// <summary>
/// The migrations and the repositories against a real PostgreSQL
/// server: from empty, the repeat no-op, the guarded migrator's backup
/// and newer-schema refusal, and a write/read round trip. These run on
/// the real-postgres workflow (weekly, on demand and in the release dry
/// run); the per-push suite keeps using SQLite for provider-agnostic
/// guard paths.
/// </summary>
public sealed class RealPostgresTests(ITestOutputHelper output)
{
    [RealPostgresFact]
    public async Task Migrations_apply_from_empty_and_repeat_as_a_no_op()
    {
        using var database = new RealPostgresDatabase();

        var firstStopwatch = Stopwatch.StartNew();
        var first = await MigrateAsync(database);
        firstStopwatch.Stop();

        Assert.Equal(MigrationOutcome.Applied, first.Outcome);
        Assert.NotEmpty(first.AppliedMigrations);

        var second = await MigrateAsync(database).ConfigureAwait(false);
        Assert.Equal(MigrationOutcome.AlreadyUpToDate, second.Outcome);
        Assert.Empty(second.AppliedMigrations);

        output.WriteLine($"migrations from empty on real PostgreSQL: {firstStopwatch.ElapsedMilliseconds} ms, {first.AppliedMigrations.Count} migrations");
    }

    [RealPostgresFact]
    public async Task The_guarded_migrator_refuses_a_newer_schema()
    {
        using var database = new RealPostgresDatabase();

        await MigrateAsync(database);
        await using (var context = database.CreateContext())
        {
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ('20990101000000_FromTheFuture', '10.0.16');");
        }

        var refusal = await MigrateAsync(database);

        Assert.Equal(MigrationOutcome.DatabaseNewerThanApplication, refusal.Outcome);
        Assert.Contains("newer version", refusal.FailureDetail, StringComparison.OrdinalIgnoreCase);
    }

    [RealPostgresFact]
    public async Task The_guarded_migrator_writes_a_pre_migration_backup()
    {
        var pgDump = Environment.GetEnvironmentVariable("ENJIIN_TEST_PG_DUMP");
        if (string.IsNullOrWhiteSpace(pgDump))
        {
            throw new InvalidOperationException(
                "This test needs ENJIIN_TEST_PG_DUMP pointing at a real pg_dump executable; the real-postgres workflow sets it.");
        }

        using var database = new RealPostgresDatabase();
        var backupDirectory = Path.Combine(
            Path.GetTempPath(), "enjiin-real-postgres", Guid.NewGuid().ToString("N"));

        await using var context = database.CreateContext();
        var migrator = new SafeDatabaseMigrator(
            context,
            new MigrationSafetyOptions
            {
                LockDirectory = Path.Combine(backupDirectory, "locks"),
                BackupDirectory = backupDirectory,
                PgDumpPath = pgDump,
            },
            new SystemProcessRunner());
        var result = await migrator.MigrateAsync(CancellationToken.None);

        Assert.Equal(MigrationOutcome.Applied, result.Outcome);
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath), $"the backup {result.BackupPath} was not written");
        Assert.True(new FileInfo(result.BackupPath).Length > 0, "the backup is empty");
    }

    [RealPostgresFact]
    public async Task Repositories_round_trip_against_the_real_server()
    {
        using var database = new RealPostgresDatabase();
        await MigrateAsync(database);
        var project = TestData.CreateProject();

        await using (var context = database.CreateContext())
        {
            var repository = new GameProjectRepository(context);
            await repository.AddAsync(project, CancellationToken.None);
            await context.SaveChangesAsync();
        }

        await using (var context = database.CreateContext())
        {
            var repository = new GameProjectRepository(context);
            var loaded = await repository.GetByIdAsync(project.Id, CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Equal("My Game", loaded.Name);
            Assert.Equal("my-game", loaded.Slug.Value);
            Assert.Equal([GamePlatform.Windows, GamePlatform.Linux], loaded.TargetPlatforms);
            Assert.True(await repository.SlugExistsAsync("my-game", CancellationToken.None));
        }
    }

    private static async Task<MigrationResult> MigrateAsync(RealPostgresDatabase database)
    {
        await using var context = database.CreateContext();
        return await new SafeDatabaseMigrator(
            context,
            new MigrationSafetyOptions
            {
                LockDirectory = Path.Combine(Path.GetTempPath(), "enjiin-real-postgres", Guid.NewGuid().ToString("N")),
                BackupDirectory = Path.Combine(Path.GetTempPath(), "enjiin-real-postgres", Guid.NewGuid().ToString("N")),
            },
            processRunner: null).MigrateAsync(CancellationToken.None);
    }
}

/// <summary>
/// The managed provisioner lifecycle against real PostgreSQL binaries:
/// initdb, start, role, database - then the real migrations, a
/// write/read round trip and a clean stop, with the timings recorded.
/// The real-postgres workflow sets <c>ENJIIN_TEST_POSTGRES_BIN</c> to
/// a real bin directory: the EDB 17.12 archive on Windows, the apt
/// packages on Linux. Without the variable the test reports as skipped.
/// </summary>
public sealed class RealManagedProvisionerTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _stateRoot = Path.Combine(Path.GetTempPath(), "enjiin-real-provision", Guid.NewGuid().ToString("N"));

    private static string? BinDirectory =>
        Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES_BIN");

    private static string? UpgradeSourceBin =>
        Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES_UPGRADE_SOURCE_BIN");

    private static string? UpgradeTargetBin =>
        Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES_UPGRADE_TARGET_BIN");

    private sealed class RealBinariesFactAttribute : FactAttribute
    {
        public RealBinariesFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES_BIN")))
            {
                Skip = "Real PostgreSQL binaries are required: set ENJIIN_TEST_POSTGRES_BIN to a bin directory (the real-postgres workflow downloads the EDB archive on Windows and the apt packages on Linux).";
            }
        }
    }

    private sealed class RealUpgradeBinariesFactAttribute : FactAttribute
    {
        public RealUpgradeBinariesFactAttribute()
        {
            // The real major upgrade runs where two majors exist: the
            // apt packages on Linux. The Windows and macOS jobs bring
            // one EDB archive each, so there the test reports as
            // skipped - an honest skip, not a silent pass.
            var source = Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES_UPGRADE_SOURCE_BIN");
            var target = Environment.GetEnvironmentVariable("ENJIIN_TEST_POSTGRES_UPGRADE_TARGET_BIN");
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target))
            {
                Skip = "Two real PostgreSQL majors are required: set ENJIIN_TEST_POSTGRES_UPGRADE_SOURCE_BIN and " +
                    "ENJIIN_TEST_POSTGRES_UPGRADE_TARGET_BIN (the real-postgres workflow sets them on Linux).";
            }
        }
    }

    private ManagedPostgresProvisioner NewProvisioner(VersionRange? range = null)
    {
        var bin = BinDirectory!;
        return new ManagedPostgresProvisioner(
            _stateRoot,
            () => new ComponentLocation("postgresql", Path.GetDirectoryName(bin)!, bin, "17.12.0"),
            new FileSecretStore(_stateRoot),
            new SystemProcessRunner(),
            range);
    }

    /// <summary>
    /// Runs a provisioning step and, when it fails, writes the
    /// exception's captured process output to the test log before
    /// rethrowing: a red run must show what initdb or pg_ctl actually
    /// said, not swallow it inside the exception.
    /// </summary>
    private static async Task<T> WithProcessLogAsync<T>(Func<Task<T>> action, ITestOutputHelper output)
    {
        try
        {
            return await action();
        }
        catch (GameStudio.Application.ProvisioningException ex)
        {
            output.WriteLine(ex.Log ?? "(no process output captured)");
            throw;
        }
    }

    [RealBinariesFact]
    public async Task The_full_lifecycle_runs_against_real_binaries()
    {
        // The shipped manifest's range: a fresh cluster is initialized
        // inside exactly these versions.
        var provisioner = NewProvisioner(VersionRange.Parse(">=17.0 <18"));

        var total = Stopwatch.StartNew();
        var provisionStopwatch = Stopwatch.StartNew();
        var provisioned = await WithProcessLogAsync(
            () => provisioner.ProvisionAsync(CancellationToken.None), output);
        provisionStopwatch.Stop();

        try
        {
            // The real migrations apply against the fresh cluster.
            var migrationStopwatch = Stopwatch.StartNew();
            await using (var context = new GameStudioDbContext(
                new DbContextOptionsBuilder<GameStudioDbContext>().UseNpgsql(provisioned.ConnectionString).Options))
            {
                var migrator = new SafeDatabaseMigrator(
                    context,
                    new MigrationSafetyOptions
                    {
                        LockDirectory = Path.Combine(_stateRoot, "locks"),
                        BackupDirectory = Path.Combine(_stateRoot, "backups"),
                        PgDumpPath = Path.Combine(BinDirectory!, "pg_dump" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)),
                    },
                    new SystemProcessRunner());
                var migration = await migrator.MigrateAsync(CancellationToken.None);
                Assert.Equal(MigrationOutcome.Applied, migration.Outcome);

                // A write/read round trip through the real server.
                var project = TestData.CreateProject();
                context.Projects.Add(project);
                await context.SaveChangesAsync();
                Assert.Equal(1, await context.Projects.CountAsync());
            }

            migrationStopwatch.Stop();
            var stopStopwatch = Stopwatch.StartNew();
            await provisioner.StopAsync(CancellationToken.None);
            stopStopwatch.Stop();
            total.Stop();

            output.WriteLine(
                $"real managed lifecycle: provision {provisionStopwatch.ElapsedMilliseconds} ms, " +
                $"migrate + round trip {migrationStopwatch.ElapsedMilliseconds} ms, stop {stopStopwatch.ElapsedMilliseconds} ms, " +
                $"total {total.ElapsedMilliseconds} ms on port {provisioned.Port}");
        }
        finally
        {
            await provisioner.StopAsync(CancellationToken.None);
        }
    }

    [RealUpgradeBinariesFact]
    public async Task The_upgrade_flow_moves_real_data_to_the_newer_major()
    {
        // 1. Create a cluster with the source major's binaries and write
        // a row through it.
        var sourceProvisioner = new ManagedPostgresProvisioner(
            _stateRoot,
            () => new ComponentLocation("postgresql", Path.GetDirectoryName(UpgradeSourceBin!)!, UpgradeSourceBin!, "16.4.0"),
            new FileSecretStore(_stateRoot),
            new SystemProcessRunner());
        var provisioned = await WithProcessLogAsync(
            () => sourceProvisioner.ProvisionAsync(CancellationToken.None), output);
        await using (var context = new GameStudioDbContext(
            new DbContextOptionsBuilder<GameStudioDbContext>().UseNpgsql(provisioned.ConnectionString).Options))
        {
            await context.Database.MigrateAsync(CancellationToken.None);
            var project = TestData.CreateProject();
            context.Projects.Add(project);
            await context.SaveChangesAsync();
        }

        await sourceProvisioner.StopAsync(CancellationToken.None);

        // 2. Plan and execute the upgrade to the target major.
        var flow = new ClusterUpgradeFlow(
            new SystemProcessRunner(),
            new FileSecretStore(_stateRoot));
        var plan = await flow.PlanAsync(
            _stateRoot, UpgradeTargetBin!, UpgradeSourceBin!, TimeProvider.System, CancellationToken.None);
        output.WriteLine($"planned upgrade {plan.SourceMajor} -> {plan.TargetMajor}");
        Assert.True(plan.TargetMajor > plan.SourceMajor, "the workflow must name a newer target major");

        var upgradeStopwatch = Stopwatch.StartNew();
        (string Backup, string OldData) upgraded;
        try
        {
            upgraded = await flow.ExecuteAsync(plan, CancellationToken.None);
        }
        catch (GameStudio.Application.ProvisioningException ex)
        {
            // The flow captures the failing step's process output; a
            // red run should show it, not swallow it.
            output.WriteLine(ex.Log ?? "(no process output captured)");
            throw;
        }
        var (backup, oldData) = upgraded;
        upgradeStopwatch.Stop();
        output.WriteLine($"real upgrade finished in {upgradeStopwatch.ElapsedMilliseconds} ms; backup at {backup}");

        // 3. The data now opens with the target major, and the row
        // survived.
        Assert.Equal(
            plan.TargetMajor,
            PostgresCluster.TryReadMajor(PostgresCluster.GetDataDirectory(_stateRoot)));
        var targetProvisioner = new ManagedPostgresProvisioner(
            _stateRoot,
            () => new ComponentLocation("postgresql", Path.GetDirectoryName(UpgradeTargetBin!)!, UpgradeTargetBin!, "17.12.0"),
            new FileSecretStore(_stateRoot),
            new SystemProcessRunner());
        var reopened = await targetProvisioner.ProvisionAsync(CancellationToken.None);
        try
        {
            await using var context = new GameStudioDbContext(
                new DbContextOptionsBuilder<GameStudioDbContext>().UseNpgsql(reopened.ConnectionString).Options);
            Assert.Equal(1, await context.Projects.CountAsync());
        }
        finally
        {
            await targetProvisioner.StopAsync(CancellationToken.None);
            try
            {
                Directory.Delete(backup, recursive: true);
                Directory.Delete(oldData, recursive: true);
            }
            catch (IOException)
            {
                // Backup leftovers on a throwaway runner are acceptable.
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
        catch (IOException)
        {
            // Temp leftovers are acceptable in a test run.
        }
    }
}
