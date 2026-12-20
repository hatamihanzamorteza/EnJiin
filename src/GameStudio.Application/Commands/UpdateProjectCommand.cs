using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The command to partially update a game project. Only fields that are not
/// null are applied; null means "leave the current value unchanged".
/// </summary>
/// <param name="Name">The new display name; at most 100 characters, or null to keep the current name.</param>
/// <param name="Description">The new description; at most 2000 characters, or null to keep the current description.</param>
/// <param name="TargetAudience">The new intended audience; at most 200 characters, or null to keep the current value.</param>
/// <param name="Genre">The new primary genre, or null to keep the current genre.</param>
/// <param name="Scale">The new production scale, or null to keep the current scale.</param>
/// <param name="Engine">The new engine, or null to keep the current engine.</param>
/// <param name="Perspective">The new camera perspective, or null to keep the current perspective.</param>
/// <param name="Multiplayer">The new multiplayer arrangement, or null to keep the current arrangement.</param>
/// <param name="Complexity">The new development complexity, or null to keep the current complexity.</param>
/// <param name="VisualStyle">The new visual style, or null to keep the current style.</param>
/// <param name="TargetPerformance">The new performance target; at most 200 characters, or null to keep the current value.</param>
/// <param name="TargetPlatforms">The full replacement list of target platforms, or null to keep the current platforms.</param>
public sealed record UpdateProjectCommand(
    string? Name,
    string? Description,
    string? TargetAudience,
    GameGenre? Genre,
    GameScale? Scale,
    GameEngine? Engine,
    CameraPerspective? Perspective,
    MultiplayerMode? Multiplayer,
    DevelopmentComplexity? Complexity,
    VisualStyle? VisualStyle,
    string? TargetPerformance,
    IReadOnlyList<Platform>? TargetPlatforms);
