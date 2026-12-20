using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameStudio.Application.Tests;

public sealed class CharacterManagementServiceTests
{
    private readonly FakeCharacterRepository _characterRepository = new();
    private readonly FakeCharacterRelationshipRepository _relationshipRepository = new();
    private readonly FakeGameProjectRepository _projectRepository = new();
    private readonly FakeDocumentationRepository _documentationRepository = new();
    private readonly FakeDocumentationGenerator _generator = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new(TestData.Now);
    private readonly FakeCurrentUserContext _currentUser = new(TestData.UserId, TestData.DisplayName);

    private CharacterManagementService CreateService()
    {
        return new CharacterManagementService(
            _characterRepository,
            _relationshipRepository,
            _projectRepository,
            _documentationRepository,
            _generator,
            _unitOfWork,
            _clock,
            _currentUser,
            NullLogger<CharacterManagementService>.Instance);
    }

    private async Task<GameProject> SeedProjectAsync()
    {
        GameProject project = TestData.CreateProject();
        await _projectRepository.AddAsync(project, CancellationToken.None);

        return project;
    }

    [Fact]
    public async Task CreateCharacter_GeneratesCharacterFiles()
    {
        // Arrange
        CharacterManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.CharacterFiles =
        [
            new GeneratedFile("ProjectDocumentation/characters/aria/identity.md", DocumentationArea.Characters),
            new GeneratedFile("ProjectDocumentation/characters/aria/history.md", DocumentationArea.Characters)
        ];

        // Act
        Result<CharacterDto> result = await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand(),
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        CharacterDto dto = result.Value;
        Assert.Equal(project.Id, dto.ProjectId);
        Assert.Equal("Aria", dto.Name);
        Assert.Equal("aria", dto.Slug);
        Assert.True(dto.IsPlayableCharacter);
        Assert.Equal(24, dto.Age);
        Assert.Equal(CharacterRole.Protagonist, dto.Role);
        Assert.Equal("A hardened ranger.", dto.Summary);
        Assert.False(dto.IsArchived);
        Character persisted = Assert.Single(_characterRepository.Characters);
        Assert.Equal(TestData.DisplayName, persisted.CreatedBy);
        Assert.Equal(TestData.Now, persisted.CreatedUtc);
        Assert.Single(_generator.CharacterFileCalls);
        Assert.Same(project, _generator.CharacterFileCalls[0].Project);
        Assert.Same(persisted, _generator.CharacterFileCalls[0].Character);
        Assert.Equal(2, _documentationRepository.Entries.Count);
        Assert.All(_documentationRepository.Entries, entry => Assert.Equal(project.Id, entry.ProjectId));
        Assert.Contains(_documentationRepository.Entries, entry =>
            entry.RelativePath == "ProjectDocumentation/characters/aria/identity.md"
            && entry.Area == DocumentationArea.Characters);
        Assert.Equal(2, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task CreateCharacter_WithDuplicateSlugInProject_ReturnsSlugTaken()
    {
        // Arrange
        CharacterManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        await service.CreateCharacterAsync(project.Id, TestData.CreateCharacterCommand(), CancellationToken.None);
        _generator.CharacterFileCalls.Clear();

        // Act
        Result<CharacterDto> result = await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand(),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Character.SlugTaken");
        Assert.Single(_characterRepository.Characters);
        Assert.Empty(_generator.CharacterFileCalls);
    }

    [Fact]
    public async Task CreateCharacter_WithUnknownProject_ReturnsProjectNotFound()
    {
        // Arrange
        CharacterManagementService service = CreateService();

        // Act
        Result<CharacterDto> result = await service.CreateCharacterAsync(
            Guid.NewGuid(),
            TestData.CreateCharacterCommand(),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.NotFound");
        Assert.Empty(_characterRepository.Characters);
    }

    [Fact]
    public async Task DefineRelationship_WithReverseDirectionExisting_Succeeds()
    {
        // Arrange
        CharacterManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.CharacterFiles = [];
        _generator.RelationshipFiles =
            [new GeneratedFile("ProjectDocumentation/relationships/a_to_b.md", DocumentationArea.Relationships)];
        CharacterDto source = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand("Aria"),
            CancellationToken.None)).Value;
        CharacterDto target = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand("Bram"),
            CancellationToken.None)).Value;
        await service.DefineRelationshipAsync(
            project.Id,
            TestData.CreateRelationshipCommand(source.Id, target.Id),
            CancellationToken.None);

