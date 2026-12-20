using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameStudio.Application.Tests;

public sealed class AssetManagementServiceTests
{
    private readonly FakeGameAssetRepository _assetRepository = new();
    private readonly FakeGameProjectRepository _projectRepository = new();
    private readonly FakeDocumentationRepository _documentationRepository = new();
    private readonly FakeDocumentationGenerator _generator = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new(TestData.Now);
    private readonly FakeCurrentUserContext _currentUser = new(TestData.UserId, TestData.DisplayName);

    private AssetManagementService CreateService()
    {
        return new AssetManagementService(
            _assetRepository,
            _projectRepository,
            _documentationRepository,
            _generator,
            _unitOfWork,
            _clock,
            _currentUser,
            NullLogger<AssetManagementService>.Instance);
    }

    private async Task<GameProject> SeedProjectAsync()
    {
        GameProject project = TestData.CreateProject();
        await _projectRepository.AddAsync(project, CancellationToken.None);

        return project;
    }

    [Fact]
    public async Task CreateAsset_WithValidCommand_PersistsAssetAndGeneratesFile()
    {
        // Arrange
        AssetManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.AssetFiles = [new GeneratedFile("Assets/Weapons/sword.md", DocumentationArea.Assets)];

        // Act
        Result<AssetDto> result = await service.CreateAssetAsync(
            project.Id,
            TestData.CreateAssetCommand(),
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        AssetDto dto = result.Value;
        Assert.Equal(project.Id, dto.ProjectId);
        Assert.Equal(AssetCategory.Weapons, dto.Category);
        Assert.Equal("Hero Sword", dto.Name);
        Assert.Equal(AssetStatus.Proposed, dto.Status);
        Assert.False(dto.IsArchived);
        Assert.Single(dto.References);
        GameAsset persisted = Assert.Single(_assetRepository.Assets);
        Assert.Equal(TestData.DisplayName, persisted.CreatedBy);
        Assert.Equal(TestData.Now, persisted.CreatedUtc);
        Assert.Single(_generator.AssetFileCalls);
        Assert.Same(project, _generator.AssetFileCalls[0].Project);
        Assert.Same(persisted, _generator.AssetFileCalls[0].Asset);
        DocumentationEntry entry = Assert.Single(_documentationRepository.Entries);
        Assert.Equal(project.Id, entry.ProjectId);
        Assert.Equal("Assets/Weapons/sword.md", entry.RelativePath);
        Assert.Equal(2, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task CreateAsset_WithEmptyName_ReturnsValidationError()
    {
        // Arrange
        AssetManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        CreateAssetCommand command = TestData.CreateAssetCommand(name: " ");

        // Act
        Result<AssetDto> result = await service.CreateAssetAsync(project.Id, command, CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Asset.NameRequired");
        Assert.Empty(_assetRepository.Assets);
        Assert.Empty(_generator.AssetFileCalls);
    }

    [Fact]
    public async Task CreateAsset_WithTooManyReferences_ReturnsValidationError()
    {
        // Arrange
        AssetManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        CreateAssetCommand command = TestData.CreateAssetCommand() with
        {
            References = [.. Enumerable.Repeat("https://example.com/ref", 21)]
        };

        // Act
        Result<AssetDto> result = await service.CreateAssetAsync(project.Id, command, CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Asset.ReferencesInvalid");
        Assert.Empty(_assetRepository.Assets);
    }

    [Fact]
    public async Task CreateAsset_WithReferenceExceedingLength_ReturnsValidationError()
    {
        // Arrange
        AssetManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        CreateAssetCommand command = TestData.CreateAssetCommand() with
        {
            References = [new string('x', 501)]
        };

        // Act
        Result<AssetDto> result = await service.CreateAssetAsync(project.Id, command, CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Asset.ReferencesInvalid");
        Assert.Empty(_assetRepository.Assets);
    }

    [Fact]
    public async Task CreateAsset_WithUnknownProject_ReturnsProjectNotFound()
    {
        // Arrange
        AssetManagementService service = CreateService();

        // Act
        Result<AssetDto> result = await service.CreateAssetAsync(
            Guid.NewGuid(),
            TestData.CreateAssetCommand(),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.NotFound");
        Assert.Empty(_assetRepository.Assets);
    }

    [Fact]
    public async Task UpdateAsset_MergesNullableFields()
    {
        // Arrange
        AssetManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.AssetFiles = [];
        AssetDto created = (await service.CreateAssetAsync(
            project.Id,
            TestData.CreateAssetCommand(),
            CancellationToken.None)).Value;
        _clock.UtcNow = TestData.Later;
        UpdateAssetCommand command = new(
            Name: null,
            Description: "An ancient glowing longsword.",
            Status: AssetStatus.Concept,
            Requirements: null,
            Notes: null,
            References: null);

        // Act
        Result<AssetDto> result = await service.UpdateAssetAsync(created.Id, command, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("Hero Sword", result.Value.Name);
        Assert.Equal("An ancient glowing longsword.", result.Value.Description);
        Assert.Equal(AssetStatus.Concept, result.Value.Status);
        Assert.Equal("PBR textures, 4k.", result.Value.Requirements);
        Assert.Equal("Reference the concept art.", result.Value.Notes);
        Assert.Single(result.Value.References);
        Assert.Equal(TestData.Later, result.Value.ModifiedUtc);
    }

    [Fact]
    public async Task ArchiveAsset_SoftDeletes()
    {
        // Arrange
        AssetManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.AssetFiles = [];
        AssetDto created = (await service.CreateAssetAsync(
            project.Id,
            TestData.CreateAssetCommand(),
            CancellationToken.None)).Value;
        _clock.UtcNow = TestData.Later;

        // Act
        Result result = await service.ArchiveAssetAsync(created.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        GameAsset persisted = Assert.Single(_assetRepository.Assets);
        Assert.True(persisted.IsDeleted);
        Assert.Equal(TestData.Later, persisted.DeletedUtc);
    }

    [Fact]
    public async Task ListAssets_WithCategoryFilter_ReturnsOnlyMatchingAssets()
    {
        // Arrange
        AssetManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.AssetFiles = [];
        await service.CreateAssetAsync(
            project.Id,
            TestData.CreateAssetCommand("Hero Sword"),
            CancellationToken.None);
        await service.CreateAssetAsync(
            project.Id,
            TestData.CreateAssetCommand() with { Category = AssetCategory.Characters, Name = "Hero Portrait" },
            CancellationToken.None);

        // Act
        IReadOnlyList<AssetDto> weapons = await service.ListAssetsAsync(
            project.Id,
            AssetCategory.Weapons,
            CancellationToken.None);
        IReadOnlyList<AssetDto> all = await service.ListAssetsAsync(
            project.Id,
            category: null,
            cancellationToken: CancellationToken.None);

        // Assert
        AssetDto weapon = Assert.Single(weapons);
        Assert.Equal("Hero Sword", weapon.Name);
        Assert.Equal(2, all.Count);
    }
}
