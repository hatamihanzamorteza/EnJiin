using GameStudio.Domain;
using GameStudio.SharedKernel;
using GamePlatform = GameStudio.Domain.Platform;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Shared test data: fixed timestamps, the acting user and domain aggregate
/// factories.
/// </summary>
internal static class TestData
{
    /// <summary>The fixed creation time used across the tests.</summary>
    public static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    /// <summary>The fixed later modification time used across the tests.</summary>
    public static readonly DateTimeOffset Later = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The display name of the acting user.</summary>
    public const string DisplayName = "founder";

    /// <summary>Creates a game project aggregate; Rpg + Aaa by default.</summary>
    /// <param name="genre">The genre of the project.</param>
    /// <param name="scale">The scale of the project.</param>
    /// <param name="name">The project name; "My Game" by default.</param>
    /// <returns>The project aggregate.</returns>
    public static GameProject CreateProject(
        GameGenre genre = GameGenre.Rpg,
        GameScale scale = GameScale.Aaa,
        string name = "My Game")
    {
        return GameProject.Create(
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
            DisplayName,
            Now);
    }

    /// <summary>Creates a character aggregate; "Aria" by default.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="name">The character name; "Aria" by default.</param>
    /// <returns>The character aggregate.</returns>
    public static Character CreateCharacter(Guid projectId, string name = "Aria")
    {
        return Character.Create(
            projectId,
            name,
            Slug.Generate(name),
            isPlayableCharacter: true,
            age: 24,
            role: CharacterRole.Protagonist,
            summary: "A hardened ranger.",
            DisplayName,
            Now);
    }

    /// <summary>Creates a directional relationship aggregate.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="sourceCharacterId">The character whose perspective is described.</param>
    /// <param name="targetCharacterId">The character being related to.</param>
    /// <returns>The relationship aggregate.</returns>
    public static CharacterRelationship CreateRelationship(
        Guid projectId,
        Guid sourceCharacterId,
        Guid targetCharacterId)
    {
        return CharacterRelationship.Create(
            projectId,
            sourceCharacterId,
            targetCharacterId,
            RelationshipType.Ally,
            RelationshipSentiment.Positive,
            "They fight side by side.",
            DisplayName,
            Now);
    }

    /// <summary>Creates a world bible entry; a location named "Ironkeep" by default.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="kind">The kind of the entry.</param>
    /// <param name="name">The entry name.</param>
    /// <returns>The world entry aggregate.</returns>
    public static WorldEntry CreateWorldEntry(
        Guid projectId,
        WorldEntryKind kind = WorldEntryKind.Location,
        string name = "Ironkeep")
    {
        return WorldEntry.Create(
            projectId,
            kind,
            name,
            Slug.Generate(name),
            "A fortress carved into the mountain.",
            DisplayName,
            Now);
    }

    /// <summary>Creates a production asset; a weapon named "Hero Sword" by default.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="category">The production category.</param>
    /// <param name="name">The asset name.</param>
    /// <returns>The asset aggregate.</returns>
    public static GameAsset CreateAsset(
        Guid projectId,
        AssetCategory category = AssetCategory.Weapons,
        string name = "Hero Sword")
    {
        return GameAsset.Create(
            projectId,
            category,
            name,
            "A glowing longsword.",
            AssetStatus.Proposed,
            "PBR textures, 4k.",
            "Reference the concept art.",
            ["https://example.com/hero-sword"],
            DisplayName,
            Now);
    }
}
