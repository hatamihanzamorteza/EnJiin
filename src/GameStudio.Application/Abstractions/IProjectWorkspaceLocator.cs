using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Resolves the absolute path of a project's workspace folder on the local
/// machine, so generated files and the documentation registry can be kept in
/// sync. Implemented by the Infrastructure layer from the configured
/// workspace root.
/// </summary>
public interface IProjectWorkspaceLocator
{
    /// <summary>
    /// Returns the absolute path of the workspace folder of the specified
    /// project; the folder is named after the project slug.
    /// </summary>
    /// <param name="project">The project whose workspace folder is resolved.</param>
    /// <returns>The absolute path of the project's workspace folder.</returns>
    string GetProjectRootPath(GameProject project);
}
