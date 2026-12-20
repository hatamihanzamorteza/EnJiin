using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameStudio.Application.Tests;

public sealed class DocumentationServiceTests
{
    private const string WorkspaceRoot = "/generated-projects";

    private readonly FakeGameProjectRepository _projectRepository = new();
    private readonly FakeDocumentationRepository _documentationRepository = new();
    private readonly FakeDocumentationGenerator _generator = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeFileStorage _fileStorage = new();
    private readonly FakeProjectWorkspaceLocator _workspaceLocator = new(WorkspaceRoot);
    private readonly FakeClock _clock = new(TestData.Now);

    private DocumentationService CreateService()
    {
        return new DocumentationService(
            _projectRepository,
            _documentationRepository,
            _generator,
            _unitOfWork,
            _fileStorage,
            _workspaceLocator,
            _clock,
            NullLogger<DocumentationService>.Instance);
    }

    private async Task<GameProject> SeedProjectAsync()
    {
        GameProject project = TestData.CreateProject();
        await _projectRepository.AddAsync(project, CancellationToken.None);

        return project;
    }

    private async Task SeedEntryAsync(Guid projectId, DocumentationArea area, string relativePath)
    {
        await _documentationRepository.AddRangeAsync(
            [DocumentationEntry.Create(projectId, area, relativePath, TestData.Now)],
            CancellationToken.None);
    }

