using GameStudio.Domain;
using GamePlatform = GameStudio.Domain.Platform;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The human-readable display names of the domain enums and the ready-made
/// option lists used by combo boxes and list boxes.
/// </summary>
internal static class EnumText
{
    public static string Genre(GameGenre value)
    {
        return value switch
        {
            GameGenre.Rpg => "RPG",
            GameGenre.Strategy => "Strategy",
            GameGenre.Simulation => "Simulation",
            GameGenre.Action => "Action",
            GameGenre.Adventure => "Adventure",
            GameGenre.Horror => "Horror",
            _ => "Other",
        };
    }

    public static string Scale(GameScale value)
    {
        return value switch
        {
            GameScale.SmallIndie => "Small indie",
            GameScale.Medium => "Medium",
            GameScale.Large => "Large",
            _ => "AAA",
        };
    }

    public static string ScaleDescription(GameScale value)
    {
        return value switch
        {
            GameScale.SmallIndie => "1-4 people, months",
            GameScale.Medium => "Small team, 1-2 years",
            GameScale.Large => "Full team, 2-4 years",
            _ => "Large studio, 4+ years",
        };
    }

    public static string Engine(GameEngine value)
    {
        return value switch
        {
            GameEngine.UnrealEngine => "Unreal Engine",
            GameEngine.Unity => "Unity",
            GameEngine.Godot => "Godot",
            GameEngine.Custom => "Custom",
            _ => "Other",
        };
    }

    public static string Perspective(CameraPerspective value)
    {
        return value switch
        {
            CameraPerspective.FirstPerson => "First person",
            CameraPerspective.ThirdPerson => "Third person",
            CameraPerspective.Isometric => "Isometric",
            CameraPerspective.SideScrolling => "Side scrolling",
            _ => "Top down",
        };
    }

    public static string Multiplayer(MultiplayerMode value)
    {
        return value switch
        {
            MultiplayerMode.None => "Single player",
            MultiplayerMode.Cooperative => "Cooperative",
            MultiplayerMode.Competitive => "Competitive",
            _ => "Shared world",
        };
    }

    public static string PlatformName(GamePlatform value)
    {
        return value switch
        {
            GamePlatform.Windows => "Windows",
            GamePlatform.Linux => "Linux",
            GamePlatform.MacOS => "macOS",
            GamePlatform.PlayStation => "PlayStation",
            GamePlatform.Xbox => "Xbox",
            GamePlatform.NintendoSwitch => "Nintendo Switch",
            GamePlatform.Mobile => "Mobile",
            _ => "Web",
        };
    }

    public static string Complexity(DevelopmentComplexity value)
    {
        return value switch
        {
            DevelopmentComplexity.Low => "Low",
            DevelopmentComplexity.Medium => "Medium",
            DevelopmentComplexity.High => "High",
            _ => "Very high",
        };
    }

    public static string CharacterRoleName(CharacterRole value)
    {
        return value switch
        {
            CharacterRole.Protagonist => "Protagonist",
            CharacterRole.Antagonist => "Antagonist",
            CharacterRole.Supporting => "Supporting",
            CharacterRole.Companion => "Companion",
            CharacterRole.Mentor => "Mentor",
            CharacterRole.NonPlayerCharacter => "NPC",
            CharacterRole.Enemy => "Enemy",
            _ => "Other",
        };
    }

    public static string RelationshipTypeName(RelationshipType value)
    {
        return value switch
        {
            RelationshipType.Family => "Family",
            RelationshipType.Friend => "Friend",
            RelationshipType.Ally => "Ally",
            RelationshipType.Rival => "Rival",
            RelationshipType.Enemy => "Enemy",
            RelationshipType.Mentor => "Mentor",
            RelationshipType.Romantic => "Romantic",
            RelationshipType.Professional => "Professional",
            _ => "Other",
        };
    }

    public static string Sentiment(RelationshipSentiment value)
    {
        return value switch
        {
            RelationshipSentiment.Positive => "Positive",
            RelationshipSentiment.Negative => "Negative",
            RelationshipSentiment.Mixed => "Mixed",
            _ => "Neutral",
        };
    }

    public static string Kind(WorldEntryKind value)
    {
        return value switch
        {
            WorldEntryKind.Location => "Location",
            WorldEntryKind.Faction => "Faction",
            WorldEntryKind.Item => "Item",
            WorldEntryKind.Quest => "Quest",
            _ => "Mechanic",
        };
    }

    public static string KindGroup(WorldEntryKind value)
    {
        return value switch
        {
            WorldEntryKind.Location => "Locations",
            WorldEntryKind.Faction => "Factions",
            WorldEntryKind.Item => "Items",
            WorldEntryKind.Quest => "Quests",
            _ => "Mechanics",
        };
    }

    public static string AssetCategoryName(AssetCategory value)
    {
        return value switch
        {
            AssetCategory.Characters => "Characters",
            AssetCategory.Environments => "Environments",
            AssetCategory.Weapons => "Weapons",
            AssetCategory.Vehicles => "Vehicles",
            AssetCategory.Creatures => "Creatures",
            _ => "UI",
        };
    }

    public static string AssetStatusName(AssetStatus value)
    {
        return value switch
        {
            AssetStatus.Proposed => "Proposed",
            AssetStatus.Concept => "Concept",
            AssetStatus.InProgress => "In progress",
            AssetStatus.Review => "Review",
            AssetStatus.Approved => "Approved",
            AssetStatus.Final => "Final",
            _ => "Deprecated",
        };
    }

    public static IReadOnlyList<EnumOption<GameGenre>> GenreOptions { get; } =
        [.. Enum.GetValues<GameGenre>().Select(value => new EnumOption<GameGenre>(value, Genre(value)))];

    public static IReadOnlyList<EnumOption<CameraPerspective>> PerspectiveOptions { get; } =
        [.. Enum.GetValues<CameraPerspective>().Select(value => new EnumOption<CameraPerspective>(value, Perspective(value)))];

    public static IReadOnlyList<EnumOption<GameEngine>> EngineOptions { get; } =
        [.. Enum.GetValues<GameEngine>().Select(value => new EnumOption<GameEngine>(value, Engine(value)))];

    public static IReadOnlyList<EnumOption<MultiplayerMode>> MultiplayerOptions { get; } =
        [.. Enum.GetValues<MultiplayerMode>().Select(value => new EnumOption<MultiplayerMode>(value, Multiplayer(value)))];

    public static IReadOnlyList<EnumOption<CharacterRole>> CharacterRoleOptions { get; } =
        [.. Enum.GetValues<CharacterRole>().Select(value => new EnumOption<CharacterRole>(value, CharacterRoleName(value)))];

    public static IReadOnlyList<EnumOption<RelationshipType>> RelationshipTypeOptions { get; } =
        [.. Enum.GetValues<RelationshipType>().Select(value => new EnumOption<RelationshipType>(value, RelationshipTypeName(value)))];

    public static IReadOnlyList<EnumOption<RelationshipSentiment>> SentimentOptions { get; } =
        [.. Enum.GetValues<RelationshipSentiment>().Select(value => new EnumOption<RelationshipSentiment>(value, Sentiment(value)))];

    public static IReadOnlyList<EnumOption<AssetCategory>> AssetCategoryOptions { get; } =
        [.. Enum.GetValues<AssetCategory>().Select(value => new EnumOption<AssetCategory>(value, AssetCategoryName(value)))];

    public static IReadOnlyList<EnumOption<AssetStatus>> AssetStatusOptions { get; } =
        [.. Enum.GetValues<AssetStatus>().Select(value => new EnumOption<AssetStatus>(value, AssetStatusName(value)))];
}
