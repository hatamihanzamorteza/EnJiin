using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.UI.Tests;

/// <summary>
/// In-memory implementation of <see cref="IProjectManagementService"/> that
/// records the creation command and can be configured to fail.
/// </summary>
internal sealed class FakeProjectManagementService : IProjectManagementService
{
    private readonly Error? _createError;

    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="FakeProjectManagementService"/> class.
    /// </summary>
    /// <param name="createError">The error creations fail with, or null for success.</param>
    public FakeProjectManagementService(Error? createError = null)
    {
        _createError = createError;
    }

    /// <summary>Gets the projects returned by queries; seeded by tests.</summary>
    public List<ProjectDto> Projects { get; } = [];

    /// <summary>Gets the creation command the service received last, or null.</summary>
    public CreateProjectCommand? ReceivedCreateCommand { get; private set; }

    /// <summary>Gets the number of creation calls.</summary>
    public int CreateCallCount { get; private set; }

    /// <inheritdoc />
    public Task<Result<CreatedProjectResult>> CreateProjectAsync(CreateProjectCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        ReceivedCreateCommand = command;
        CreateCallCount++;

        if (_createError is not null)
        {
            return Task.FromResult(Result<CreatedProjectResult>.Failure(_createError));
        }

        ProjectDto project = TestDtos.ProjectFromCommand(command, Guid.NewGuid());
        Projects.Add(project);

        return Task.FromResult(Result<CreatedProjectResult>.Success(
            new CreatedProjectResult(
                project,
                [new GeneratedFileDto("README.md", DocumentationArea.Project)])));
    }

    /// <inheritdoc />
    public Task<Result<ProjectDto>> UpdateProjectAsync(Guid projectId, UpdateProjectCommand command, CancellationToken cancellationToken)
    {
        ProjectDto? project = Projects.FirstOrDefault(candidate => candidate.Id == projectId);

        return Task.FromResult(project is null
            ? Result<ProjectDto>.Failure(new Error("Project.NotFound", "The project does not exist."))
            : Result<ProjectDto>.Success(project));
    }

    /// <inheritdoc />
    public Task<Result> ArchiveProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        ProjectDto? project = Projects.FirstOrDefault(candidate => candidate.Id == projectId);
        if (project is null)
        {
            return Task.FromResult(Result.Failure(new Error("Project.NotFound", "The project does not exist.")));
        }

        Projects.Remove(project);

        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<ProjectDto?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Projects.FirstOrDefault(candidate => candidate.Id == projectId));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ProjectDto>> ListProjectsAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<ProjectDto>>([.. Projects]);
    }
}
