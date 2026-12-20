using GameStudio.Application;
using GameStudio.Domain;
using Microsoft.Extensions.Options;

namespace GameStudio.Infrastructure;

/// <summary>
/// Resolves the workspace folder of a project under the configured workspace
/// root; the folder is named after the project slug.
/// </summary>
public sealed class ProjectWorkspaceLocator : IProjectWorkspaceLocator
{
    private readonly IOptions<WorkspaceOptions> _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectWorkspaceLocator"/>
    /// class.
    /// </summary>
    /// <param name="options">The workspace configuration.</param>
    public ProjectWorkspaceLocator(IOptions<WorkspaceOptions> options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public string GetProjectRootPath(GameProject project)
    {
        ArgumentNullException.ThrowIfNull(project);

        // The root is resolved per call so configuration changes apply without
        // restarting the application.
        string root = Path.GetFullPath(_options.Value.RootPath);

        return Path.Combine(root, project.Slug.Value);
    }
}
