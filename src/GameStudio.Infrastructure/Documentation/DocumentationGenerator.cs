using System.Text.Json;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GameStudio.Infrastructure;

/// <summary>
/// The local file system implementation of <see cref="IDocumentationGenerator"/>:
/// combines the markdown templates with the domain aggregates and writes the
/// generated files into the project workspace.
/// </summary>
/// <remarks>
/// <para>
/// All written files are reported as <see cref="GeneratedFile"/> records
/// whose <c>RelativePath</c> uses forward slashes and is relative to the
/// project workspace root. Files are written UTF-8 by
/// <see cref="LocalFileStorage"/>.
/// </para>
/// </remarks>
public sealed class DocumentationGenerator : IDocumentationGenerator
{
    private const string ProjectDocumentationRoot = "ProjectDocumentation";
    private const string AssetsRoot = "Assets";
    private const string ProjectReadmeTemplateId = "project_readme";
    private const string FolderReadmeTemplateId = "folder_readme";
    private const string RelationshipTemplateId = "relationship";
    private const string WorldEntryTemplateId = "world_entry";
    private const string AssetTemplateId = "asset";

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private static readonly DocumentationFolderSpec[] DocumentationFolders =
    [
        new("game", "Game", "Core design documents: overview, architecture, gameplay rules and creative direction.", DocumentationArea.Game),
        new("characters", "Characters", "Per-character documentation, one folder per character.", DocumentationArea.Characters),
        new("relationships", "Relationships", "Directional relationship records, one file per direction (a_to_b.md).", DocumentationArea.Relationships),
        new("locations", "Locations", "World locations and spaces.", DocumentationArea.Locations),
        new("factions", "Factions", "Groups, factions and organizations.", DocumentationArea.Factions),
        new("items", "Items", "Items, equipment and pickups.", DocumentationArea.Items),
        new("quests", "Quests", "Quest and mission design.", DocumentationArea.Quests),
        new("mechanics", "Mechanics", "Game systems and mechanics design.", DocumentationArea.Mechanics),
        new("programming", "Programming", "Technical design, architecture decisions and coding standards.", DocumentationArea.Programming),
        new("art", "Art", "Art direction, style guides and references.", DocumentationArea.Art),
        new("animation", "Animation", "Animation design and references.", DocumentationArea.Animation),
        new("audio", "Audio", "Music, sound design and voice direction.", DocumentationArea.Audio),
        new("production", "Production", "Planning, scheduling and production process.", DocumentationArea.Production),
    ];

    private static readonly AssetFolderSpec[] AssetFolders =
    [
        new("Characters", "Production asset briefs for character assets."),
        new("Environments", "Production asset briefs for environment assets."),
        new("Weapons", "Production asset briefs for weapon assets."),
        new("Vehicles", "Production asset briefs for vehicle assets."),
        new("Creatures", "Production asset briefs for creature assets."),
        new("UI", "Production asset briefs for UI assets."),
    ];

    private static readonly (string FileName, string TemplateId)[] CharacterFiles =
    [
        ("identity.md", "character_identity"),
        ("personality.md", "character_personality"),
        ("history.md", "character_history"),
        ("appearance.md", "character_appearance"),
        ("abilities.md", "character_abilities"),
        ("gameplay_role.md", "character_gameplay_role"),
    ];

