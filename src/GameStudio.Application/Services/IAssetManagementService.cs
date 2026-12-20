using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.Application;

/// <summary>
/// The use cases that manage the production assets of a project, including
/// the generation of their documentation files.
/// </summary>
public interface IAssetManagementService
{
    /// <summary>
    /// Creates a new production asset inside a project, persists it and
    /// generates its documentation file. When generation fails, the asset
    /// itself stays created and the failure is reported with the
    /// <c>Asset.DocumentationFailed</c> error code.
    /// </summary>
    /// <param name="projectId">The identifier of the owning project.</param>
    /// <param name="command">The creation command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The created asset, or the collected validation and precondition errors.</returns>
    Task<Result<AssetDto>> CreateAssetAsync(Guid projectId, CreateAssetCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Updates an asset by applying all non-null fields of the command; null
    /// fields keep their current values. The category cannot be changed.
    /// </summary>
    /// <param name="assetId">The identifier of the asset to update.</param>
    /// <param name="command">The update command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The updated asset, or a not-found error.</returns>
    Task<Result<AssetDto>> UpdateAssetAsync(Guid assetId, UpdateAssetCommand command, CancellationToken cancellationToken);

    /// <summary>Archives (soft deletes) an asset.</summary>
    /// <param name="assetId">The identifier of the asset to archive.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or a not-found error.</returns>
    Task<Result> ArchiveAssetAsync(Guid assetId, CancellationToken cancellationToken);

    /// <summary>Lists the live assets of the specified project, optionally filtered by category.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="category">The category to filter by, or null to list all categories.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of matching live assets.</returns>
    Task<IReadOnlyList<AssetDto>> ListAssetsAsync(Guid projectId, AssetCategory? category, CancellationToken cancellationToken);

    /// <summary>Loads the asset with the specified identifier.</summary>
    /// <param name="assetId">The asset identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The asset, or null when it does not exist.</returns>
    Task<AssetDto?> GetAssetAsync(Guid assetId, CancellationToken cancellationToken);
}
