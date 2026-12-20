using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.UI.Tests;

/// <summary>
/// In-memory implementation of <see cref="IAssetManagementService"/> that
/// records the creation command and can be configured to fail.
/// </summary>
internal sealed class FakeAssetManagementService : IAssetManagementService
{
    private readonly Error? _createError;

    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="FakeAssetManagementService"/> class.
    /// </summary>
    /// <param name="createError">The error creations fail with, or null for success.</param>
    public FakeAssetManagementService(Error? createError = null)
    {
        _createError = createError;
    }

    /// <summary>Gets the assets returned by queries; seeded by tests.</summary>
    public List<AssetDto> Assets { get; } = [];

    /// <summary>Gets the project identifier the last creation targeted, or null.</summary>
    public Guid? ReceivedCreateProjectId { get; private set; }

    /// <summary>Gets the asset command the service received last, or null.</summary>
    public CreateAssetCommand? ReceivedCreateCommand { get; private set; }

    /// <inheritdoc />
    public Task<Result<AssetDto>> CreateAssetAsync(Guid projectId, CreateAssetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        ReceivedCreateProjectId = projectId;
        ReceivedCreateCommand = command;

        if (_createError is not null)
        {
            return Task.FromResult(Result<AssetDto>.Failure(_createError));
        }

        AssetDto asset = new(
            Guid.NewGuid(),
            projectId,
            command.Category,
            command.Name,
            command.Description,
            command.Status,
            command.Requirements,
            command.Notes,
            command.References,
            TestDtos.Now,
            TestDtos.Now,
            IsArchived: false);
        Assets.Add(asset);

        return Task.FromResult(Result<AssetDto>.Success(asset));
    }

    /// <inheritdoc />
    public Task<Result<AssetDto>> UpdateAssetAsync(Guid assetId, UpdateAssetCommand command, CancellationToken cancellationToken)
    {
        AssetDto? asset = Assets.FirstOrDefault(candidate => candidate.Id == assetId);

        return Task.FromResult(asset is null
            ? Result<AssetDto>.Failure(new Error("Asset.NotFound", "The asset does not exist."))
            : Result<AssetDto>.Success(asset));
    }

    /// <inheritdoc />
    public Task<Result> ArchiveAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        AssetDto? asset = Assets.FirstOrDefault(candidate => candidate.Id == assetId);
        if (asset is null)
        {
            return Task.FromResult(Result.Failure(new Error("Asset.NotFound", "The asset does not exist.")));
        }

        Assets.Remove(asset);

        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<AssetDto>> ListAssetsAsync(Guid projectId, AssetCategory? category, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<AssetDto>>(
            [.. Assets
                .Where(asset => asset.ProjectId == projectId)
                .Where(asset => category is null || asset.Category == category)]);
    }

    /// <inheritdoc />
    public Task<AssetDto?> GetAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Assets.FirstOrDefault(candidate => candidate.Id == assetId));
    }
}
