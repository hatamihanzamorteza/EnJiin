namespace GameStudio.Persistence;

/// <summary>
/// Settings of the guarded startup migration: where locks and backups go,
/// and where a <c>pg_dump</c> executable can be found for pre-migration
/// backups. All values are supplied by the desktop host.
/// </summary>
public sealed record MigrationSafetyOptions
{
    /// <summary>Gets or sets the directory holding the cross-process migration lock.</summary>
    public string LockDirectory { get; init; } = string.Empty;

    /// <summary>Gets or sets the directory receiving pre-migration backups.</summary>
    public string BackupDirectory { get; init; } = string.Empty;

    /// <summary>
    /// Gets or sets the path of the <c>pg_dump</c> executable used for
    /// backups of external PostgreSQL servers. Blank (the default) skips
    /// the backup with a warning instead of failing the migration.
    /// </summary>
    public string? PgDumpPath { get; init; }
}
