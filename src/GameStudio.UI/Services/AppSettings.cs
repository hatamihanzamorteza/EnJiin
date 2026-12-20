namespace GameStudio.UI.Services;

/// <summary>
/// The persisted application settings of the desktop client.
/// </summary>
/// <param name="WorkspaceRoot">The root folder of the generated project workspaces.</param>
/// <param name="ConnectionString">The database connection string; empty uses the default.</param>
/// <param name="ApplyMigrationsOnStartup">A value indicating whether database migrations run on startup.</param>
/// <param name="ThemeMode">The theme mode: System, Light or Dark.</param>
public sealed record AppSettings(
    string WorkspaceRoot,
    string ConnectionString,
    bool ApplyMigrationsOnStartup,
    string ThemeMode)
{
    /// <summary>Gets the settings used when no settings file exists yet.</summary>
    public static AppSettings Default { get; } = new("generated_projects", string.Empty, false, IThemeService.SystemMode);
}
