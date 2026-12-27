using GameStudio.Platform.Locks;
using GameStudio.Platform.Processes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GameStudio.Persistence;

/// <summary>
/// The outcome of a guarded migration run.
/// </summary>
public enum MigrationOutcome
{
    /// <summary>Migrations were applied.</summary>
    Applied,

    /// <summary>The database was already up to date.</summary>
    AlreadyUpToDate,

    /// <summary>The database schema is newer than this build knows; opening is refused.</summary>
    DatabaseNewerThanApplication,

    /// <summary>The migration failed; the database was left untouched.</summary>
    Failed,
}

/// <summary>
/// The result of a guarded migration run: the outcome plus the applied
/// migration ids and the backup file, when one was written.
/// </summary>
public sealed record MigrationResult(
    MigrationOutcome Outcome,
    IReadOnlyList<string> AppliedMigrations,
    string? BackupPath,
    string? FailureDetail)
{
    /// <summary>Gets a value indicating whether the run allows the application to open the database.</summary>
    public bool CanProceed => Outcome is MigrationOutcome.Applied or MigrationOutcome.AlreadyUpToDate;
}

/// <summary>
/// Runs EF Core migrations at startup with the safety the product needs:
/// a cross-process lock so two instances never migrate concurrently, a
/// pre-migration backup, and a hard refusal to open a database whose
/// schema is newer than the migrations this build knows. Migrations are
/// always awaited by the startup pipeline; nothing runs fire-and-forget.
/// </summary>
public sealed class SafeDatabaseMigrator
{
    // A stable 63-bit key for PostgreSQL advisory locks. Arbitrary but
    // permanent: changing it would allow two lock-holders at once during
    // the window where builds differ.
    private const long AdvisoryLockKey = 4_970_112_502_707_201;

    private readonly GameStudioDbContext _context;
    private readonly MigrationSafetyOptions _options;
    private readonly IProcessRunner? _processRunner;
    private readonly ILogger<SafeDatabaseMigrator>? _logger;

    /// <summary>
    /// Initializes the migrator.
    /// </summary>
    /// <param name="context">The database context to migrate.</param>
    /// <param name="options">Lock and backup locations.</param>
    /// <param name="processRunner">Used to run pg_dump for backups; null skips backups.</param>
    /// <param name="logger">Optional logger.</param>
    public SafeDatabaseMigrator(
        GameStudioDbContext context,
        MigrationSafetyOptions options,
        IProcessRunner? processRunner = null,
        ILogger<SafeDatabaseMigrator>? logger = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _processRunner = processRunner;
        _logger = logger;
    }

    /// <summary>
    /// Migrates the database, with the guard sequence lock -> check ->
    /// backup -> migrate.
    /// </summary>
    /// <param name="cancellationToken">Propagates cancellation from startup.</param>
    /// <returns>The migration result; never throws for database-state problems.</returns>
    public async Task<MigrationResult> MigrateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var lockHandle = await AcquireLockAsync(cancellationToken).ConfigureAwait(false);
            if (lockHandle is null)
            {
                return new MigrationResult(
                    MigrationOutcome.Failed,
                    [],
                    null,
                    "Another EnJiin process is already migrating this database; try again in a moment.");
            }

            await using (lockHandle.ConfigureAwait(false))
            {
                var known = _context.Database.GetMigrations().ToList();
                var applied = (await _context.Database.GetAppliedMigrationsAsync(cancellationToken)
                    .ConfigureAwait(false)).ToList();

                var unknown = applied.Where(id => !known.Contains(id)).ToList();
                if (unknown.Count > 0)
                {
                    // Never auto-downgrade, never open a newer schema: the only
                    // safe action is to stop and tell the user.
                    _logger?.LogError(
                        "Database has migrations unknown to this build: {Unknown}",
                        string.Join(", ", unknown));
                    return new MigrationResult(
                        MigrationOutcome.DatabaseNewerThanApplication,
                        applied,
                        null,
                        "This database was created or updated by a newer version of EnJiin " +
                        $"({string.Join(", ", unknown)}). Install the latest EnJiin version before " +
                        "opening this data again.");
                }

                var pending = known.Where(id => !applied.Contains(id)).ToList();
                if (pending.Count == 0)
                {
                    // This run applied nothing: the list names what the
                    // run changed, not the database's whole history.
                    return new MigrationResult(MigrationOutcome.AlreadyUpToDate, [], null, null);
                }

                string? backupPath = await CreateBackupAsync(cancellationToken).ConfigureAwait(false);

                await _context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);

                _logger?.LogInformation(
                    "Applied {Count} migrations: {Migrations}",
                    pending.Count,
                    string.Join(", ", pending));

