using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Provides access to the persisted character relationship aggregates.
/// Implemented by the Persistence layer; archived relationships are excluded
/// by query filters.
/// </summary>
public interface ICharacterRelationshipRepository
{
    /// <summary>Adds a newly created relationship to the store.</summary>
    /// <param name="relationship">The relationship to add.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddAsync(CharacterRelationship relationship, CancellationToken cancellationToken);

    /// <summary>Loads the relationship with the specified identifier.</summary>
    /// <param name="relationshipId">The relationship identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The relationship, or null when no live relationship with the identifier exists.</returns>
    Task<CharacterRelationship?> GetByIdAsync(Guid relationshipId, CancellationToken cancellationToken);

    /// <summary>Lists the live relationships of the specified project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live relationships of the project.</returns>
    Task<IReadOnlyList<CharacterRelationship>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether a live relationship from the specified source
    /// character to the specified target character exists. Relationships are
    /// strictly directional: the check covers only the given direction.
    /// </summary>
    /// <param name="sourceCharacterId">The character whose perspective is described.</param>
    /// <param name="targetCharacterId">The character being related to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>True when a relationship in the given direction exists.</returns>
    Task<bool> ExistsBetweenAsync(Guid sourceCharacterId, Guid targetCharacterId, CancellationToken cancellationToken);
}
