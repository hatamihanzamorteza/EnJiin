using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Provides access to the persisted world bible entries. Implemented by the
/// Persistence layer; archived entries are excluded by query filters.
/// </summary>
public interface IWorldEntryRepository
{
    /// <summary>Adds a newly created world entry to the store.</summary>
    /// <param name="entry">The world entry to add.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddAsync(WorldEntry entry, CancellationToken cancellationToken);

    /// <summary>Loads the world entry with the specified identifier.</summary>
    /// <param name="entryId">The world entry identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The entry, or null when no live entry with the identifier exists.</returns>
    Task<WorldEntry?> GetByIdAsync(Guid entryId, CancellationToken cancellationToken);

    /// <summary>Lists the live world entries of the specified project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live world entries of the project.</returns>
    Task<IReadOnlyList<WorldEntry>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether a live world entry with the specified slug exists
    /// inside the specified project and kind.
    /// </summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="kind">The kind of the entry.</param>
    /// <param name="slug">The kebab-case slug to check.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>True when the slug is already taken inside the project and kind.</returns>
    Task<bool> SlugExistsInProjectAsync(Guid projectId, WorldEntryKind kind, string slug, CancellationToken cancellationToken);
}
