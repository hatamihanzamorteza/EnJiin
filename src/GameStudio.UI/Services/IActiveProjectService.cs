using GameStudio.Application;

namespace GameStudio.UI.Services;

/// <summary>
/// Holds the project the user is currently working in, shared across pages.
/// </summary>
public interface IActiveProjectService
{
    /// <summary>Gets the active project, or null when none is open.</summary>
    ProjectDto? Current { get; }

    /// <summary>Gets the identifier of the active project, or null when none is open.</summary>
    Guid? CurrentProjectId { get; }

    /// <summary>Raised after <see cref="Current"/> changed.</summary>
    event EventHandler<ProjectDto?>? CurrentProjectChanged;

    /// <summary>Sets the active project.</summary>
    /// <param name="project">The project to activate, or null to close the workspace.</param>
    void Set(ProjectDto? project);
}
