using GameStudio.SharedKernel;

namespace GameStudio.Application;

/// <summary>
/// The use cases that manage the life cycle of game projects: creation with
/// initial structure generation, updates, archiving and queries.
/// </summary>
public interface IProjectManagementService
{
    /// <summary>
    /// Creates a new project, persists it and generates its documentation
    /// structure. When structure generation fails, the project itself stays
    /// created and the failure is reported with the
    /// <c>Project.StructureGenerationFailed</c> error code.
    /// </summary>
    /// <param name="command">The creation command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The created project with its generated files, or the collected validation errors.</returns>
    Task<Result<CreatedProjectResult>> CreateProjectAsync(CreateProjectCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Updates a project by applying all non-null fields of the command;
    /// null fields keep their current values.
    /// </summary>
    /// <param name="projectId">The identifier of the project to update.</param>
    /// <param name="command">The update command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The updated project, or a not-found error.</returns>
    Task<Result<ProjectDto>> UpdateProjectAsync(Guid projectId, UpdateProjectCommand command, CancellationToken cancellationToken);

    /// <summary>Archives (soft deletes) a project.</summary>
    /// <param name="projectId">The identifier of the project to archive.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or a not-found error.</returns>
    Task<Result> ArchiveProjectAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Loads the project with the specified identifier.</summary>
    /// <param name="projectId">The project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The project, or null when it does not exist.</returns>
    Task<ProjectDto?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Lists all live projects.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live projects.</returns>
    Task<IReadOnlyList<ProjectDto>> ListProjectsAsync(CancellationToken cancellationToken);
}
