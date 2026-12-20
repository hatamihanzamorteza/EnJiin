using GameStudio.Application;
using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IGameAssetRepository"/>.
/// </summary>
public sealed class GameAssetRepository : IGameAssetRepository
{
    private readonly GameStudioDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="GameAssetRepository"/>
    /// class.
    /// </summary>
    /// <param name="context">The database context.</param>
    public GameAssetRepository(GameStudioDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public async Task AddAsync(GameAsset asset, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asset);

        await _context.Assets.AddAsync(asset, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<GameAsset?> GetByIdAsync(Guid assetId, CancellationToken cancellationToken)
    {
        return await _context.Assets
            .FirstOrDefaultAsync(asset => asset.Id == assetId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GameAsset>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        List<GameAsset> assets = await _context.Assets
            .Where(asset => asset.ProjectId == projectId)
            .OrderBy(asset => asset.Category)
            .ThenBy(asset => asset.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return assets;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GameAsset>> ListByProjectAsync(Guid projectId, AssetCategory category, CancellationToken cancellationToken)
    {
        List<GameAsset> assets = await _context.Assets
            .Where(asset => asset.ProjectId == projectId && asset.Category == category)
            .OrderBy(asset => asset.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return assets;
    }
}
