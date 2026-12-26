using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Platform = GameStudio.Domain.Platform;

namespace GameStudio.Application.Tests;

public sealed class ProjectManagementServiceTests
{
    private readonly FakeGameProjectRepository _projectRepository = new();
    private readonly FakeDocumentationRepository _documentationRepository = new();
    private readonly FakeDocumentationGenerator _generator = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeClock _clock = new(TestData.Now);
    private readonly FakeCurrentUserContext _currentUser = new(TestData.UserId, TestData.DisplayName);

    private ProjectManagementService CreateService()
    {
        return new ProjectManagementService(
            _projectRepository,
            _documentationRepository,
            _generator,
            _unitOfWork,
            _clock,
            _currentUser,
            NullLogger<ProjectManagementService>.Instance);
    }

    [Fact]
    public async Task CreateProject_WithValidCommand_PersistsProjectAndGeneratesStructure()
    {
        // Arrange
        ProjectManagementService service = CreateService();
        _generator.ProjectStructureFiles =
        [
            new GeneratedFile("README.md", DocumentationArea.Project),
            new GeneratedFile("ProjectDocumentation/game/overview.md", DocumentationArea.Game)
        ];
        CreateProjectCommand command = TestData.CreateProjectCommand();

        // Act
        Result<CreatedProjectResult> result = await service.CreateProjectAsync(command, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        GameProject persisted = Assert.Single(_projectRepository.Projects);
        Assert.Equal("My Game", persisted.Name);
        Assert.Equal("my-game", persisted.Slug.Value);
        Assert.Equal(TestData.DisplayName, persisted.CreatedBy);
        Assert.Equal(TestData.Now, persisted.CreatedUtc);
        Assert.Same(persisted, Assert.Single(_generator.ProjectStructureCalls));
        Assert.Equal(2, _documentationRepository.Entries.Count);
        Assert.All(_documentationRepository.Entries, entry => Assert.Equal(persisted.Id, entry.ProjectId));
        Assert.Contains(_documentationRepository.Entries, entry =>
            entry.RelativePath == "README.md" && entry.Area == DocumentationArea.Project);
        Assert.Contains(_documentationRepository.Entries, entry =>
            entry.RelativePath == "ProjectDocumentation/game/overview.md" && entry.Area == DocumentationArea.Game);
        Assert.Equal(2, _unitOfWork.SaveCount);

        ProjectDto dto = result.Value.Project;
        Assert.Equal(persisted.Id, dto.Id);
        Assert.Equal("My Game", dto.Name);
        Assert.Equal("my-game", dto.Slug);
        Assert.Equal(GameGenre.Rpg, dto.Genre);
        Assert.Equal(GameScale.Medium, dto.Scale);
        Assert.Equal(GameEngine.Unity, dto.Engine);
        Assert.Equal(CameraPerspective.ThirdPerson, dto.Perspective);
        Assert.Equal(MultiplayerMode.None, dto.Multiplayer);
        Assert.Equal(DevelopmentComplexity.Medium, dto.Complexity);
        Assert.Equal(VisualStyle.Stylized, dto.VisualStyle);
        Assert.Equal(TestData.DisplayName, dto.CreatedBy);
        Assert.False(dto.IsArchived);
        Assert.Equal(2, dto.TargetPlatforms.Count);
        Assert.Contains(Platform.Windows, dto.TargetPlatforms);
        Assert.Contains(Platform.Linux, dto.TargetPlatforms);
        Assert.Equal(2, result.Value.GeneratedFiles.Count);
        Assert.Contains(result.Value.GeneratedFiles, file => file.RelativePath == "README.md");
    }

    [Fact]
    public async Task CreateProject_WithTakenSlug_ReturnsSlugTakenError()
    {
        // Arrange
        ProjectManagementService service = CreateService();
        await _projectRepository.AddAsync(TestData.CreateProject(), CancellationToken.None);
        CreateProjectCommand command = TestData.CreateProjectCommand();

        // Act
        Result<CreatedProjectResult> result = await service.CreateProjectAsync(command, CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.SlugTaken");
        Assert.Single(_projectRepository.Projects);
        Assert.Empty(_generator.ProjectStructureCalls);
        Assert.Empty(_documentationRepository.Entries);
    }

    [Fact]
    public async Task CreateProject_WithEmptyName_ReturnsValidationError()
    {
        // Arrange
        ProjectManagementService service = CreateService();
        CreateProjectCommand command = TestData.CreateProjectCommand(name: " ")
            with
        { TargetPlatforms = Array.Empty<Platform>() };

        // Act
        Result<CreatedProjectResult> result = await service.CreateProjectAsync(command, CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, error => error.Code == "Project.NameRequired");
        Assert.Contains(result.Errors, error => error.Code == "Project.PlatformsRequired");
        Assert.Empty(_projectRepository.Projects);
        Assert.Empty(_generator.ProjectStructureCalls);
    }

    [Fact]
    public async Task CreateProject_WhenGeneratorThrows_ReturnsStructureGenerationFailedAndKeepsProject()
    {
        // Arrange
        ProjectManagementService service = CreateService();
        _generator.ProjectStructureException = new InvalidOperationException("Template pack missing.");
        CreateProjectCommand command = TestData.CreateProjectCommand();

        // Act
        Result<CreatedProjectResult> result = await service.CreateProjectAsync(command, CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.StructureGenerationFailed");
        GameProject persisted = Assert.Single(_projectRepository.Projects);
        Assert.Equal("my-game", persisted.Slug.Value);
        Assert.Empty(_documentationRepository.Entries);
    }

    [Fact]
    public async Task UpdateProject_MergesNullableFields()
    {
        // Arrange
        ProjectManagementService service = CreateService();
        Result<CreatedProjectResult> created =
            await service.CreateProjectAsync(TestData.CreateProjectCommand(), CancellationToken.None);
        Guid projectId = created.Value.Project.Id;
        _clock.UtcNow = TestData.Later;
        UpdateProjectCommand command = new(
            Name: null,
            Description: "An updated pitch.",
            TargetAudience: null,
            Genre: null,
            Scale: GameScale.Large,
            Engine: GameEngine.UnrealEngine,
            Perspective: null,
            Multiplayer: null,
            Complexity: null,
            VisualStyle: null,
            TargetPerformance: null,
            TargetPlatforms: [Platform.PlayStation]);

        // Act
        Result<ProjectDto> result = await service.UpdateProjectAsync(projectId, command, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        ProjectDto dto = result.Value;
        Assert.Equal("My Game", dto.Name);
        Assert.Equal("An updated pitch.", dto.Description);
        Assert.Equal("Teenagers and adults", dto.TargetAudience);
        Assert.Equal(GameGenre.Rpg, dto.Genre);
        Assert.Equal(GameScale.Large, dto.Scale);
        Assert.Equal(GameEngine.UnrealEngine, dto.Engine);
        Assert.Equal(CameraPerspective.ThirdPerson, dto.Perspective);
        Assert.Equal(MultiplayerMode.None, dto.Multiplayer);
        Assert.Equal(DevelopmentComplexity.Medium, dto.Complexity);
        Assert.Equal(VisualStyle.Stylized, dto.VisualStyle);
        Assert.Equal("1080p at 60 FPS", dto.TargetPerformance);
        Assert.Single(dto.TargetPlatforms);
        Assert.Contains(Platform.PlayStation, dto.TargetPlatforms);
        Assert.Equal(TestData.DisplayName, dto.ModifiedBy);
        Assert.Equal(TestData.Later, dto.ModifiedUtc);
        Assert.Equal(TestData.Now, dto.CreatedUtc);
    }

    [Fact]
    public async Task ArchiveProject_SoftDeletes()
    {
        // Arrange
        ProjectManagementService service = CreateService();
        Result<CreatedProjectResult> created =
            await service.CreateProjectAsync(TestData.CreateProjectCommand(), CancellationToken.None);
        Guid projectId = created.Value.Project.Id;
        _clock.UtcNow = TestData.Later;

        // Act
        Result result = await service.ArchiveProjectAsync(projectId, CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        GameProject persisted = Assert.Single(_projectRepository.Projects);
        Assert.True(persisted.IsDeleted);
        Assert.Equal(TestData.Later, persisted.DeletedUtc);
        Assert.Equal(TestData.DisplayName, persisted.ModifiedBy);
    }

    [Fact]
    public async Task ListProjects_ReturnsAll()
    {
        // Arrange
        ProjectManagementService service = CreateService();
        await service.CreateProjectAsync(TestData.CreateProjectCommand(), CancellationToken.None);
        await service.CreateProjectAsync(TestData.CreateProjectCommand("Second Game"), CancellationToken.None);

        // Act
        IReadOnlyList<ProjectDto> projects = await service.ListProjectsAsync(CancellationToken.None);

        // Assert
        Assert.Equal(2, projects.Count);
        Assert.Contains(projects, project => project.Name == "My Game");
        Assert.Contains(projects, project => project.Name == "Second Game");
    }
}