    [Fact]
    public async Task ReadFile_WithUnregisteredPath_ReturnsFileNotRegistered()
    {
        // Arrange
        DocumentationService service = CreateService();
        GameProject project = await SeedProjectAsync();
        await SeedEntryAsync(project.Id, DocumentationArea.Game, "ProjectDocumentation/game/overview.md");
        _fileStorage.SeedFile(
            _workspaceLocator.GetFullPath(project, "ProjectDocumentation/game/overview.md"),
            "# Overview");

        // Act
        Result<string> result = await service.ReadFileAsync(
            project.Id,
            "ProjectDocumentation/game/secret.md",
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Documentation.FileNotRegistered");
        Assert.Empty(_fileStorage.ReadPaths);
    }

    [Fact]
    public async Task ReadFile_WithRegisteredPath_ReturnsContent()
    {
        // Arrange
        DocumentationService service = CreateService();
        GameProject project = await SeedProjectAsync();
        await SeedEntryAsync(project.Id, DocumentationArea.Game, "ProjectDocumentation/game/overview.md");
        _fileStorage.SeedFile(
            _workspaceLocator.GetFullPath(project, "ProjectDocumentation/game/overview.md"),
            "# Game Overview\n\nA dark fantasy roleplaying game.");

        // Act
        Result<string> result = await service.ReadFileAsync(
            project.Id,
            "ProjectDocumentation/game/overview.md",
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("# Game Overview\n\nA dark fantasy roleplaying game.", result.Value);
        string readPath = Assert.Single(_fileStorage.ReadPaths);
        Assert.Equal(_workspaceLocator.GetFullPath(project, "ProjectDocumentation/game/overview.md"), readPath);
    }

    [Fact]
    public async Task ReadFile_WithUnknownProject_ReturnsProjectNotFound()
    {
        // Arrange
        DocumentationService service = CreateService();

        // Act
        Result<string> result = await service.ReadFileAsync(
            Guid.NewGuid(),
            "ProjectDocumentation/game/overview.md",
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.NotFound");
    }

    [Fact]
    public async Task ReadFile_WithMissingFileOnDisk_ReturnsFileReadFailed()
    {
        // Arrange
        DocumentationService service = CreateService();
        GameProject project = await SeedProjectAsync();
        await SeedEntryAsync(project.Id, DocumentationArea.Game, "ProjectDocumentation/game/overview.md");

        // Act
        Result<string> result = await service.ReadFileAsync(
            project.Id,
            "ProjectDocumentation/game/overview.md",
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Documentation.FileReadFailed");
    }

    [Fact]
    public async Task RegenerateProjectStructure_ReplacesOnlyStructuralEntries()
    {
        // Arrange
        DocumentationService service = CreateService();
        GameProject project = await SeedProjectAsync();
        await SeedEntryAsync(project.Id, DocumentationArea.Project, "README.md");
        await SeedEntryAsync(project.Id, DocumentationArea.Game, "ProjectDocumentation/game/overview.md");
        await SeedEntryAsync(project.Id, DocumentationArea.Characters, "ProjectDocumentation/characters/aria/identity.md");
        _generator.ProjectStructureFiles =
        [
            new GeneratedFile("README.md", DocumentationArea.Project),
            new GeneratedFile("ProjectDocumentation/programming/architecture.md", DocumentationArea.Programming)
        ];

        // Act
        Result<IReadOnlyList<GeneratedFileDto>> result = await service.RegenerateProjectStructureAsync(
            project.Id,
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);
        Assert.Same(project, Assert.Single(_generator.ProjectStructureCalls));
        Assert.Equal(3, _documentationRepository.Entries.Count);
        Assert.Contains(_documentationRepository.Entries, entry =>
            entry.RelativePath == "README.md" && entry.Area == DocumentationArea.Project);
        Assert.Contains(_documentationRepository.Entries, entry =>
            entry.RelativePath == "ProjectDocumentation/programming/architecture.md"
            && entry.Area == DocumentationArea.Programming);
        Assert.Contains(_documentationRepository.Entries, entry =>
            entry.RelativePath == "ProjectDocumentation/characters/aria/identity.md"
            && entry.Area == DocumentationArea.Characters);
        Assert.DoesNotContain(_documentationRepository.Entries, entry =>
            entry.RelativePath == "ProjectDocumentation/game/overview.md");
    }

    [Fact]
    public async Task RegenerateProjectStructure_WhenGeneratorThrows_ReturnsStructureGenerationFailed()
    {
        // Arrange
        DocumentationService service = CreateService();
        GameProject project = await SeedProjectAsync();
        await SeedEntryAsync(project.Id, DocumentationArea.Game, "ProjectDocumentation/game/overview.md");
        _generator.ProjectStructureException = new InvalidOperationException("Template pack missing.");

        // Act
        Result<IReadOnlyList<GeneratedFileDto>> result = await service.RegenerateProjectStructureAsync(
            project.Id,
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.StructureGenerationFailed");
        DocumentationEntry survivingEntry = Assert.Single(_documentationRepository.Entries);
        Assert.Equal("ProjectDocumentation/game/overview.md", survivingEntry.RelativePath);
    }

    [Fact]
    public async Task RegenerateProjectStructure_WithUnknownProject_ReturnsProjectNotFound()
    {
        // Arrange
        DocumentationService service = CreateService();

        // Act
        Result<IReadOnlyList<GeneratedFileDto>> result = await service.RegenerateProjectStructureAsync(
            Guid.NewGuid(),
            CancellationToken.None);

        // Assert
        ResultAssert.FailedWithError(result, "Project.NotFound");
        Assert.Empty(_generator.ProjectStructureCalls);
    }

    [Fact]
    public async Task ListFiles_ReturnsRegisteredEntries()
    {
        // Arrange
        DocumentationService service = CreateService();
        GameProject project = await SeedProjectAsync();
        await SeedEntryAsync(project.Id, DocumentationArea.Project, "README.md");
        await SeedEntryAsync(project.Id, DocumentationArea.Characters, "ProjectDocumentation/characters/aria/identity.md");

        // Act
        IReadOnlyList<DocumentationEntryDto> files = await service.ListFilesAsync(project.Id, CancellationToken.None);

        // Assert
        Assert.Equal(2, files.Count);
        Assert.Contains(files, file => file.RelativePath == "README.md" && file.Area == DocumentationArea.Project);
        Assert.All(files, file => Assert.Equal(project.Id, file.ProjectId));
    }
}
