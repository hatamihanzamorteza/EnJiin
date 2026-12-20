using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GameStudio.Application;

/// <summary>
/// The implementation of <see cref="ICharacterManagementService"/>: manages
/// characters and their directional relationships, generating the
/// corresponding documentation files.
/// </summary>
public sealed class CharacterManagementService : ICharacterManagementService
{
    private const int NameMaxLength = 100;
    private const int SummaryMaxLength = 1000;
    private const int MinAge = 0;
    private const int MaxAge = 200;

    private readonly ICharacterRepository _characterRepository;
    private readonly ICharacterRelationshipRepository _relationshipRepository;
    private readonly IGameProjectRepository _projectRepository;
    private readonly IDocumentationRepository _documentationRepository;
    private readonly IDocumentationGenerator _documentationGenerator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUserContext _currentUser;
    private readonly ILogger<CharacterManagementService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CharacterManagementService"/>
    /// class.
    /// </summary>
    /// <param name="characterRepository">The character repository.</param>
    /// <param name="relationshipRepository">The relationship repository.</param>
    /// <param name="projectRepository">The project repository.</param>
    /// <param name="documentationRepository">The documentation registry repository.</param>
    /// <param name="documentationGenerator">The documentation generator.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="clock">The clock abstraction.</param>
    /// <param name="currentUser">The acting user context.</param>
    /// <param name="logger">The service logger.</param>
    public CharacterManagementService(
        ICharacterRepository characterRepository,
        ICharacterRelationshipRepository relationshipRepository,
        IGameProjectRepository projectRepository,
        IDocumentationRepository documentationRepository,
        IDocumentationGenerator documentationGenerator,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUserContext currentUser,
        ILogger<CharacterManagementService> logger)
    {
        _characterRepository = characterRepository ?? throw new ArgumentNullException(nameof(characterRepository));
        _relationshipRepository = relationshipRepository ?? throw new ArgumentNullException(nameof(relationshipRepository));
        _projectRepository = projectRepository ?? throw new ArgumentNullException(nameof(projectRepository));
        _documentationRepository = documentationRepository ?? throw new ArgumentNullException(nameof(documentationRepository));
        _documentationGenerator = documentationGenerator ?? throw new ArgumentNullException(nameof(documentationGenerator));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<Result<CharacterDto>> CreateCharacterAsync(
        Guid projectId,
        CreateCharacterCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        List<Error> validationErrors = Validate(command);
        if (validationErrors.Count > 0)
        {
            return Result<CharacterDto>.Failure([.. validationErrors]);
        }

        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result<CharacterDto>.Failure(ErrorCatalog.ProjectNotFound);
        }

        string slug = Slug.Generate(command.Name);

        if (await _characterRepository.SlugExistsInProjectAsync(projectId, slug, cancellationToken))
        {
            return Result<CharacterDto>.Failure(ErrorCatalog.CharacterSlugTaken);
        }

        Character character = Character.Create(
            projectId,
            command.Name,
            slug,
            command.IsPlayableCharacter,
            command.Age,
            command.Role,
            command.Summary,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _characterRepository.AddAsync(character, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // The character is persisted at this point. A failing documentation
        // generation therefore leaves the character created and reports the
        // failure back instead of rolling anything back.
        IReadOnlyList<GeneratedFile> files;
        try
        {
            files = await _documentationGenerator.GenerateCharacterFilesAsync(project, character, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Generating the documentation for character {CharacterId} failed; the character itself stays created.",
                character.Id);

            return Result<CharacterDto>.Failure(
                ErrorCatalog.CharacterDocumentationFailed.WithDescription(ex.Message));
        }

        await RegisterDocumentationAsync(projectId, files, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<CharacterDto>.Success(character.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result<CharacterDto>> UpdateCharacterAsync(
        Guid characterId,
        UpdateCharacterCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        Character? character = await _characterRepository.GetByIdAsync(characterId, cancellationToken);
        if (character is null)
        {
            return Result<CharacterDto>.Failure(ErrorCatalog.CharacterNotFound);
        }

        character.UpdateProfile(
            command.Name ?? character.Name,
            command.IsPlayableCharacter ?? character.IsPlayableCharacter,
            command.Age ?? character.Age,
            command.Role ?? character.Role,
            command.Summary ?? character.Summary,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<CharacterDto>.Success(character.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result> ArchiveCharacterAsync(Guid characterId, CancellationToken cancellationToken)
    {
        Character? character = await _characterRepository.GetByIdAsync(characterId, cancellationToken);
        if (character is null)
        {
            return Result.Failure(ErrorCatalog.CharacterNotFound);
        }

        character.Archive(_currentUser.DisplayName, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<CharacterDto?> GetCharacterAsync(Guid characterId, CancellationToken cancellationToken)
    {
        Character? character = await _characterRepository.GetByIdAsync(characterId, cancellationToken);

        return character?.ToDto();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CharacterDto>> ListCharactersAsync(
        Guid projectId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Character> characters = await _characterRepository.ListByProjectAsync(projectId, cancellationToken);

        return [.. characters.Select(character => character.ToDto())];
    }

    /// <inheritdoc />
    public async Task<Result<RelationshipDto>> DefineRelationshipAsync(
        Guid projectId,
        CreateRelationshipCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result<RelationshipDto>.Failure(ErrorCatalog.ProjectNotFound);
        }

        Character? source = await _characterRepository.GetByIdAsync(command.SourceCharacterId, cancellationToken);
        Character? target = await _characterRepository.GetByIdAsync(command.TargetCharacterId, cancellationToken);

        if (source is null || target is null
            || source.ProjectId != projectId || target.ProjectId != projectId)
        {
            return Result<RelationshipDto>.Failure(ErrorCatalog.CharacterNotFound);
        }

        if (source.Id == target.Id)
        {
            return Result<RelationshipDto>.Failure(ErrorCatalog.RelationshipSelfReference);
        }

        // Strictly directional: the reverse direction (B to A) is an
        // independent relationship and does not block this one.
        if (await _relationshipRepository.ExistsBetweenAsync(source.Id, target.Id, cancellationToken))
        {
            return Result<RelationshipDto>.Failure(ErrorCatalog.RelationshipAlreadyDefined);
        }

        CharacterRelationship relationship = CharacterRelationship.Create(
            projectId,
            source.Id,
            target.Id,
            command.Type,
            command.Sentiment,
            command.SourcePerspective,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _relationshipRepository.AddAsync(relationship, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // The relationship is persisted at this point. A failing
        // documentation generation therefore leaves the relationship created
        // and reports the failure back instead of rolling anything back.
        IReadOnlyList<GeneratedFile> files;
        try
        {
            files = await _documentationGenerator.GenerateRelationshipFileAsync(
                project,
                relationship,
                source,
                target,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Generating the documentation for relationship {RelationshipId} failed; the relationship itself stays created.",
                relationship.Id);

            return Result<RelationshipDto>.Failure(
                ErrorCatalog.RelationshipDocumentationFailed.WithDescription(ex.Message));
        }

        await RegisterDocumentationAsync(projectId, files, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<RelationshipDto>.Success(relationship.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result<RelationshipDto>> UpdateRelationshipAsync(
        Guid relationshipId,
        UpdateRelationshipCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        CharacterRelationship? relationship =
            await _relationshipRepository.GetByIdAsync(relationshipId, cancellationToken);
        if (relationship is null)
        {
            return Result<RelationshipDto>.Failure(ErrorCatalog.RelationshipNotFound);
        }

        relationship.UpdatePerspective(
            command.Type,
            command.Sentiment,
            command.SourcePerspective,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<RelationshipDto>.Success(relationship.ToDto());
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RelationshipDto>> ListRelationshipsAsync(
        Guid projectId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CharacterRelationship> relationships =
            await _relationshipRepository.ListByProjectAsync(projectId, cancellationToken);

        return [.. relationships.Select(relationship => relationship.ToDto())];
    }

    private static List<Error> Validate(CreateCharacterCommand command)
    {
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            errors.Add(ErrorCatalog.CharacterNameRequired);
        }
        else if (command.Name.Length > NameMaxLength)
        {
            errors.Add(ErrorCatalog.CharacterNameTooLong);
        }
        else if (!Slug.TryGenerate(command.Name, out _))
        {
            errors.Add(ErrorCatalog.CharacterSlugGenerationFailed);
        }

        if (command.Age is < MinAge or > MaxAge)
        {
            errors.Add(ErrorCatalog.CharacterAgeInvalid);
        }

        if (command.Summary is { Length: > SummaryMaxLength })
        {
            errors.Add(ErrorCatalog.CharacterSummaryTooLong);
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
