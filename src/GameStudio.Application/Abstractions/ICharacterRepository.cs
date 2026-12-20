using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Provides access to the persisted character aggregates. Implemented by the
/// Persistence layer; archived characters are excluded by query filters.
/// </summary>
public interface ICharacterRepository
{
    /// <summary>Adds a newly created character to the store.</summary>
    /// <param name="character">The character to add.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddAsync(Character character, CancellationToken cancellationToken);

    /// <summary>Loads the character with the specified identifier.</summary>
    /// <param name="characterId">The character identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The character, or null when no live character with the identifier exists.</returns>
    Task<Character?> GetByIdAsync(Guid characterId, CancellationToken cancellationToken);

    /// <summary>Lists the live characters of the specified project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live characters of the project.</returns>
    Task<IReadOnlyList<Character>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether a live character with the specified slug exists
    /// inside the specified project.
    /// </summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="slug">The kebab-case slug to check.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>True when the slug is already taken inside the project.</returns>
    Task<bool> SlugExistsInProjectAsync(Guid projectId, string slug, CancellationToken cancellationToken);
}