        // Act
        Result<RelationshipDto> result = await service.DefineRelationshipAsync(
            project.Id,
            TestData.CreateRelationshipCommand(target.Id, source.Id),
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(target.Id, result.Value.SourceCharacterId);
        Assert.Equal(source.Id, result.Value.TargetCharacterId);
        Assert.Equal(2, _relationshipRepository.Relationships.Count);
        Assert.Equal(2, _generator.RelationshipFileCalls.Count);
        Assert.Equal(2, _documentationRepository.Entries.Count);
    }

    [Fact]
    public async Task DefineRelationship_WithSelfReference_ReturnsError()
    {
        // Arrange
        CharacterManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        CharacterDto character = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand(),
            CancellationToken.None)).Value;

        // Act
        Result<RelationshipDto> result = await service.DefineRelationshipAsync(
            project.Id,
            TestData.CreateRelationshipCommand(character.Id, character.Id),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Relationship.SelfReference");
        Assert.Empty(_relationshipRepository.Relationships);
        Assert.Empty(_generator.RelationshipFileCalls);
    }

    [Fact]
    public async Task DefineRelationship_WithDuplicateDirection_ReturnsAlreadyDefined()
    {
        // Arrange
        CharacterManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.CharacterFiles = [];
        _generator.RelationshipFiles = [];
        CharacterDto source = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand("Aria"),
            CancellationToken.None)).Value;
        CharacterDto target = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand("Bram"),
            CancellationToken.None)).Value;
        Result<RelationshipDto> first = await service.DefineRelationshipAsync(
            project.Id,
            TestData.CreateRelationshipCommand(source.Id, target.Id),
            CancellationToken.None);
        Assert.True(first.IsSuccess);

        // Act
        Result<RelationshipDto> second = await service.DefineRelationshipAsync(
            project.Id,
            TestData.CreateRelationshipCommand(source.Id, target.Id),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(second, "Relationship.AlreadyDefined");
        Assert.Single(_relationshipRepository.Relationships);
        Assert.Single(_generator.RelationshipFileCalls);
    }

    [Fact]
    public async Task DefineRelationship_WithCharacterFromAnotherProject_ReturnsCharacterNotFound()
    {
        // Arrange
        CharacterManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        GameProject otherProject = TestData.CreateProject("Other Game");
        await _projectRepository.AddAsync(otherProject, CancellationToken.None);
        _generator.CharacterFiles = [];
        CharacterDto foreign = (await service.CreateCharacterAsync(
            otherProject.Id,
            TestData.CreateCharacterCommand("Zed"),
            CancellationToken.None)).Value;
        CharacterDto local = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand("Aria"),
            CancellationToken.None)).Value;

        // Act
        Result<RelationshipDto> result = await service.DefineRelationshipAsync(
            project.Id,
            TestData.CreateRelationshipCommand(local.Id, foreign.Id),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Character.NotFound");
        Assert.Empty(_relationshipRepository.Relationships);
    }

    [Fact]
    public async Task UpdateRelationship_UpdatesPerspective()
    {
        // Arrange
        CharacterManagementService service = CreateService();
        GameProject project = await SeedProjectAsync();
        _generator.CharacterFiles = [];
        _generator.RelationshipFiles = [];
        CharacterDto source = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand("Aria"),
            CancellationToken.None)).Value;
        CharacterDto target = (await service.CreateCharacterAsync(
            project.Id,
            TestData.CreateCharacterCommand("Bram"),
            CancellationToken.None)).Value;
        RelationshipDto created = (await service.DefineRelationshipAsync(
            project.Id,
            TestData.CreateRelationshipCommand(source.Id, target.Id),
            CancellationToken.None)).Value;
        _clock.UtcNow = TestData.Later;
        UpdateRelationshipCommand command = new(
            RelationshipType.Rival,
            RelationshipSentiment.Negative,
            "Aria resents Bram.");

        // Act
        Result<RelationshipDto> result = await service.UpdateRelationshipAsync(
            created.Id,
            command,
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(RelationshipType.Rival, result.Value.Type);
        Assert.Equal(RelationshipSentiment.Negative, result.Value.Sentiment);
        Assert.Equal("Aria resents Bram.", result.Value.SourcePerspective);
        Assert.Equal(TestData.Later, result.Value.ModifiedUtc);
        CharacterRelationship persisted = Assert.Single(_relationshipRepository.Relationships);
        Assert.Equal(RelationshipType.Rival, persisted.Type);
        Assert.Equal("Aria resents Bram.", persisted.SourcePerspective);
    }
}
