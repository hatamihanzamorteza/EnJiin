namespace GameStudio.Infrastructure;

/// <summary>
/// Configuration of the generated projects workspace. Binds from the
/// "Workspace" configuration section.
/// </summary>
public sealed class WorkspaceOptions
{
    /// <summary>Gets the name of the configuration section these options bind from.</summary>
    public const string SectionName = "Workspace";

    /// <summary>Gets or sets the root path under which project workspaces are generated.</summary>
    public string RootPath { get; set; } = "generated_projects";
}
