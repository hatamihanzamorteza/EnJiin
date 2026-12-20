using GameStudio.Application;

namespace GameStudio.UI.Services;

/// <summary>
/// Holds the active project in memory; pages listen to
/// <see cref="IActiveProjectService.CurrentProjectChanged"/> to follow the
/// selection.
/// </summary>
public sealed class ActiveProjectService : IActiveProjectService
{
    /// <inheritdoc />
    public ProjectDto? Current { get; private set; }

    /// <inheritdoc />
    public Guid? CurrentProjectId => Current?.Id;

    /// <inheritdoc />
    public event EventHandler<ProjectDto?>? CurrentProjectChanged;

    /// <inheritdoc />
    public void Set(ProjectDto? project)
    {
        Current = project;
        CurrentProjectChanged?.Invoke(this, project);
    }
}
