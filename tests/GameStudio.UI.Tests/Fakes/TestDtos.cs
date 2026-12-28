using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;
using GamePlatform = GameStudio.Domain.Platform;

namespace GameStudio.UI.Tests;

/// <summary>
/// Shared DTO factories: fixed timestamps and ready-made aggregates the fake
/// services and the view models under test work with.
/// </summary>
internal static class TestDtos
{
    /// <summary>The fixed creation time used across the tests.</summary>
    public static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>The display name of the acting user.</summary>
    public const string DisplayName = "founder";

    /// <summary>Creates a project DTO.</summary>
    /// <param name="id">The project identifier.</param>
    /// <param name="name">The project name; "My Game" by default.</param>
    /// <param name="genre">The primary genre.</param>
    /// <param name="scale">The production scale.</param>
    /// <returns>The project DTO.</returns>
    public static ProjectDto MakeProject(
        Guid id,
        string name = "My Game",
        GameGenre genre = GameGenre.Rpg,
        GameScale scale = GameScale.Medium)
    {
        return new ProjectDto(
            id,
            name,
            Slug.Generate(name),
            "A dark fantasy roleplaying game.",
            genre,
            scale,
            GameEngine.Unity,
            CameraPerspective.ThirdPerson,
            MultiplayerMode.None,
            DevelopmentComplexity.Medium,
            VisualStyle.Stylized,
            "Teenagers and adults",
            "1080p at 60 FPS",
            [GamePlatform.Windows, GamePlatform.Linux],
            Now,
            DisplayName,
            Now,
            DisplayName,
            IsArchived: false);
    }

    /// <summary>Creates the project DTO a successful creation command produces.</summary>
    /// <param name="command">The creation command.</param>
    /// <param name="id">The identifier assigned to the created project.</param>
    /// <returns>The project DTO.</returns>
    public static ProjectDto ProjectFromCommand(CreateProjectCommand command, Guid id)
    {
        return new ProjectDto(
            id,
            command.Name,
            Slug.Generate(command.Name),
            command.Description,
            command.Genre,
            command.Scale,
            command.Engine,
            command.Perspective,
            command.Multiplayer,
            command.Complexity,
            command.VisualStyle,
            command.TargetAudience,
            command.TargetPerformance,
            command.TargetPlatforms,
            Now,
            DisplayName,
            Now,
            DisplayName,
            IsArchived: false);
    }

    /// <summary>Creates a character DTO.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="name">The character name; "Aria" by default.</param>
    /// <param name="id">The character identifier; a fresh one by default.</param>
    /// <param name="role">The narrative role.</param>
    /// <param name="age">The age, or null when unknown.</param>
    /// <returns>The character DTO.</returns>
    public static CharacterDto MakeCharacter(
        Guid projectId,
        string name = "Aria",
        Guid? id = null,
        CharacterRole role = CharacterRole.Protagonist,
        int? age = 24)
    {
        return new CharacterDto(
            id ?? Guid.NewGuid(),
            projectId,
            name,
            Slug.Generate(name),
            IsPlayableCharacter: true,
            age,
            role,
            "A hardened ranger.",
            Now,
            Now,
            IsArchived: false);
    }

    /// <summary>Creates a directional relationship DTO.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="sourceCharacterId">The character whose perspective is described.</param>
    /// <param name="targetCharacterId">The character being related to.</param>
    /// <returns>The relationship DTO.</returns>
    public static RelationshipDto MakeRelationship(Guid projectId, Guid sourceCharacterId, Guid targetCharacterId)
    {
        return new RelationshipDto(
            Guid.NewGuid(),
            projectId,
            sourceCharacterId,
            targetCharacterId,
            RelationshipType.Ally,
            RelationshipSentiment.Positive,
            "They fight side by side.",
            Now,
            Now);
    }

    /// <summary>Creates a world bible entry DTO.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="kind">The kind of the entry.</param>
    /// <param name="name">The entry name; "Ironkeep" by default.</param>
    /// <returns>The world entry DTO.</returns>
    public static WorldEntryDto MakeWorldEntry(
        Guid projectId,
        WorldEntryKind kind = WorldEntryKind.Location,
        string name = "Ironkeep")
    {
        return new WorldEntryDto(
            Guid.NewGuid(),
            projectId,
            kind,
            name,
            Slug.Generate(name),
            "A fortress carved into the mountain.",
            Now,
            Now,
            IsArchived: false);
    }

    /// <summary>Creates a production asset DTO.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="category">The production category.</param>
    /// <param name="name">The asset name; "Hero Sword" by default.</param>
    /// <returns>The asset DTO.</returns>
    public static AssetDto MakeAsset(
        Guid projectId,
        AssetCategory category = AssetCategory.Weapons,
        string name = "Hero Sword")
    {
        return new AssetDto(
            Guid.NewGuid(),
            projectId,
            category,
            name,
            "A glowing longsword.",
            AssetStatus.Proposed,
            "PBR textures, 4k.",
            "Reference the concept art.",
            ["https://example.com/hero-sword"],
            Now,
            Now,
            IsArchived: false);
    }

    /// <summary>Creates a documentation registry entry DTO.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="relativePath">The workspace-relative path with forward slashes.</param>
    /// <param name="area">The documentation area.</param>
    /// <returns>The registry entry DTO.</returns>
    public static DocumentationEntryDto MakeDocumentationEntry(
        Guid projectId,
        string relativePath,
        DocumentationArea area = DocumentationArea.Game)
    {
        return new DocumentationEntryDto(
            Guid.NewGuid(),
            projectId,
            area,
            relativePath,
            Now);
    }
}