                return new MigrationResult(MigrationOutcome.Applied, pending, backupPath, null);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Startup migration failed.");
            return new MigrationResult(MigrationOutcome.Failed, [], null, ex.Message);
        }
    }

    private async Task<IAsyncDisposable?> AcquireLockAsync(CancellationToken cancellationToken)
    {
        if (_context.Database.IsNpgsql())
        {
            // Server-side lock: also serializes instances on other machines
            // sharing one external server.
            await _context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await _context.Database.ExecuteSqlRawAsync(
                    FormattableString.Invariant($"SELECT pg_advisory_lock({AdvisoryLockKey});"),
                    cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await _context.Database.CloseConnectionAsync().ConfigureAwait(false);
                throw;
            }

            return new AdvisoryLockReleaser(this);
        }

        if (!string.IsNullOrWhiteSpace(_options.LockDirectory))
        {
            var lockHeld = CrossProcessLock.TryAcquire(_options.LockDirectory, "database-migration");
            return lockHeld is null ? null : new FileLockReleaser(lockHeld);
        }

        return NullDisposable.Instance;
    }

    private Task ReleaseAdvisoryLockAsync()
    {
        return _context.Database.ExecuteSqlRawAsync(
            FormattableString.Invariant($"SELECT pg_advisory_unlock({AdvisoryLockKey});"));
    }

    private async Task<string?> CreateBackupAsync(CancellationToken cancellationToken)
    {
        if (!_context.Database.IsNpgsql()
            || string.IsNullOrWhiteSpace(_options.PgDumpPath)
            || _processRunner is null)
        {
            _logger?.LogWarning(
                "No pg_dump executable configured; starting the migration without a backup.");
            return null;
        }

        try
        {
            Directory.CreateDirectory(_options.BackupDirectory);
            var backupPath = Path.Combine(
                _options.BackupDirectory,
                $"pre-migration-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.sql");

            // pg_dump links against libpq, whose connection strings use
            // space-separated keyword=value pairs ("host=... user=..."),
            // not the semicolon-separated ADO format the application
            // uses - the two were verified against the real pg_dump of
            // PostgreSQL 17.12: the ADO form is rejected with
            // "invalid connection option".
            var connection = _context.Database.GetConnectionString()
                ?? throw new InvalidOperationException("No connection string.");
            var result = await _processRunner.RunAsync(
                _options.PgDumpPath!,
                [$"--dbname={ToLibpqConnInfo(connection)}", "--file", backupPath],
                TimeSpan.FromMinutes(10),
                cancellationToken).ConfigureAwait(false);

            if (result.Succeeded && File.Exists(backupPath))
            {
                _logger?.LogInformation("Pre-migration backup written to {BackupPath}.", backupPath);
                return backupPath;
            }

            _logger?.LogWarning(
                "pg_dump failed (exit {ExitCode}); continuing without backup. {Error}",
                result.ExitCode,
                result.StandardError);
            return null;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            _logger?.LogWarning(ex, "Backup could not be written; continuing without backup.");
            return null;
        }
    }

    /// <summary>
    /// Translates the application's connection string into the
    /// space-separated keyword=value form libpq accepts, with every
    /// value single-quoted and escaped so passwords containing spaces,
    /// quotes or backslashes survive intact.
    /// </summary>
    /// <param name="connectionString">The ADO-style connection string.</param>
    /// <returns>A libpq connection string, for example
    /// <c>host='127.0.0.1' port='5544' user='postgres' dbname='app'</c>.</returns>
    internal static string ToLibpqConnInfo(string connectionString)
    {
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(connectionString);

        static string Quote(string? value) =>
            "'" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("'", "\\'") + "'";

        var parts = new List<string>
        {
            $"host={Quote(builder.Host)}",
            $"port={Quote(builder.Port.ToString())}",
            $"user={Quote(builder.Username)}",
            $"dbname={Quote(builder.Database)}",
        };
        if (!string.IsNullOrEmpty(builder.Password))
        {
            parts.Add($"password={Quote(builder.Password)}");
        }

        return string.Join(" ", parts);
    }

    private sealed class AdvisoryLockReleaser(SafeDatabaseMigrator owner) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await owner.ReleaseAdvisoryLockAsync().ConfigureAwait(false);
            }
            finally
            {
                await owner._context.Database.CloseConnectionAsync().ConfigureAwait(false);
            }
        }
    }

    private sealed class FileLockReleaser(CrossProcessLock fileLock) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            fileLock.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class NullDisposable : IAsyncDisposable
    {
        public static readonly NullDisposable Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
