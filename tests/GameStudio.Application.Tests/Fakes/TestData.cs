using GameStudio.Domain;
using Platform = GameStudio.Domain.Platform;

namespace GameStudio.Application.Tests;

/// <summary>
/// Shared test data: fixed timestamps, the acting user, default commands
/// and domain factory helpers.
/// </summary>
internal static class TestData
{
    /// <summary>The fixed creation time used across the tests.</summary>
    public static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>The fixed later modification time used across the tests.</summary>
    public static readonly DateTimeOffset Later = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The identifier of the acting user.</summary>
    public const string UserId = "user-1";

    /// <summary>The display name of the acting user.</summary>
    public const string DisplayName = "founder";

    /// <summary>Creates the default project creation command.</summary>
    /// <returns>The command for the "My Game" project.</returns>
    public static CreateProjectCommand CreateProjectCommand(string? name = null)
    {
        return new CreateProjectCommand(
            name ?? "My Game",
            "A dark fantasy roleplaying game.",
            "Teenagers and adults",
            GameGenre.Rpg,
            GameScale.Medium,
            GameEngine.Unity,
            CameraPerspective.ThirdPerson,
            MultiplayerMode.None,
            DevelopmentComplexity.Medium,
            VisualStyle.Stylized,
            "1080p at 60 FPS",
            [Platform.Windows, Platform.Linux]);
    }

    /// <summary>Creates the default character creation command.</summary>
    /// <param name="name">The character name; defaults to "Aria".</param>
    /// <returns>The command for the character.</returns>
    public static CreateCharacterCommand CreateCharacterCommand(string? name = null)
    {
        return new CreateCharacterCommand(
            name ?? "Aria",
            IsPlayableCharacter: true,
            Age: 24,
            Role: CharacterRole.Protagonist,
            Summary: "A hardened ranger.");
    }

    /// <summary>Creates a relationship creation command between two characters.</summary>
    /// <param name="sourceCharacterId">The character whose perspective is described.</param>
    /// <param name="targetCharacterId">The character being related to.</param>
    /// <returns>The command for the relationship.</returns>
    public static CreateRelationshipCommand CreateRelationshipCommand(Guid sourceCharacterId, Guid targetCharacterId)
    {
        return new CreateRelationshipCommand(
            sourceCharacterId,
            targetCharacterId,
            RelationshipType.Ally,
            RelationshipSentiment.Positive,
            "They fight side by side.");
    }

    /// <summary>Creates the default world entry creation command.</summary>
    /// <param name="kind">The kind of the entry; defaults to a location.</param>
    /// <param name="name">The entry name; defaults to "Ironkeep".</param>
    /// <returns>The command for the world entry.</returns>
    public static CreateWorldEntryCommand CreateWorldEntryCommand(
        WorldEntryKind kind = WorldEntryKind.Location,
        string? name = null)
    {
        return new CreateWorldEntryCommand(
            kind,
            name ?? "Ironkeep",
            "A fortress carved into the mountain.");
    }

    /// <summary>Creates the default asset creation command.</summary>
    /// <param name="name">The asset name; defaults to "Hero Sword".</param>
    /// <returns>The command for the asset.</returns>
    public static CreateAssetCommand CreateAssetCommand(string? name = null)
    {
        return new CreateAssetCommand(
            AssetCategory.Weapons,
            name ?? "Hero Sword",
            "A glowing longsword.",
            AssetStatus.Proposed,
            "PBR textures, 4k.",
            "Reference the concept art.",
            ["https://example.com/hero-sword"]);
    }

    /// <summary>Creates a persisted project aggregate.</summary>
    /// <param name="name">The project name; defaults to "My Game".</param>
    /// <returns>The project aggregate.</returns>
    public static GameProject CreateProject(string? name = null)
    {
        return GameProject.Create(
            name ?? "My Game",
            GameStudio.SharedKernel.Slug.Generate(name ?? "My Game"),
            "A dark fantasy roleplaying game.",
            GameGenre.Rpg,
            GameScale.Medium,
            GameEngine.Unity,
            CameraPerspective.ThirdPerson,
            MultiplayerMode.None,
            DevelopmentComplexity.Medium,
            VisualStyle.Stylized,
            "Teenagers and adults",
            "1080p at 60 FPS",
            [Platform.Windows, Platform.Linux],
            DisplayName,
            Now);
    }

    /// <summary>Creates a persisted character aggregate.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="name">The character name; defaults to "Aria".</param>
    /// <returns>The character aggregate.</returns>
    public static Character CreateCharacter(Guid projectId, string? name = null)
    {
        return Character.Create(
            projectId,
            name ?? "Aria",
            GameStudio.SharedKernel.Slug.Generate(name ?? "Aria"),
            isPlayableCharacter: true,
            age: 24,
            role: CharacterRole.Protagonist,
            summary: "A hardened ranger.",
            DisplayName,
            Now);
    }
}
