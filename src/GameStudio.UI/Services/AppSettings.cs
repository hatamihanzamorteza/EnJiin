using GameStudio.Application;

namespace GameStudio.UI.Services;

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
/// <param name="ComponentPaths">User-chosen component directories by component id, overriding discovery for those components. Machine policy pins still outrank these.</param>
/// <param name="UpdateMode">The update behaviour: Automatic, Prompt, Manual or Disabled; null means the built-in default (prompt). Machine policy outranks this.</param>
/// <param name="ComponentConsents">The standing download consents the user gave in the setup wizard, by component id: same major, up to the approved size, no further asking.</param>
public sealed record AppSettings(
    string WorkspaceRoot,
    DatabaseMode DatabaseMode,
    string ExternalDatabaseSecretKey,
    string ThemeMode,
    string UpdateChannel,
    bool FirstRunCompleted,
    IReadOnlyDictionary<string, string>? ComponentPaths = null,
    string? UpdateMode = null,
    IReadOnlyDictionary<string, ComponentConsent>? ComponentConsents = null)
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
