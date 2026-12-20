using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.UI.Tests;

/// <summary>
/// In-memory implementation of <see cref="ICharacterManagementService"/> that
/// records the character and relationship commands and can be configured to
/// fail.
/// </summary>
internal sealed class FakeCharacterManagementService : ICharacterManagementService
{
    private readonly Error? _createCharacterError;
    private readonly Error? _defineRelationshipError;

    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="FakeCharacterManagementService"/> class.
    /// </summary>
    /// <param name="createCharacterError">The error character creations fail with, or null for success.</param>
    /// <param name="defineRelationshipError">The error relationship definitions fail with, or null for success.</param>
    public FakeCharacterManagementService(
        Error? createCharacterError = null,
        Error? defineRelationshipError = null)
    {
        _createCharacterError = createCharacterError;
        _defineRelationshipError = defineRelationshipError;
    }

    /// <summary>Gets the characters returned by queries; seeded by tests.</summary>
    public List<CharacterDto> Characters { get; } = [];

    /// <summary>Gets the relationships returned by queries; seeded by tests.</summary>
    public List<RelationshipDto> Relationships { get; } = [];

    /// <summary>Gets the project identifier the last character creation targeted, or null.</summary>
    public Guid? ReceivedCreateCharacterProjectId { get; private set; }

    /// <summary>Gets the character command the service received last, or null.</summary>
    public CreateCharacterCommand? ReceivedCreateCharacterCommand { get; private set; }

    /// <summary>Gets the project identifier the last relationship definition targeted, or null.</summary>
    public Guid? ReceivedRelationshipProjectId { get; private set; }

    /// <summary>Gets the relationship command the service received last, or null.</summary>
    public CreateRelationshipCommand? ReceivedRelationshipCommand { get; private set; }

    /// <inheritdoc />
    public Task<Result<CharacterDto>> CreateCharacterAsync(Guid projectId, CreateCharacterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        ReceivedCreateCharacterProjectId = projectId;
        ReceivedCreateCharacterCommand = command;

        if (_createCharacterError is not null)
        {
            return Task.FromResult(Result<CharacterDto>.Failure(_createCharacterError));
        }

        CharacterDto character = new(
            Guid.NewGuid(),
            projectId,
            command.Name,
            Slug.Generate(command.Name),
            command.IsPlayableCharacter,
            command.Age,
            command.Role,
            command.Summary,
            TestDtos.Now,
            TestDtos.Now,
            IsArchived: false);
        Characters.Add(character);

        return Task.FromResult(Result<CharacterDto>.Success(character));
    }

    /// <inheritdoc />
    public Task<Result<CharacterDto>> UpdateCharacterAsync(Guid characterId, UpdateCharacterCommand command, CancellationToken cancellationToken)
    {
        CharacterDto? character = Characters.FirstOrDefault(candidate => candidate.Id == characterId);

        return Task.FromResult(character is null
            ? Result<CharacterDto>.Failure(new Error("Character.NotFound", "The character does not exist."))
            : Result<CharacterDto>.Success(character));
    }

    /// <inheritdoc />
    public Task<Result> ArchiveCharacterAsync(Guid characterId, CancellationToken cancellationToken)
    {
        CharacterDto? character = Characters.FirstOrDefault(candidate => candidate.Id == characterId);
        if (character is null)
        {
            return Task.FromResult(Result.Failure(new Error("Character.NotFound", "The character does not exist.")));
        }

        Characters.Remove(character);

        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<CharacterDto?> GetCharacterAsync(Guid characterId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Characters.FirstOrDefault(candidate => candidate.Id == characterId));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<CharacterDto>> ListCharactersAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<CharacterDto>>(
            [.. Characters.Where(character => character.ProjectId == projectId)]);
    }

    /// <inheritdoc />
    public Task<Result<RelationshipDto>> DefineRelationshipAsync(Guid projectId, CreateRelationshipCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        ReceivedRelationshipProjectId = projectId;
        ReceivedRelationshipCommand = command;

        if (_defineRelationshipError is not null)
        {
            return Task.FromResult(Result<RelationshipDto>.Failure(_defineRelationshipError));
        }

        RelationshipDto relationship = new(
            Guid.NewGuid(),
            projectId,
            command.SourceCharacterId,
            command.TargetCharacterId,
            command.Type,
            command.Sentiment,
            command.SourcePerspective,
            TestDtos.Now,
            TestDtos.Now);
        Relationships.Add(relationship);

        return Task.FromResult(Result<RelationshipDto>.Success(relationship));
    }

    /// <inheritdoc />
    public Task<Result<RelationshipDto>> UpdateRelationshipAsync(Guid relationshipId, UpdateRelationshipCommand command, CancellationToken cancellationToken)
    {
        RelationshipDto? relationship = Relationships.FirstOrDefault(candidate => candidate.Id == relationshipId);

        return Task.FromResult(relationship is null
            ? Result<RelationshipDto>.Failure(new Error("Relationship.NotFound", "The relationship does not exist."))
            : Result<RelationshipDto>.Success(relationship));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<RelationshipDto>> ListRelationshipsAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<RelationshipDto>>(
            [.. Relationships.Where(relationship => relationship.ProjectId == projectId)]);
    }
}
