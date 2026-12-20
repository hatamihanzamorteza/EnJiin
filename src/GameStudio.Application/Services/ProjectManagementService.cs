using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GameStudio.Application;

/// <summary>
/// The implementation of <see cref="IProjectManagementService"/>: creates
/// projects with their generated documentation structure, updates and
/// archives them and answers project queries.
/// </summary>
public sealed class ProjectManagementService : IProjectManagementService
{
    private const int NameMaxLength = 100;
    private const int DescriptionMaxLength = 2000;
    private const int TargetAudienceMaxLength = 200;
    private const int TargetPerformanceMaxLength = 200;

    private readonly IGameProjectRepository _projectRepository;
    private readonly IDocumentationRepository _documentationRepository;
    private readonly IDocumentationGenerator _documentationGenerator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUserContext _currentUser;
    private readonly ILogger<ProjectManagementService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectManagementService"/>
    /// class.
    /// </summary>
    /// <param name="projectRepository">The project repository.</param>
    /// <param name="documentationRepository">The documentation registry repository.</param>
    /// <param name="documentationGenerator">The documentation generator.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="clock">The clock abstraction.</param>
    /// <param name="currentUser">The acting user context.</param>
    /// <param name="logger">The service logger.</param>
    public ProjectManagementService(
        IGameProjectRepository projectRepository,
        IDocumentationRepository documentationRepository,
        IDocumentationGenerator documentationGenerator,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUserContext currentUser,
        ILogger<ProjectManagementService> logger)
    {
        _projectRepository = projectRepository ?? throw new ArgumentNullException(nameof(projectRepository));
        _documentationRepository = documentationRepository ?? throw new ArgumentNullException(nameof(documentationRepository));
        _documentationGenerator = documentationGenerator ?? throw new ArgumentNullException(nameof(documentationGenerator));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<Result<CreatedProjectResult>> CreateProjectAsync(
        CreateProjectCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        List<Error> validationErrors = Validate(command);
        if (validationErrors.Count > 0)
        {
            return Result<CreatedProjectResult>.Failure([.. validationErrors]);
        }

        string slug = Slug.Generate(command.Name);

        if (await _projectRepository.SlugExistsAsync(slug, cancellationToken))
        {
            return Result<CreatedProjectResult>.Failure(ErrorCatalog.ProjectSlugTaken);
        }

        GameProject project = GameProject.Create(
            command.Name,
            slug,
            command.Description,
            command.Genre,
            command.Scale,
            command.Engine,
            command.Perspective,
            command.Multiplayer,
            command.Complexity,
            command.VisualStyle,
            command.TargetAudience,
            command.TargetPerformance,
            command.TargetPlatforms,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _projectRepository.AddAsync(project, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // The project is persisted at this point. A failing structure
        // generation therefore leaves the project created and reports the
        // failure back instead of rolling anything back.
        IReadOnlyList<GeneratedFile> files;
        try
        {
            files = await _documentationGenerator.GenerateProjectStructureAsync(project, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Generating the project structure for project {ProjectId} failed; the project itself stays created.",
                project.Id);

            return Result<CreatedProjectResult>.Failure(
                ErrorCatalog.ProjectStructureGenerationFailed.WithDescription(ex.Message));
        }

        await RegisterDocumentationAsync(project.Id, files, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<CreatedProjectResult>.Success(
            new CreatedProjectResult(project.ToDto(), files.ToDtos()));
    }

    /// <inheritdoc />
    public async Task<Result<ProjectDto>> UpdateProjectAsync(
        Guid projectId,
        UpdateProjectCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result<ProjectDto>.Failure(ErrorCatalog.ProjectNotFound);
        }

        project.UpdateBasics(
            command.Name ?? project.Name,
            command.Description ?? project.Description,
            command.Genre ?? project.Genre,
            command.Scale ?? project.Scale,
            command.TargetAudience ?? project.TargetAudience,
            _currentUser.DisplayName,
            _clock.UtcNow);

        project.UpdateTechnical(
            command.Engine ?? project.Engine,
            command.Perspective ?? project.Perspective,
            command.Multiplayer ?? project.Multiplayer,
            command.Complexity ?? project.Complexity,
            command.VisualStyle ?? project.VisualStyle,
            command.TargetPerformance ?? project.TargetPerformance,
            command.TargetPlatforms ?? project.TargetPlatforms,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<ProjectDto>.Success(project.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result> ArchiveProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure(ErrorCatalog.ProjectNotFound);
        }

        project.Archive(_currentUser.DisplayName, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<ProjectDto?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);

        return project?.ToDto();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProjectDto>> ListProjectsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<GameProject> projects = await _projectRepository.ListAsync(cancellationToken);

        return [.. projects.Select(project => project.ToDto())];
    }

    private static List<Error> Validate(CreateProjectCommand command)
    {
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            errors.Add(ErrorCatalog.ProjectNameRequired);
        }
        else if (command.Name.Length > NameMaxLength)
        {
            errors.Add(ErrorCatalog.ProjectNameTooLong);
        }
        else if (!Slug.TryGenerate(command.Name, out _))
        {
            errors.Add(ErrorCatalog.ProjectSlugGenerationFailed);
        }

        if (command.Description is { Length: > DescriptionMaxLength })
        {
            errors.Add(ErrorCatalog.ProjectDescriptionTooLong);
        }

        if (command.TargetAudience is { Length: > TargetAudienceMaxLength })
        {
            errors.Add(ErrorCatalog.ProjectTargetAudienceTooLong);
        }

        if (command.TargetPerformance is { Length: > TargetPerformanceMaxLength })
        {
            errors.Add(ErrorCatalog.ProjectTargetPerformanceTooLong);
        }

        if (command.TargetPlatforms is not { Count: > 0 })
        {
            errors.Add(ErrorCatalog.ProjectPlatformsRequired);
        }

        return errors;
    }

    private async Task RegisterDocumentationAsync(
        Guid projectId,
        IReadOnlyList<GeneratedFile> files,
        CancellationToken cancellationToken)
    {
        if (files.Count == 0)
        {
            return;
        }

        List<DocumentationEntry> entries =
        [
            .. files.Select(file => DocumentationEntry.Create(
                projectId,
                file.Area,
                file.RelativePath,
                _clock.UtcNow))
        ];

        await _documentationRepository.AddRangeAsync(entries, cancellationToken);
    }
}
