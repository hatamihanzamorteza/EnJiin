namespace GameStudio.UI.Services;

/// <summary>
/// How the desktop client reaches its PostgreSQL database. Managed mode
/// runs a private local instance provisioned by the application; external
/// mode connects to a user-supplied server.
/// </summary>
public enum DatabaseMode
{
    /// <summary>A private, local PostgreSQL instance started by EnJiin (default).</summary>
    Managed,

    /// <summary>A user-supplied PostgreSQL server over the network.</summary>
    External,
}

/// <summary>
/// The persisted application settings of the desktop client. Secrets are
/// absent by design: the external connection string lives in the secret
/// store under <see cref="ExternalDatabaseSecretKey"/>, never in this file.
/// </summary>
/// <param name="WorkspaceRoot">The root folder of the generated project workspaces.</param>
/// <param name="DatabaseMode">Managed (private local instance) or External (user-supplied server).</param>
/// <param name="ExternalDatabaseSecretKey">The secret-store key of the external connection string.</param>
/// <param name="ThemeMode">The theme mode: System, Light or Dark.</param>
/// <param name="UpdateChannel">The update channel: Stable, Beta or Nightly.</param>
/// <param name="FirstRunCompleted">A value indicating whether the first-run wizard has been completed.</param>
public sealed record AppSettings(
    string WorkspaceRoot,
    DatabaseMode DatabaseMode,
    string ExternalDatabaseSecretKey,
    string ThemeMode,
    string UpdateChannel,
    bool FirstRunCompleted)
{
    /// <summary>Gets the secret key under which the external connection string is stored.</summary>
    public const string ExternalDatabaseSecretKeyName = "database-external-connection";

    /// <summary>Gets the channel used when the user has not chosen one.</summary>
    public const string DefaultUpdateChannel = "Stable";

    /// <summary>Gets the settings used when no settings file exists yet.</summary>
    public static AppSettings Default { get; } = new(
        WorkspaceRoot: string.Empty,
        DatabaseMode: DatabaseMode.Managed,
        ExternalDatabaseSecretKey: ExternalDatabaseSecretKeyName,
        ThemeMode: IThemeService.SystemMode,
        UpdateChannel: DefaultUpdateChannel,
        FirstRunCompleted: false);
}
