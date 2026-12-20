using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GameStudio.Application;

/// <summary>
/// The implementation of <see cref="IDocumentationService"/>: lists the
/// registered documentation files, regenerates the project structure and
/// reads the content of registered files from the project workspace.
/// </summary>
public sealed class DocumentationService : IDocumentationService
{
    private static readonly HashSet<DocumentationArea> StructuralAreas =
    [
        DocumentationArea.Project,
        DocumentationArea.Game,
        DocumentationArea.Programming,
        DocumentationArea.Art,
        DocumentationArea.Animation,
        DocumentationArea.Audio,
        DocumentationArea.Production,
        DocumentationArea.Assets
    ];

    private readonly IGameProjectRepository _projectRepository;
    private readonly IDocumentationRepository _documentationRepository;
    private readonly IDocumentationGenerator _documentationGenerator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IFileStorage _fileStorage;
    private readonly IProjectWorkspaceLocator _workspaceLocator;
    private readonly IClock _clock;
    private readonly ILogger<DocumentationService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentationService"/>
    /// class.
    /// </summary>
    /// <param name="projectRepository">The project repository.</param>
    /// <param name="documentationRepository">The documentation registry repository.</param>
    /// <param name="documentationGenerator">The documentation generator.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="fileStorage">The file storage abstraction.</param>
    /// <param name="workspaceLocator">The workspace folder locator.</param>
    /// <param name="clock">The clock abstraction.</param>
    /// <param name="logger">The service logger.</param>
    public DocumentationService(
        IGameProjectRepository projectRepository,
        IDocumentationRepository documentationRepository,
        IDocumentationGenerator documentationGenerator,
        IUnitOfWork unitOfWork,
        IFileStorage fileStorage,
        IProjectWorkspaceLocator workspaceLocator,
        IClock clock,
        ILogger<DocumentationService> logger)
    {
        _projectRepository = projectRepository ?? throw new ArgumentNullException(nameof(projectRepository));
        _documentationRepository = documentationRepository ?? throw new ArgumentNullException(nameof(documentationRepository));
        _documentationGenerator = documentationGenerator ?? throw new ArgumentNullException(nameof(documentationGenerator));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _fileStorage = fileStorage ?? throw new ArgumentNullException(nameof(fileStorage));
        _workspaceLocator = workspaceLocator ?? throw new ArgumentNullException(nameof(workspaceLocator));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentationEntryDto>> ListFilesAsync(
        Guid projectId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DocumentationEntry> entries =
            await _documentationRepository.ListByProjectAsync(projectId, cancellationToken);

        return [.. entries.Select(entry => entry.ToDto())];
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<GeneratedFileDto>>> RegenerateProjectStructureAsync(
        Guid projectId,
        CancellationToken cancellationToken)
    {
        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result<IReadOnlyList<GeneratedFileDto>>.Failure(ErrorCatalog.ProjectNotFound);
        }

        IReadOnlyList<GeneratedFile> files;
        try
        {
            files = await _documentationGenerator.GenerateProjectStructureAsync(project, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Regenerating the project structure for project {ProjectId} failed.",
                projectId);

            return Result<IReadOnlyList<GeneratedFileDto>>.Failure(
                ErrorCatalog.ProjectStructureGenerationFailed.WithDescription(ex.Message));
        }

        IReadOnlyList<DocumentationEntry> existingEntries =
            await _documentationRepository.ListByProjectAsync(projectId, cancellationToken);

        List<DocumentationEntry> structuralEntries = [.. existingEntries.Where(IsStructural)];
        if (structuralEntries.Count > 0)
        {
            await _documentationRepository.RemoveRangeAsync(structuralEntries, cancellationToken);
        }

        List<DocumentationEntry> regeneratedEntries =
        [
            .. files.Select(file => DocumentationEntry.Create(
                projectId,
                file.Area,
                file.RelativePath,
                _clock.UtcNow))
        ];

        if (regeneratedEntries.Count > 0)
        {
            await _documentationRepository.AddRangeAsync(regeneratedEntries, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<IReadOnlyList<GeneratedFileDto>>.Success(files.ToDtos());
    }

    /// <inheritdoc />
    public async Task<Result<string>> ReadFileAsync(
        Guid projectId,
        string relativePath,
        CancellationToken cancellationToken)
    {
        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result<string>.Failure(ErrorCatalog.ProjectNotFound);
        }

        IReadOnlyList<DocumentationEntry> entries =
            await _documentationRepository.ListByProjectAsync(projectId, cancellationToken);

        // Security boundary: only files whose relative path is registered
        // for the project are readable. Registered paths are validated by the
        // domain to be relative and to stay inside the workspace, so no path
        // outside the workspace can be combined below.
        string normalizedPath = NormalizeSeparators(relativePath);
        if (!entries.Any(entry => string.Equals(entry.RelativePath, normalizedPath, StringComparison.Ordinal)))
        {
            return Result<string>.Failure(ErrorCatalog.DocumentationFileNotRegistered);
        }

        string workspaceRoot = _workspaceLocator.GetProjectRootPath(project);
        string fullPath = Path.Combine(workspaceRoot, normalizedPath.Replace('/', Path.DirectorySeparatorChar));

        try
        {
            string content = await _fileStorage.ReadAllTextAsync(fullPath, cancellationToken);

            return Result<string>.Success(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(
                ex,
                "Reading the registered documentation file {RelativePath} for project {ProjectId} failed.",
                normalizedPath,
                projectId);

            return Result<string>.Failure(
                ErrorCatalog.DocumentationFileReadFailed.WithDescription(ex.Message));
        }
    }

    private static bool IsStructural(DocumentationEntry entry)
    {
        return StructuralAreas.Contains(entry.Area);
    }

    private static string NormalizeSeparators(string relativePath)
    {
        return relativePath.Replace('\\', '/');
    }
}
