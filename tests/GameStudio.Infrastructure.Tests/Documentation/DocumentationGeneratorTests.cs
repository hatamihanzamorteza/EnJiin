using System.Text.Json;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Tests of the documentation generator against the real file system in
/// temporary directories.
/// </summary>
public sealed class DocumentationGeneratorTests : IDisposable
{
    private static readonly string[] DocumentationFolders =
    [
        "game", "characters", "relationships", "locations", "factions",
        "items", "quests", "mechanics", "programming", "art", "animation",
        "audio", "production",
    ];

    private static readonly string[] AssetFolders =
    [
        "Characters", "Environments", "Weapons", "Vehicles", "Creatures", "UI",
    ];

    private readonly TempDirectory _workspace = new();
    private readonly TemplateFixture _templates = new();

    private string ProjectRoot => Path.Combine(_workspace.FullPath, "my-game");

    private string DocumentationRoot => Path.Combine(ProjectRoot, "ProjectDocumentation");

    [Fact]
    public async Task GenerateProjectStructure_CreatesFullWorkspaceTree()
    {
        DocumentationGenerator generator = CreateGenerator();
        GameProject project = TestData.CreateProject();

        IReadOnlyList<GeneratedFile> files =
            await generator.GenerateProjectStructureAsync(project, CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(ProjectRoot, "README.md")));
        Assert.True(File.Exists(Path.Combine(ProjectRoot, "project.json")));

        await using FileStream stream = File.OpenRead(Path.Combine(ProjectRoot, "project.json"));
        using JsonDocument manifest = await JsonDocument.ParseAsync(stream);

        Assert.Equal("My Game", manifest.RootElement.GetProperty("name").GetString());
        Assert.Equal("my-game", manifest.RootElement.GetProperty("slug").GetString());
        Assert.Equal(1, manifest.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Rpg", manifest.RootElement.GetProperty("genre").GetString());
        Assert.Equal("Aaa", manifest.RootElement.GetProperty("scale").GetString());

        foreach (string folder in DocumentationFolders)
        {
            Assert.True(
                Directory.Exists(Path.Combine(DocumentationRoot, folder)),
                $"The documentation folder '{folder}' was not created.");
            Assert.True(
                File.Exists(Path.Combine(DocumentationRoot, folder, "README.md")),
                $"The folder README of '{folder}' was not created.");
        }

        foreach (string folder in AssetFolders)
        {
            Assert.True(
                Directory.Exists(Path.Combine(ProjectRoot, "Assets", folder)),
                $"The asset folder '{folder}' was not created.");
            Assert.True(
                File.Exists(Path.Combine(ProjectRoot, "Assets", folder, "README.md")),
                $"The folder README of asset folder '{folder}' was not created.");
        }

        string architecture = await File.ReadAllTextAsync(
            Path.Combine(DocumentationRoot, "game", "architecture.md"));
        Assert.Contains("My Game", architecture);
        Assert.DoesNotContain("{{", architecture);

        Assert.True(File.Exists(Path.Combine(DocumentationRoot, "game", "gameplay_rules.md")));
        Assert.True(File.Exists(Path.Combine(DocumentationRoot, "game", "art_direction.md")));
        Assert.True(File.Exists(Path.Combine(DocumentationRoot, "game", "character_template.md")));

        string readme = await File.ReadAllTextAsync(Path.Combine(ProjectRoot, "README.md"));
        Assert.Contains("Fantasy RPG AAA", readme);
        Assert.DoesNotContain("{{", readme);

        string folderReadme = await File.ReadAllTextAsync(
            Path.Combine(DocumentationRoot, "game", "README.md"));
        Assert.Contains("Game", folderReadme);
        Assert.Contains("Core design documents", folderReadme);
    }

    [Fact]
    public async Task GenerateProjectStructure_WithoutMatchingPack_GeneratesSkeletonOnly()
    {
        using TemplateFixture emptyTemplates = new(includePacks: false);
        DocumentationGenerator generator = CreateGenerator(emptyTemplates);
        GameProject project = TestData.CreateProject();

        IReadOnlyList<GeneratedFile> files =
            await generator.GenerateProjectStructureAsync(project, CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(ProjectRoot, "README.md")));
        Assert.True(File.Exists(Path.Combine(ProjectRoot, "project.json")));

