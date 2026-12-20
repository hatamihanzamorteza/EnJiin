using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GameStudio.Application;

/// <summary>
/// The implementation of <see cref="IWorldService"/>: manages the world
/// bible entries of a project, generating the corresponding documentation
/// files.
/// </summary>
public sealed class WorldService : IWorldService
{
    private const int NameMaxLength = 100;
    private const int SummaryMaxLength = 1000;

    private readonly IWorldEntryRepository _worldEntryRepository;
    private readonly IGameProjectRepository _projectRepository;
    private readonly IDocumentationRepository _documentationRepository;
    private readonly IDocumentationGenerator _documentationGenerator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUserContext _currentUser;
    private readonly ILogger<WorldService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorldService"/> class.
    /// </summary>
    /// <param name="worldEntryRepository">The world entry repository.</param>
    /// <param name="projectRepository">The project repository.</param>
    /// <param name="documentationRepository">The documentation registry repository.</param>
    /// <param name="documentationGenerator">The documentation generator.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="clock">The clock abstraction.</param>
    /// <param name="currentUser">The acting user context.</param>
    /// <param name="logger">The service logger.</param>
    public WorldService(
        IWorldEntryRepository worldEntryRepository,
        IGameProjectRepository projectRepository,
        IDocumentationRepository documentationRepository,
        IDocumentationGenerator documentationGenerator,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUserContext currentUser,
        ILogger<WorldService> logger)
    {
        _worldEntryRepository = worldEntryRepository ?? throw new ArgumentNullException(nameof(worldEntryRepository));
        _projectRepository = projectRepository ?? throw new ArgumentNullException(nameof(projectRepository));
        _documentationRepository = documentationRepository ?? throw new ArgumentNullException(nameof(documentationRepository));
        _documentationGenerator = documentationGenerator ?? throw new ArgumentNullException(nameof(documentationGenerator));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<Result<WorldEntryDto>> CreateWorldEntryAsync(
        Guid projectId,
        CreateWorldEntryCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        List<Error> validationErrors = Validate(command);
        if (validationErrors.Count > 0)
        {
            return Result<WorldEntryDto>.Failure([.. validationErrors]);
        }

        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result<WorldEntryDto>.Failure(ErrorCatalog.ProjectNotFound);
        }

        string slug = Slug.Generate(command.Name);

        if (await _worldEntryRepository.SlugExistsInProjectAsync(projectId, command.Kind, slug, cancellationToken))
        {
            return Result<WorldEntryDto>.Failure(ErrorCatalog.WorldSlugTaken);
        }

        WorldEntry entry = WorldEntry.Create(
            projectId,
            command.Kind,
            command.Name,
            slug,
            command.Summary,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _worldEntryRepository.AddAsync(entry, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // The entry is persisted at this point. A failing documentation
        // generation therefore leaves the entry created and reports the
        // failure back instead of rolling anything back.
        IReadOnlyList<GeneratedFile> files;
        try
        {
            files = await _documentationGenerator.GenerateWorldEntryFileAsync(project, entry, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Generating the documentation for world entry {EntryId} failed; the entry itself stays created.",
                entry.Id);

            return Result<WorldEntryDto>.Failure(
                ErrorCatalog.WorldDocumentationFailed.WithDescription(ex.Message));
        }

        await RegisterDocumentationAsync(projectId, files, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<WorldEntryDto>.Success(entry.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result<WorldEntryDto>> UpdateWorldEntryAsync(
        Guid entryId,
        UpdateWorldEntryCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        WorldEntry? entry = await _worldEntryRepository.GetByIdAsync(entryId, cancellationToken);
        if (entry is null)
        {
            return Result<WorldEntryDto>.Failure(ErrorCatalog.WorldNotFound);
        }

        entry.UpdateDetails(
            command.Name ?? entry.Name,
            command.Summary ?? entry.Summary,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<WorldEntryDto>.Success(entry.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result> ArchiveWorldEntryAsync(Guid entryId, CancellationToken cancellationToken)
    {
        WorldEntry? entry = await _worldEntryRepository.GetByIdAsync(entryId, cancellationToken);
        if (entry is null)
        {
            return Result.Failure(ErrorCatalog.WorldNotFound);
        }

        entry.Archive(_currentUser.DisplayName, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WorldEntryDto>> ListWorldEntriesAsync(
        Guid projectId,
        WorldEntryKind? kind,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<WorldEntry> entries =
            await _worldEntryRepository.ListByProjectAsync(projectId, cancellationToken);

        IEnumerable<WorldEntry> filtered = kind is null
            ? entries
            : entries.Where(entry => entry.Kind == kind.Value);

        return [.. filtered.Select(entry => entry.ToDto())];
    }

    /// <inheritdoc />
    public async Task<WorldEntryDto?> GetWorldEntryAsync(Guid entryId, CancellationToken cancellationToken)
    {
        WorldEntry? entry = await _worldEntryRepository.GetByIdAsync(entryId, cancellationToken);

        return entry?.ToDto();
    }

    private static List<Error> Validate(CreateWorldEntryCommand command)
    {
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            errors.Add(ErrorCatalog.WorldNameRequired);
        }
        else if (command.Name.Length > NameMaxLength)
        {
            errors.Add(ErrorCatalog.WorldNameTooLong);
        }
        else if (!Slug.TryGenerate(command.Name, out _))
        {
            errors.Add(ErrorCatalog.WorldSlugGenerationFailed);
        }

        if (command.Summary is { Length: > SummaryMaxLength })
        {
            errors.Add(ErrorCatalog.WorldSummaryTooLong);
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
