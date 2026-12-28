using GameStudio.Persistence;
using GameStudio.Platform.Locks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Tests of the guarded startup migrator against a real SQLite database:
/// the newer-schema refusal, the up-to-date short circuit, the failure
/// path and the cross-process lock. SQLite is provider-agnostic for these
/// guard paths; PostgreSQL-specific behaviour (advisory locks, pg_dump
/// backups) is exercised by the managed-instance tests in the components
/// phase.
/// </summary>
public sealed class SafeDatabaseMigratorTests : IDisposable
{
    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", $"{Guid.NewGuid():N}.db");
    private readonly string _lockDirectory =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _backupDirectory =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    private readonly List<SqliteConnection> _connections = [];

    private GameStudioDbContext CreateContext()
    {
        // Pooling off: on Windows a pooled connection keeps the database
        // file open after dispose, which would lock the file for the
        // cleanup below. These guard tests gain nothing from pooling.
        var connection = new SqliteConnection($"DataSource={_databasePath};Pooling=False");
        connection.Open();
        _connections.Add(connection);
        return new GameStudioDbContext(
            new DbContextOptionsBuilder<GameStudioDbContext>()
                .UseSqlite(connection)
                .Options);
    }

    private void StampHistory(params string[] migrationIds)
    {
        using var connection = new SqliteConnection($"DataSource={_databasePath};Pooling=False");
        connection.Open();
        using var create = connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                "MigrationId" TEXT NOT NULL CONSTRAINT "PK_MigrationsHistory" PRIMARY KEY,
                "ProductVersion" TEXT NOT NULL
            );
            """;
        create.ExecuteNonQuery();

        foreach (var id in migrationIds)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText =
                "INSERT OR REPLACE INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ($id, '10.0.16');";
            insert.Parameters.AddWithValue("$id", id);
            insert.ExecuteNonQuery();
        }
    }

    [Fact]
    public async Task Refuses_a_database_newer_than_the_application()
    {
        var unknownMigration = "29990101000000_FromTheFuture";
        StampHistory(unknownMigration);

        using var context = CreateContext();
        var migrator = new SafeDatabaseMigrator(context, Options());

        var result = await migrator.MigrateAsync();

        Assert.Equal(MigrationOutcome.DatabaseNewerThanApplication, result.Outcome);
        Assert.False(result.CanProceed);
        Assert.Contains("newer version", result.FailureDetail);
        Assert.Contains(unknownMigration, result.FailureDetail);
    }

    [Fact]
    public void The_connection_string_is_translated_to_the_libpq_form()
    {
        // The real pg_dump of PostgreSQL 17.12 links against libpq,
        // which rejects the semicolon-separated ADO form with
        // "invalid connection option": the backup must be handed the
        // space-separated keyword=value form instead.
        var conninfo = SafeDatabaseMigrator.ToLibpqConnInfo(
            "Host=127.0.0.1;Port=5544;Username=enjiin_admin;Password=p;Database=enjiin");

        Assert.Equal(
            "host='127.0.0.1' port='5544' user='enjiin_admin' dbname='enjiin' password='p'",
            conninfo);
    }

    [Fact]
    public void The_libpq_translation_escapes_quotes_backslashes_and_spaces()
    {
        var conninfo = SafeDatabaseMigrator.ToLibpqConnInfo(
            "Host=db.example.com;Username=plain;Password=a'b\\c d;Database=my app");

        Assert.Contains("host='db.example.com'", conninfo);
        Assert.Contains("user='plain'", conninfo);
        Assert.Contains("password='a\\'b\\\\c d'", conninfo);
        Assert.Contains("dbname='my app'", conninfo);
    }

    [Fact]
    public async Task Reports_up_to_date_when_every_known_migration_is_applied()
    {
        using var context = CreateContext();
        var known = context.Database.GetMigrations().ToList();
        Assert.NotEmpty(known);

        StampHistory([.. known]);

        var migrator = new SafeDatabaseMigrator(context, Options());

        var result = await migrator.MigrateAsync();

        Assert.Equal(MigrationOutcome.AlreadyUpToDate, result.Outcome);
        Assert.True(result.CanProceed);
        Assert.Null(result.FailureDetail);
    }

    [Fact]
    public async Task Fails_when_another_process_holds_the_migration_lock()
    {
        using var held = CrossProcessLock.TryAcquire(_lockDirectory, "database-migration");
        Assert.NotNull(held);

        using var context = CreateContext();
        var migrator = new SafeDatabaseMigrator(context, Options());

        var result = await migrator.MigrateAsync();

        Assert.Equal(MigrationOutcome.Failed, result.Outcome);
        Assert.Contains("Another EnJiin process", result.FailureDetail);
    }

    [Fact]
    public async Task Failure_of_the_migration_itself_is_reported_not_thrown()
    {
        // An empty history on SQLite: applying an Npgsql migration to
        // SQLite must surface as Failed with detail, never as an
        // unhandled exception.
        StampHistory();

        using var context = CreateContext();
        var migrator = new SafeDatabaseMigrator(context, Options());

        var result = await migrator.MigrateAsync();

        Assert.Equal(MigrationOutcome.Failed, result.Outcome);
        Assert.False(result.CanProceed);
        Assert.NotNull(result.FailureDetail);
    }

    private MigrationSafetyOptions Options() => new()
    {
        LockDirectory = _lockDirectory,
        BackupDirectory = _backupDirectory,
        PgDumpPath = null,
    };

    public void Dispose()
    {
        // The contexts are disposed per test; the connections they wrap
        // are owned here and closed before the file cleanup, so the
        // deletion cannot hit a Windows file lock.
        foreach (var connection in _connections)
        {
            connection.Dispose();
        }

        _connections.Clear();

        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }

        if (Directory.Exists(_lockDirectory))
        {
            Directory.Delete(_lockDirectory, recursive: true);
        }

        if (Directory.Exists(_backupDirectory))
        {
            Directory.Delete(_backupDirectory, recursive: true);
        }
    }
}