        foreach (string folder in DocumentationFolders)
        {
            Assert.True(Directory.Exists(Path.Combine(DocumentationRoot, folder)), folder);
        }

        foreach (string folder in AssetFolders)
        {
            Assert.True(Directory.Exists(Path.Combine(ProjectRoot, "Assets", folder)), folder);
        }

        Assert.False(File.Exists(Path.Combine(DocumentationRoot, "game", "architecture.md")));
        Assert.DoesNotContain(
            files,
            file => file.RelativePath == "ProjectDocumentation/game/architecture.md");
    }

    [Fact]
    public async Task GenerateProjectStructure_ReturnsForwardSlashPathsAndAreas()
    {
        DocumentationGenerator generator = CreateGenerator();
        GameProject project = TestData.CreateProject();

        IReadOnlyList<GeneratedFile> files =
            await generator.GenerateProjectStructureAsync(project, CancellationToken.None);

        Assert.Contains(files, file => file.RelativePath == "README.md" && file.Area == DocumentationArea.Project);
        Assert.Contains(files, file => file.RelativePath == "project.json" && file.Area == DocumentationArea.Project);
        Assert.Contains(
            files,
            file => file.RelativePath == "ProjectDocumentation/game/README.md" && file.Area == DocumentationArea.Game);
        Assert.Contains(
            files,
            file => file.RelativePath == "Assets/Characters/README.md" && file.Area == DocumentationArea.Assets);
        Assert.Contains(
            files,
            file => file.RelativePath == "ProjectDocumentation/game/architecture.md" && file.Area == DocumentationArea.Game);

        Assert.All(files, file => Assert.DoesNotContain('\\', file.RelativePath));
        Assert.All(files, file => Assert.False(Path.IsPathRooted(file.RelativePath)));
    }

    [Fact]
    public async Task GenerateCharacterFiles_CreatesSixFilesUnderSlugFolder()
    {
        DocumentationGenerator generator = CreateGenerator();
        GameProject project = TestData.CreateProject();
        Character character = TestData.CreateCharacter(project.Id);

        IReadOnlyList<GeneratedFile> files =
            await generator.GenerateCharacterFilesAsync(project, character, CancellationToken.None);

        Assert.Equal(6, files.Count);
        Assert.All(files, file => Assert.Equal(DocumentationArea.Characters, file.Area));

        string characterDirectory = Path.Combine(DocumentationRoot, "characters", "aria");
        foreach (string fileName in new[]
        {
            "identity.md", "personality.md", "history.md",
            "appearance.md", "abilities.md", "gameplay_role.md",
        })
        {
            Assert.True(
                File.Exists(Path.Combine(characterDirectory, fileName)),
                $"The character file '{fileName}' was not created.");
            Assert.Contains(
                files,
                file => file.RelativePath == $"ProjectDocumentation/characters/aria/{fileName}");
        }

        string identity = await File.ReadAllTextAsync(Path.Combine(characterDirectory, "identity.md"));
        Assert.Contains("Aria", identity);
        Assert.DoesNotContain("{{", identity);
    }

    [Fact]
    public async Task GenerateRelationshipFile_UsesSourceToTargetNaming()
    {
        DocumentationGenerator generator = CreateGenerator();
        GameProject project = TestData.CreateProject();
        Character aria = TestData.CreateCharacter(project.Id, "Aria");
        Character balen = TestData.CreateCharacter(project.Id, "Balen");
        CharacterRelationship relationship = TestData.CreateRelationship(project.Id, aria.Id, balen.Id);

        IReadOnlyList<GeneratedFile> files =
            await generator.GenerateRelationshipFileAsync(project, relationship, aria, balen, CancellationToken.None);

        Assert.Equal(
            "ProjectDocumentation/relationships/aria_to_balen.md",
            Assert.Single(files).RelativePath);
        Assert.Equal(DocumentationArea.Relationships, Assert.Single(files).Area);
        Assert.True(File.Exists(Path.Combine(DocumentationRoot, "relationships", "aria_to_balen.md")));

        string content = await File.ReadAllTextAsync(
            Path.Combine(DocumentationRoot, "relationships", "aria_to_balen.md"));
        Assert.Contains("Aria", content);
        Assert.Contains("Balen", content);
        Assert.DoesNotContain("{{", content);
    }

    [Fact]
    public async Task GenerateRelationshipFile_ReverseDirectionProducesSeparateFile()
    {
        DocumentationGenerator generator = CreateGenerator();
        GameProject project = TestData.CreateProject();
        Character aria = TestData.CreateCharacter(project.Id, "Aria");
        Character balen = TestData.CreateCharacter(project.Id, "Balen");
        CharacterRelationship forward = TestData.CreateRelationship(project.Id, aria.Id, balen.Id);
        CharacterRelationship backward = TestData.CreateRelationship(project.Id, balen.Id, aria.Id);

        await generator.GenerateRelationshipFileAsync(project, forward, aria, balen, CancellationToken.None);
        await generator.GenerateRelationshipFileAsync(project, backward, balen, aria, CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(DocumentationRoot, "relationships", "aria_to_balen.md")));
        Assert.True(File.Exists(Path.Combine(DocumentationRoot, "relationships", "balen_to_aria.md")));
    }

    [Fact]
    public async Task GenerateWorldEntryFile_MapsKindToFolder()
    {
        DocumentationGenerator generator = CreateGenerator();
        GameProject project = TestData.CreateProject();
        WorldEntry entry = TestData.CreateWorldEntry(project.Id, WorldEntryKind.Location, "Ironkeep");

        IReadOnlyList<GeneratedFile> files =
            await generator.GenerateWorldEntryFileAsync(project, entry, CancellationToken.None);

        GeneratedFile file = Assert.Single(files);
        Assert.Equal("ProjectDocumentation/locations/ironkeep.md", file.RelativePath);
        Assert.Equal(DocumentationArea.Locations, file.Area);
        Assert.True(File.Exists(Path.Combine(DocumentationRoot, "locations", "ironkeep.md")));

        string content = await File.ReadAllTextAsync(
            Path.Combine(DocumentationRoot, "locations", "ironkeep.md"));
        Assert.Contains("Ironkeep", content);
        Assert.DoesNotContain("{{", content);
    }

    [Fact]
    public async Task GenerateAssetFile_UsesCategoryFolderAndId()
    {
        DocumentationGenerator generator = CreateGenerator();
        GameProject project = TestData.CreateProject();
        GameAsset asset = TestData.CreateAsset(project.Id, AssetCategory.Weapons);

        IReadOnlyList<GeneratedFile> files =
            await generator.GenerateAssetFileAsync(project, asset, CancellationToken.None);

        GeneratedFile file = Assert.Single(files);
        Assert.Equal($"Assets/Weapons/{asset.Id:N}.md", file.RelativePath);
        Assert.Equal(DocumentationArea.Assets, file.Area);
        Assert.True(File.Exists(Path.Combine(ProjectRoot, "Assets", "Weapons", $"{asset.Id:N}.md")));

        string content = await File.ReadAllTextAsync(
            Path.Combine(ProjectRoot, "Assets", "Weapons", $"{asset.Id:N}.md"));
        Assert.Contains("Hero Sword", content);
        Assert.DoesNotContain("{{", content);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _workspace.Dispose();
        _templates.Dispose();
    }

    private DocumentationGenerator CreateGenerator(TemplateFixture? templates = null)
    {
        TemplateFixture fixture = templates ?? _templates;

        return new DocumentationGenerator(
            fixture.CreateProvider(),
            new ProjectWorkspaceLocator(
                Options.Create(new WorkspaceOptions { RootPath = _workspace.FullPath })),
            new LocalFileStorage(),
            new FakeClock(TestData.Now),
            NullLogger<DocumentationGenerator>.Instance);
    }
}
