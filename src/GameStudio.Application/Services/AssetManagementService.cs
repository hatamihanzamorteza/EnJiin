using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GameStudio.Application;

/// <summary>
/// The implementation of <see cref="IAssetManagementService"/>: manages the
/// production assets of a project, generating the corresponding
/// documentation files.
/// </summary>
public sealed class AssetManagementService : IAssetManagementService
{
    private const int NameMaxLength = 100;
    private const int DescriptionMaxLength = 4000;
    private const int RequirementsMaxLength = 2000;
    private const int NotesMaxLength = 2000;
    private const int ReferenceCountMax = 20;
    private const int ReferenceLengthMax = 500;

    private readonly IGameAssetRepository _assetRepository;
    private readonly IGameProjectRepository _projectRepository;
    private readonly IDocumentationRepository _documentationRepository;
    private readonly IDocumentationGenerator _documentationGenerator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly ICurrentUserContext _currentUser;
    private readonly ILogger<AssetManagementService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetManagementService"/>
    /// class.
    /// </summary>
    /// <param name="assetRepository">The asset repository.</param>
    /// <param name="projectRepository">The project repository.</param>
    /// <param name="documentationRepository">The documentation registry repository.</param>
    /// <param name="documentationGenerator">The documentation generator.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="clock">The clock abstraction.</param>
    /// <param name="currentUser">The acting user context.</param>
    /// <param name="logger">The service logger.</param>
    public AssetManagementService(
        IGameAssetRepository assetRepository,
        IGameProjectRepository projectRepository,
        IDocumentationRepository documentationRepository,
        IDocumentationGenerator documentationGenerator,
        IUnitOfWork unitOfWork,
        IClock clock,
        ICurrentUserContext currentUser,
        ILogger<AssetManagementService> logger)
    {
        _assetRepository = assetRepository ?? throw new ArgumentNullException(nameof(assetRepository));
        _projectRepository = projectRepository ?? throw new ArgumentNullException(nameof(projectRepository));
        _documentationRepository = documentationRepository ?? throw new ArgumentNullException(nameof(documentationRepository));
        _documentationGenerator = documentationGenerator ?? throw new ArgumentNullException(nameof(documentationGenerator));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<Result<AssetDto>> CreateAssetAsync(
        Guid projectId,
        CreateAssetCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        List<Error> validationErrors = Validate(command);
        if (validationErrors.Count > 0)
        {
            return Result<AssetDto>.Failure([.. validationErrors]);
        }

        GameProject? project = await _projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
        {
            return Result<AssetDto>.Failure(ErrorCatalog.ProjectNotFound);
        }

        GameAsset asset = GameAsset.Create(
            projectId,
            command.Category,
            command.Name,
            command.Description,
            command.Status,
            command.Requirements,
            command.Notes,
            command.References,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _assetRepository.AddAsync(asset, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // The asset is persisted at this point. A failing documentation
        // generation therefore leaves the asset created and reports the
        // failure back instead of rolling anything back.
        IReadOnlyList<GeneratedFile> files;
        try
        {
            files = await _documentationGenerator.GenerateAssetFileAsync(project, asset, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Generating the documentation for asset {AssetId} failed; the asset itself stays created.",
                asset.Id);

            return Result<AssetDto>.Failure(
                ErrorCatalog.AssetDocumentationFailed.WithDescription(ex.Message));
        }

        await RegisterDocumentationAsync(projectId, files, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AssetDto>.Success(asset.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result<AssetDto>> UpdateAssetAsync(
        Guid assetId,
        UpdateAssetCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        GameAsset? asset = await _assetRepository.GetByIdAsync(assetId, cancellationToken);
        if (asset is null)
        {
            return Result<AssetDto>.Failure(ErrorCatalog.AssetNotFound);
        }

        asset.Update(
            command.Name ?? asset.Name,
            command.Description ?? asset.Description,
            command.Status ?? asset.Status,
            command.Requirements ?? asset.Requirements,
            command.Notes ?? asset.Notes,
            command.References ?? asset.References,
            _currentUser.DisplayName,
            _clock.UtcNow);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AssetDto>.Success(asset.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result> ArchiveAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        GameAsset? asset = await _assetRepository.GetByIdAsync(assetId, cancellationToken);
        if (asset is null)
        {
            return Result.Failure(ErrorCatalog.AssetNotFound);
        }

        asset.Archive(_currentUser.DisplayName, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AssetDto>> ListAssetsAsync(
        Guid projectId,
        AssetCategory? category,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<GameAsset> assets = category is null
            ? await _assetRepository.ListByProjectAsync(projectId, cancellationToken)
            : await _assetRepository.ListByProjectAsync(projectId, category.Value, cancellationToken);

        return [.. assets.Select(asset => asset.ToDto())];
    }

    /// <inheritdoc />
    public async Task<AssetDto?> GetAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        GameAsset? asset = await _assetRepository.GetByIdAsync(assetId, cancellationToken);

        return asset?.ToDto();
    }

    private static List<Error> Validate(CreateAssetCommand command)
    {
        List<Error> errors = [];

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            errors.Add(ErrorCatalog.AssetNameRequired);
        }
        else if (command.Name.Length > NameMaxLength)
        {
            errors.Add(ErrorCatalog.AssetNameTooLong);
        }

        if (command.Description is { Length: > DescriptionMaxLength })
        {
            errors.Add(ErrorCatalog.AssetDescriptionTooLong);
        }

        if (command.Requirements is { Length: > RequirementsMaxLength })
        {
            errors.Add(ErrorCatalog.AssetRequirementsTooLong);
        }

        if (command.Notes is { Length: > NotesMaxLength })
        {
            errors.Add(ErrorCatalog.AssetNotesTooLong);
        }

        if (command.References is { Count: > ReferenceCountMax })
        {
            errors.Add(ErrorCatalog.AssetReferencesInvalid);
        }
        else if (command.References is not null)
        {
            foreach (string reference in command.References)
            {
                if (string.IsNullOrWhiteSpace(reference) || reference.Length > ReferenceLengthMax)
                {
                    errors.Add(ErrorCatalog.AssetReferencesInvalid);
                    break;
                }
            }
        }

        return errors;
    }

    private async Task RegisterDocumentationAsync(
        Guid projectId,
        IReadOnlyList<GeneratedFile> files,
        CancellationToken cancellationToken)
    {
        if (files.Count == 0)
        {
            return;
        }

        List<DocumentationEntry> entries =
        [
            .. files.Select(file => DocumentationEntry.Create(
                projectId,
                file.Area,
                file.RelativePath,
                _clock.UtcNow))
        ];

        await _documentationRepository.AddRangeAsync(entries, cancellationToken);
    }
}
