using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="IGameAssetRepository"/>.
/// </summary>
internal sealed class FakeGameAssetRepository : IGameAssetRepository
{
    private readonly List<GameAsset> _assets = [];

    /// <summary>Gets the persisted assets, for assertions.</summary>
    public IReadOnlyList<GameAsset> Assets => _assets;

    public Task AddAsync(GameAsset asset, CancellationToken cancellationToken)
    {
        _assets.Add(asset);
        return Task.CompletedTask;
    }

    public Task<GameAsset?> GetByIdAsync(Guid assetId, CancellationToken cancellationToken)
    {
        return Task.FromResult(_assets.FirstOrDefault(asset => asset.Id == assetId));
    }

    public Task<IReadOnlyList<GameAsset>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<GameAsset>>(
            [.. _assets.Where(asset => asset.ProjectId == projectId)]);
    }

    public Task<IReadOnlyList<GameAsset>> ListByProjectAsync(
        Guid projectId,
        AssetCategory category,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<GameAsset>>(
            [.. _assets.Where(asset => asset.ProjectId == projectId && asset.Category == category)]);
    }
}