    private readonly ITemplateProvider _templateProvider;
    private readonly IProjectWorkspaceLocator _workspaceLocator;
    private readonly IFileStorage _fileStorage;
    private readonly IClock _clock;
    private readonly ILogger<DocumentationGenerator> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentationGenerator"/>
    /// class.
    /// </summary>
    /// <param name="templateProvider">The markdown template provider.</param>
    /// <param name="workspaceLocator">The project workspace folder locator.</param>
    /// <param name="fileStorage">The file storage abstraction.</param>
    /// <param name="clock">The clock abstraction.</param>
    /// <param name="logger">The service logger.</param>
    public DocumentationGenerator(
        ITemplateProvider templateProvider,
        IProjectWorkspaceLocator workspaceLocator,
        IFileStorage fileStorage,
        IClock clock,
        ILogger<DocumentationGenerator> logger)
    {
        _templateProvider = templateProvider ?? throw new ArgumentNullException(nameof(templateProvider));
        _workspaceLocator = workspaceLocator ?? throw new ArgumentNullException(nameof(workspaceLocator));
        _fileStorage = fileStorage ?? throw new ArgumentNullException(nameof(fileStorage));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GeneratedFile>> GenerateProjectStructureAsync(
        GameProject project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);

        string projectRoot = _workspaceLocator.GetProjectRootPath(project);
        List<GeneratedFile> files = [];

        await _fileStorage.EnsureDirectoryAsync(projectRoot, cancellationToken).ConfigureAwait(false);

        TemplatePack? pack = _templateProvider.FindPack(new TemplateSelection(project.Genre, project.Scale));
        if (pack is null)
        {
            _logger.LogWarning(
                "No template pack matched genre {Genre} and scale {Scale} for project {ProjectSlug}; generating the base workspace skeleton only.",
                project.Genre.ToString(),
                project.Scale.ToString(),
                project.Slug.Value);
        }

        foreach (DocumentationFolderSpec folder in DocumentationFolders)
        {
            await WriteFolderReadmeAsync(
                projectRoot,
                $"{ProjectDocumentationRoot}/{folder.FolderName}",
                folder.DisplayName,
                folder.Purpose,
                folder.Area,
                files,
                cancellationToken).ConfigureAwait(false);
        }

        foreach (AssetFolderSpec folder in AssetFolders)
        {
            await WriteFolderReadmeAsync(
                projectRoot,
                $"{AssetsRoot}/{folder.FolderName}",
                folder.FolderName,
                folder.Purpose,
                DocumentationArea.Assets,
                files,
                cancellationToken).ConfigureAwait(false);
        }

        await WriteFileAsync(
            projectRoot,
            "README.md",
            TemplateRenderer.Render(
                _templateProvider.GetMarkdownTemplate(ProjectReadmeTemplateId),
                TemplateRenderer.BuildProjectTokens(project, pack?.Name)),
            DocumentationArea.Project,
            files,
            cancellationToken).ConfigureAwait(false);

        await WriteFileAsync(
            projectRoot,
            "project.json",
            JsonSerializer.Serialize(BuildManifest(project), ManifestJsonOptions),
            DocumentationArea.Project,
            files,
            cancellationToken).ConfigureAwait(false);

        if (pack is not null)
        {
            IReadOnlyDictionary<string, string> tokens = TemplateRenderer.BuildProjectTokens(project, pack.Name);

            foreach (PackFile packFile in pack.Files)
            {
                EnsureSafeRelativePath(packFile.Path);

                string relativePath = $"{ProjectDocumentationRoot}/{NormalizeToForwardSlashes(packFile.Path)}";
                string content = TemplateRenderer.Render(
                    _templateProvider.GetMarkdownTemplate(packFile.Template),
                    tokens);

                await WriteFileAsync(
                    projectRoot,
                    relativePath,
                    content,
                    MapAreaFromFirstSegment(packFile.Path),
                    files,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        _logger.LogInformation(
            "Generated {FileCount} workspace files for project {ProjectSlug}.",
            files.Count,
            project.Slug.Value);

        return files;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GeneratedFile>> GenerateCharacterFilesAsync(
        GameProject project,
        Character character,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(character);

        string projectRoot = _workspaceLocator.GetProjectRootPath(project);
        IReadOnlyDictionary<string, string> tokens = TemplateRenderer.BuildCharacterTokens(project, character);
        List<GeneratedFile> files = [];

        foreach ((string fileName, string templateId) in CharacterFiles)
        {
            await WriteFileAsync(
                projectRoot,
                $"{ProjectDocumentationRoot}/characters/{character.Slug}/{fileName}",
                TemplateRenderer.Render(_templateProvider.GetMarkdownTemplate(templateId), tokens),
                DocumentationArea.Characters,
                files,
                cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Generated {FileCount} character files for character {CharacterSlug} of project {ProjectSlug}.",
            files.Count,
            character.Slug,
            project.Slug.Value);

        return files;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Relationships are strictly directional: this method writes exactly one
    /// file per direction, named <c>{source}_to_{target}.md</c>. The reverse
    /// direction is a separate call that produces the separate file
    /// <c>{target}_to_{source}.md</c>; it is never implied by this call.
    /// </remarks>
    public async Task<IReadOnlyList<GeneratedFile>> GenerateRelationshipFileAsync(
        GameProject project,
        CharacterRelationship relationship,
        Character source,
        Character target,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        string projectRoot = _workspaceLocator.GetProjectRootPath(project);
        IReadOnlyDictionary<string, string> tokens = TemplateRenderer.BuildRelationshipTokens(project, relationship, source, target);
        List<GeneratedFile> files = [];

        await WriteFileAsync(
            projectRoot,
            $"{ProjectDocumentationRoot}/relationships/{source.Slug}_to_{target.Slug}.md",
            TemplateRenderer.Render(_templateProvider.GetMarkdownTemplate(RelationshipTemplateId), tokens),
            DocumentationArea.Relationships,
            files,
            cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Generated the relationship file {SourceSlug}_to_{TargetSlug}.md of project {ProjectSlug}.",
            source.Slug,
            target.Slug,
            project.Slug.Value);

        return files;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GeneratedFile>> GenerateWorldEntryFileAsync(
        GameProject project,
        WorldEntry entry,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(entry);

        (string folderName, DocumentationArea area) = MapWorldEntryKind(entry.Kind);
        string projectRoot = _workspaceLocator.GetProjectRootPath(project);
        IReadOnlyDictionary<string, string> tokens = TemplateRenderer.BuildWorldEntryTokens(project, entry);
        List<GeneratedFile> files = [];

        await WriteFileAsync(
            projectRoot,
            $"{ProjectDocumentationRoot}/{folderName}/{entry.Slug}.md",
            TemplateRenderer.Render(_templateProvider.GetMarkdownTemplate(WorldEntryTemplateId), tokens),
            area,
            files,
            cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Generated the world entry file {EntrySlug}.md of project {ProjectSlug}.",
            entry.Slug,
            project.Slug.Value);

        return files;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GeneratedFile>> GenerateAssetFileAsync(
        GameProject project,
        GameAsset asset,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(asset);

        string categoryFolder = MapAssetCategory(asset.Category);
        string projectRoot = _workspaceLocator.GetProjectRootPath(project);
        IReadOnlyDictionary<string, string> tokens = TemplateRenderer.BuildAssetTokens(project, asset);
        List<GeneratedFile> files = [];

        await WriteFileAsync(
            projectRoot,
            $"{AssetsRoot}/{categoryFolder}/{asset.Id:N}.md",
            TemplateRenderer.Render(_templateProvider.GetMarkdownTemplate(AssetTemplateId), tokens),
            DocumentationArea.Assets,
            files,
            cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Generated the asset file {AssetId}.md of project {ProjectSlug}.",
            asset.Id,
            project.Slug.Value);

        return files;
    }

    private ProjectManifest BuildManifest(GameProject project)
    {
        return new ProjectManifest(
            ProjectManifest.CurrentSchemaVersion,
            project.Name,
            project.Slug.Value,
            project.Genre.ToString(),
            project.Scale.ToString(),
            project.Engine.ToString(),
            project.Perspective.ToString(),
            project.Multiplayer.ToString(),
            project.Complexity.ToString(),
            project.VisualStyle.ToString(),
            [.. project.TargetPlatforms.Select(platform => platform.ToString())],
            project.TargetAudience,
            project.TargetPerformance,
            project.CreatedUtc,
            _clock.UtcNow,
            ProjectDocumentationRoot,
            AssetsRoot);
    }

    private async Task WriteFolderReadmeAsync(
        string projectRoot,
        string folderRelativePath,
        string displayName,
        string purpose,
        DocumentationArea area,
        List<GeneratedFile> files,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, string> tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FolderName"] = displayName,
            ["FolderPurpose"] = purpose,
        };

        await WriteFileAsync(
            projectRoot,
            $"{folderRelativePath}/README.md",
            TemplateRenderer.Render(_templateProvider.GetMarkdownTemplate(FolderReadmeTemplateId), tokens),
            area,
            files,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteFileAsync(
        string projectRoot,
        string relativePath,
        string content,
        DocumentationArea area,
        List<GeneratedFile> files,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string fullPath = Path.Combine(projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            await _fileStorage.EnsureDirectoryAsync(directory, cancellationToken).ConfigureAwait(false);
        }

        await _fileStorage.WriteAllTextAsync(fullPath, content, cancellationToken).ConfigureAwait(false);

        files.Add(new GeneratedFile(relativePath, area));
    }

    private static DocumentationArea MapAreaFromFirstSegment(string packFilePath)
    {
        string firstSegment = NormalizeToForwardSlashes(packFilePath).Split('/')[0];

        foreach (DocumentationFolderSpec folder in DocumentationFolders)
        {
            if (string.Equals(folder.FolderName, firstSegment, StringComparison.Ordinal))
            {
                return folder.Area;
            }
        }

        return string.Equals(firstSegment, "assets", StringComparison.Ordinal)
            ? DocumentationArea.Assets
            : DocumentationArea.Game;
    }

    private static (string FolderName, DocumentationArea Area) MapWorldEntryKind(WorldEntryKind kind)
    {
        return kind switch
        {
            WorldEntryKind.Location => ("locations", DocumentationArea.Locations),
            WorldEntryKind.Faction => ("factions", DocumentationArea.Factions),
            WorldEntryKind.Item => ("items", DocumentationArea.Items),
            WorldEntryKind.Quest => ("quests", DocumentationArea.Quests),
            WorldEntryKind.Mechanic => ("mechanics", DocumentationArea.Mechanics),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown world entry kind."),
        };
    }

    private static string MapAssetCategory(AssetCategory category)
    {
        return category switch
        {
            AssetCategory.Characters => "Characters",
            AssetCategory.Environments => "Environments",
            AssetCategory.Weapons => "Weapons",
            AssetCategory.Vehicles => "Vehicles",
            AssetCategory.Creatures => "Creatures",
            AssetCategory.UserInterface => "UI",
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown asset category."),
        };
    }

    private static string NormalizeToForwardSlashes(string path)
    {
        return path.Replace('\\', '/');
    }

    // Defense in depth: the template provider already rejects unsafe pack
    // paths on load; the generator re-validates before anything is written.
    private static void EnsureSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new TemplateException("A template pack file path is required.");
        }

        string normalized = NormalizeToForwardSlashes(path);

        if (Path.IsPathRooted(normalized) || normalized.StartsWith("/", StringComparison.Ordinal))
        {
            throw new TemplateException(
                $"The pack file path '{path}' is rooted; pack file paths must be relative to the ProjectDocumentation directory.");
        }

        foreach (string segment in normalized.Split('/'))
        {
            if (segment == "..")
            {
                throw new TemplateException(
                    $"The pack file path '{path}' escapes the workspace with '..'.");
            }
        }
    }

    private sealed record DocumentationFolderSpec(string FolderName, string DisplayName, string Purpose, DocumentationArea Area);

    private sealed record AssetFolderSpec(string FolderName, string Purpose);
}
