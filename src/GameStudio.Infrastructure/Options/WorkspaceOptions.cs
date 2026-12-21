namespace GameStudio.Infrastructure;

/// <summary>
/// Configuration of the generated projects workspace. Binds from the
/// "Workspace" configuration section.
/// </summary>
public sealed class WorkspaceOptions
{
    /// <summary>Gets the name of the configuration section these options bind from.</summary>
    public const string SectionName = "Workspace";

    /// <summary>
    /// Gets or sets the absolute root path under which project workspaces
    /// are generated. The host resolves the user's chosen root before
    /// binding; relative values are rejected because an installed app has
    /// no meaningful working directory.
    /// </summary>
    public string RootPath { get; set; } = string.Empty;

    /// <summary>
    /// Validates that the configured root is an absolute path.
    /// </summary>
    /// <exception cref="InvalidOperationException">The root is relative or empty.</exception>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(RootPath) || !Path.IsPathRooted(RootPath))
        {
            throw new InvalidOperationException(
                $"The workspace root '{RootPath}' must be an absolute path. " +
                "The desktop host resolves it from the user's storage settings; " +
                "set Workspace:RootPath to an absolute path in configuration.");
        }
    }
}
