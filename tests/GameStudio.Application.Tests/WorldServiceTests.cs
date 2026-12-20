using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameStudio.Application.Tests;

public sealed class WorldServiceTests
{
    private readonly FakeWorldEntryRepository _worldEntryRepository = new();
    private readonly FakeGameProjectRepository _projectRepository = new();
    private readonly FakeDocumentationRepository _documentationRepository = new();
    private readonly FakeDocumentationGenerator _generator = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new(TestData.Now);
    private readonly FakeCurrentUserContext _currentUser = new(TestData.UserId, TestData.DisplayName);

    private WorldService CreateService()
    {
        return new WorldService(
            _worldEntryRepository,
            _projectRepository,
            _documentationRepository,
            _generator,
            _unitOfWork,
            _clock,
            _currentUser,
            NullLogger<WorldService>.Instance);
    }

    private async Task<GameProject> SeedProjectAsync()
    {
        GameProject project = TestData.CreateProject();
        await _projectRepository.AddAsync(project, CancellationToken.None);

        return project;
    }

    [Fact]
    public async Task CreateWorldEntry_WithValidCommand_PersistsEntryAndGeneratesFile()
    {
        // Arrange
        WorldService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.WorldEntryFiles =
            [new GeneratedFile("ProjectDocumentation/locations/ironkeep.md", DocumentationArea.Locations)];

        // Act
        Result<WorldEntryDto> result = await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(),
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        WorldEntryDto dto = result.Value;
        Assert.Equal(project.Id, dto.ProjectId);
        Assert.Equal(WorldEntryKind.Location, dto.Kind);
        Assert.Equal("Ironkeep", dto.Name);
        Assert.Equal("ironkeep", dto.Slug);
        Assert.Equal("A fortress carved into the mountain.", dto.Summary);
        Assert.False(dto.IsArchived);
        WorldEntry persisted = Assert.Single(_worldEntryRepository.Entries);
        Assert.Equal(TestData.DisplayName, persisted.CreatedBy);
        Assert.Equal(TestData.Now, persisted.CreatedUtc);
        Assert.Single(_generator.WorldEntryFileCalls);
        Assert.Same(project, _generator.WorldEntryFileCalls[0].Project);
        Assert.Same(persisted, _generator.WorldEntryFileCalls[0].Entry);
        DocumentationEntry entry = Assert.Single(_documentationRepository.Entries);
        Assert.Equal(project.Id, entry.ProjectId);
        Assert.Equal("ProjectDocumentation/locations/ironkeep.md", entry.RelativePath);
        Assert.Equal(DocumentationArea.Locations, entry.Area);
        Assert.Equal(2, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task CreateWorldEntry_WithDuplicateSlugInProject_ReturnsSlugTaken()
    {
        // Arrange
        WorldService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.WorldEntryFiles = [];
        Result<WorldEntryDto> first = await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(),
            CancellationToken.None);
        Assert.True(first.IsSuccess);
        _generator.WorldEntryFileCalls.Clear();

        // Act
        Result<WorldEntryDto> second = await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(second, "World.SlugTaken");
        Assert.Single(_worldEntryRepository.Entries);
        Assert.Empty(_generator.WorldEntryFileCalls);
    }

    [Fact]
    public async Task CreateWorldEntry_WithSameSlugInDifferentKind_Succeeds()
    {
        // Arrange
        WorldService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.WorldEntryFiles = [];
        Result<WorldEntryDto> location = await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(WorldEntryKind.Location, "Ironkeep"),
            CancellationToken.None);
        Assert.True(location.IsSuccess);

        // Act
        Result<WorldEntryDto> faction = await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(WorldEntryKind.Faction, "Ironkeep"),
            CancellationToken.None);

        // Assert
        Assert.True(faction.IsSuccess);
        Assert.Equal("ironkeep", faction.Value.Slug);
        Assert.Equal(2, _worldEntryRepository.Entries.Count);
    }

    [Fact]
    public async Task CreateWorldEntry_WithEmptyName_ReturnsValidationError()
    {
        // Arrange
        WorldService service = CreateService();
        GameProject project = await SeedProjectAsync();
        CreateWorldEntryCommand command = TestData.CreateWorldEntryCommand(name: " ");

        // Act
        Result<WorldEntryDto> result = await service.CreateWorldEntryAsync(project.Id, command, CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "World.NameRequired");
        Assert.Empty(_worldEntryRepository.Entries);
        Assert.Empty(_generator.WorldEntryFileCalls);
    }

    [Fact]
    public async Task CreateWorldEntry_WithUnknownProject_ReturnsProjectNotFound()
    {
        // Arrange
        WorldService service = CreateService();

        // Act
        Result<WorldEntryDto> result = await service.CreateWorldEntryAsync(
            Guid.NewGuid(),
            TestData.CreateWorldEntryCommand(),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.NotFound");
        Assert.Empty(_worldEntryRepository.Entries);
    }

    [Fact]
    public async Task UpdateWorldEntry_MergesNullableFields()
    {
        // Arrange
        WorldService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.WorldEntryFiles = [];
        WorldEntryDto created = (await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(),
            CancellationToken.None)).Value;
        _clock.UtcNow = TestData.Later;
        UpdateWorldEntryCommand command = new(Name: "Ironkeep Fortress", Summary: null);

        // Act
        Result<WorldEntryDto> result = await service.UpdateWorldEntryAsync(
            created.Id,
            command,
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("Ironkeep Fortress", result.Value.Name);
        Assert.Equal("A fortress carved into the mountain.", result.Value.Summary);
        Assert.Equal(TestData.Later, result.Value.ModifiedUtc);
    }

    [Fact]
    public async Task ArchiveWorldEntry_SoftDeletes()
    {
        // Arrange
        WorldService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.WorldEntryFiles = [];
        WorldEntryDto created = (await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(),
            CancellationToken.None)).Value;
        _clock.UtcNow = TestData.Later;

        // Act
        Result result = await service.ArchiveWorldEntryAsync(created.Id, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        WorldEntry persisted = Assert.Single(_worldEntryRepository.Entries);
        Assert.True(persisted.IsDeleted);
        Assert.Equal(TestData.Later, persisted.DeletedUtc);
    }

    [Fact]
    public async Task ListWorldEntries_WithKindFilter_ReturnsOnlyMatchingKind()
    {
        // Arrange
        WorldService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.WorldEntryFiles = [];
        await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(WorldEntryKind.Location, "Ironkeep"),
            CancellationToken.None);
        await service.CreateWorldEntryAsync(
            project.Id,
            TestData.CreateWorldEntryCommand(WorldEntryKind.Faction, "The Guild"),
            CancellationToken.None);

        // Act
        IReadOnlyList<WorldEntryDto> locations = await service.ListWorldEntriesAsync(
            project.Id,
            WorldEntryKind.Location,
            CancellationToken.None);
        IReadOnlyList<WorldEntryDto> all = await service.ListWorldEntriesAsync(
            project.Id,
            kind: null,
            cancellationToken: CancellationToken.None);

        // Assert
        WorldEntryDto location = Assert.Single(locations);
        Assert.Equal("Ironkeep", location.Name);
        Assert.Equal(2, all.Count);
    }
}
