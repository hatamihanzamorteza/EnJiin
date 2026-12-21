using GameStudio.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Applies pending database migrations with the full guard sequence:
/// cross-process lock, newer-schema refusal, pre-migration backup. The
/// step is awaited; on failure the user sees exactly which migration
/// failed and where the backup lives.
/// </summary>
public sealed class MigrateDatabaseStep(
    Func<string, DbContextOptionsBuilder<GameStudioDbContext>> optionsBuilderFactory) : IStartupStep
{
    /// <summary>Gets the step display name.</summary>
    public string Name => "Updating the database schema";

    /// <summary>
    /// Initializes the step.
    /// </summary>
    /// <param name="optionsBuilderFactory">Creates the EF options builder for the connection.</param>
    public MigrateDatabaseStep()
        : this(cs => new DbContextOptionsBuilder<GameStudioDbContext>().UseNpgsql(cs))
    {
    }

    /// <summary>Gets the migration result for the host to log.</summary>
    internal Persistence.MigrationResult? Result { get; private set; }

    /// <inheritdoc />
    public async Task<StartupStepResult> RunAsync(StartupContext context)
    {
        if (string.IsNullOrWhiteSpace(context.DatabaseConnectionString)
            || context.Storage is null)
        {
            return StartupStepResult.Failure(
                "The database step must validate a connection before migrations can run.");
        }

        var safety = new MigrationSafetyOptions
        {
            LockDirectory = Path.Combine(context.Storage.StateRoot, "locks"),
            BackupDirectory = Path.Combine(context.Storage.StateRoot, "backups"),
            PgDumpPath = FindPgDumpOnPath(),
        };

        try
        {
            var options = optionsBuilderFactory(context.DatabaseConnectionString).Options;
            await using var database = new GameStudioDbContext(options);
            var migrator = new SafeDatabaseMigrator(
                database,
                safety,
                new GameStudio.Platform.Processes.SystemProcessRunner());

            var result = await migrator.MigrateAsync(context.CancellationToken).ConfigureAwait(false);
            Result = result;

            if (result.BackupPath is not null)
            {
                context.Log("INFO", $"Pre-migration backup: {result.BackupPath}");
            }

            return result.CanProceed
                ? StartupStepResult.Success
                : StartupStepResult.Failure(result.FailureDetail ?? "The database migration failed.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return StartupStepResult.Failure(
                "The database migration failed: " + ex.Message, ex);
        }
    }

    private static string? FindPgDumpOnPath()
    {
        var executableName = OperatingSystem.IsWindows() ? "pg_dump.exe" : "pg_dump";
        var pathVariable = Environment.GetEnvironmentVariable("PATH");

        if (string.IsNullOrWhiteSpace(pathVariable))
        {
            return null;
        }

        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim(), executableName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // Malformed PATH entry.
            }
        }

        return null;
    }
}
