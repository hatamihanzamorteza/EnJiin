using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// Workspace locator implementation that places every project in a fixed
/// root directory named after the project slug.
/// </summary>
internal sealed class FakeProjectWorkspaceLocator : IProjectWorkspaceLocator
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FakeProjectWorkspaceLocator"/>
    /// class.
    /// </summary>
    /// <param name="root">The absolute root directory of all workspaces.</param>
    public FakeProjectWorkspaceLocator(string root)
    {
        Root = root;
    }

    /// <summary>Gets the absolute root directory of all workspaces.</summary>
    public string Root { get; }

    /// <summary>
    /// Resolves the absolute path a workspace-relative file path points to
    /// inside the specified project's workspace.
    /// </summary>
    /// <param name="project">The project whose workspace is used.</param>
    /// <param name="relativePath">The workspace-relative path, with forward slashes.</param>
    /// <returns>The absolute path of the file.</returns>
    public string GetFullPath(GameProject project, string relativePath)
    {
        return Path.Combine(
            GetProjectRootPath(project),
            relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    public string GetProjectRootPath(GameProject project)
    {
        return Path.Combine(Root, project.Slug.Value);
    }
}
