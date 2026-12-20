using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of
/// <see cref="ICharacterRelationshipRepository"/>. The existence check is
/// strictly directional, mirroring the domain semantics.
/// </summary>
internal sealed class FakeCharacterRelationshipRepository : ICharacterRelationshipRepository
{
    private readonly List<CharacterRelationship> _relationships = [];

    /// <summary>Gets the persisted relationships, for assertions.</summary>
    public IReadOnlyList<CharacterRelationship> Relationships => _relationships;

    public Task AddAsync(CharacterRelationship relationship, CancellationToken cancellationToken)
    {
        _relationships.Add(relationship);
        return Task.CompletedTask;
    }

    public Task<CharacterRelationship?> GetByIdAsync(Guid relationshipId, CancellationToken cancellationToken)
    {
        return Task.FromResult(_relationships.FirstOrDefault(relationship => relationship.Id == relationshipId));
    }

    public Task<IReadOnlyList<CharacterRelationship>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<CharacterRelationship>>(
            [.. _relationships.Where(relationship => relationship.ProjectId == projectId)]);
    }

    public Task<bool> ExistsBetweenAsync(Guid sourceCharacterId, Guid targetCharacterId, CancellationToken cancellationToken)
    {
        return Task.FromResult(_relationships.Any(relationship =>
            relationship.SourceCharacterId == sourceCharacterId
            && relationship.TargetCharacterId == targetCharacterId));
    }
}
