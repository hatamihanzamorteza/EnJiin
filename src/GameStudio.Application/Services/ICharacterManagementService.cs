using GameStudio.SharedKernel;

namespace GameStudio.Application;

/// <summary>
/// The use cases that manage characters and their directional relationships
/// inside a project, including the generation of the character and
/// relationship documentation files.
/// </summary>
public interface ICharacterManagementService
{
    /// <summary>
    /// Creates a new character inside a project, persists it and generates
    /// its documentation files. When generation fails, the character itself
    /// stays created and the failure is reported with the
    /// <c>Character.DocumentationFailed</c> error code.
    /// </summary>
    /// <param name="projectId">The identifier of the owning project.</param>
    /// <param name="command">The creation command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The created character, or the collected validation and precondition errors.</returns>
    Task<Result<CharacterDto>> CreateCharacterAsync(Guid projectId, CreateCharacterCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Updates a character by applying all non-null fields of the command;
    /// null fields keep their current values.
    /// </summary>
    /// <param name="characterId">The identifier of the character to update.</param>
    /// <param name="command">The update command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The updated character, or a not-found error.</returns>
    Task<Result<CharacterDto>> UpdateCharacterAsync(Guid characterId, UpdateCharacterCommand command, CancellationToken cancellationToken);

    /// <summary>Archives (soft deletes) a character.</summary>
    /// <param name="characterId">The identifier of the character to archive.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or a not-found error.</returns>
    Task<Result> ArchiveCharacterAsync(Guid characterId, CancellationToken cancellationToken);

    /// <summary>Loads the character with the specified identifier.</summary>
    /// <param name="characterId">The character identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The character, or null when it does not exist.</returns>
    Task<CharacterDto?> GetCharacterAsync(Guid characterId, CancellationToken cancellationToken);

    /// <summary>Lists the live characters of the specified project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live characters of the project.</returns>
    Task<IReadOnlyList<CharacterDto>> ListCharactersAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>
    /// Defines a new directional relationship between two characters of the
    /// project. Relationships are strictly directional: the reverse
    /// direction is an independent relationship that may or may not exist.
    /// </summary>
    /// <param name="projectId">The identifier of the owning project.</param>
    /// <param name="command">The creation command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The created relationship, or the precondition errors.</returns>
    Task<Result<RelationshipDto>> DefineRelationshipAsync(Guid projectId, CreateRelationshipCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Updates the perspective carried by an existing relationship.
    /// </summary>
    /// <param name="relationshipId">The identifier of the relationship to update.</param>
    /// <param name="command">The update command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The updated relationship, or a not-found error.</returns>
    Task<Result<RelationshipDto>> UpdateRelationshipAsync(Guid relationshipId, UpdateRelationshipCommand command, CancellationToken cancellationToken);

    /// <summary>Lists the live relationships of the specified project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live relationships of the project.</returns>
    Task<IReadOnlyList<RelationshipDto>> ListRelationshipsAsync(Guid projectId, CancellationToken cancellationToken);
}
