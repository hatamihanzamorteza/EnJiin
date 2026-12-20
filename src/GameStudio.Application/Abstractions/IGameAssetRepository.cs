using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Provides access to the persisted game asset aggregates. Implemented by
/// the Persistence layer; archived assets are excluded by query filters.
/// </summary>
public interface IGameAssetRepository
{
    /// <summary>Adds a newly created asset to the store.</summary>
    /// <param name="asset">The asset to add.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddAsync(GameAsset asset, CancellationToken cancellationToken);

    /// <summary>Loads the asset with the specified identifier.</summary>
    /// <param name="assetId">The asset identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The asset, or null when no live asset with the identifier exists.</returns>
    Task<GameAsset?> GetByIdAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>Lists the live assets of the specified project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live assets of the project.</returns>
    Task<IReadOnlyList<GameAsset>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Lists the live assets of the specified project and category.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="category">The production category to filter by.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of live assets of the project in the given category.</returns>
    Task<IReadOnlyList<GameAsset>> ListByProjectAsync(Guid projectId, AssetCategory category, CancellationToken cancellationToken);
}
