using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Provides access to the persisted game project aggregates. Implemented by
/// the Persistence layer; archived projects are excluded by query filters.
/// </summary>
public interface IGameProjectRepository
{
    /// <summary>Adds a newly created project to the store.</summary>
    /// <param name="project">The project to add.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddAsync(GameProject project, CancellationToken cancellationToken);

    /// <summary>Loads the project with the specified identifier.</summary>
    /// <param name="projectId">The project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The project, or null when no live project with the identifier exists.</returns>
    Task<GameProject?> GetByIdAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Lists all live projects.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live projects.</returns>
    Task<IReadOnlyList<GameProject>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Determines whether a project with the specified slug exists.</summary>
    /// <param name="slug">The kebab-case slug to check.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>True when the slug is already taken by a live project.</returns>
    Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken);
}
