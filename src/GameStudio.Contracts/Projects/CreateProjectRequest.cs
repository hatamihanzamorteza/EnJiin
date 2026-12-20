using GameStudio.Domain;

namespace GameStudio.Contracts;

/// <summary>
/// The request to create a new game project with its complete definition.
/// Mirrors the five-step creation wizard; validation happens in the
/// application layer.
/// </summary>
/// <param name="Name">The display name of the project; required, at most 100 characters.</param>
/// <param name="Description">The free-text description of the project; at most 2000 characters, may be empty.</param>
/// <param name="TargetAudience">The intended audience of the project; at most 200 characters, may be empty.</param>
/// <param name="Genre">The primary genre of the project.</param>
/// <param name="Scale">The production scale of the project.</param>
/// <param name="Engine">The engine the project is built with.</param>
/// <param name="Perspective">The camera perspective of the project.</param>
/// <param name="Multiplayer">The multiplayer arrangement of the project.</param>
/// <param name="Complexity">The estimated development complexity of the project.</param>
/// <param name="VisualStyle">The visual style of the project.</param>
/// <param name="TargetPerformance">The intended performance target; at most 200 characters, may be empty.</param>
/// <param name="TargetPlatforms">The platforms the project targets; at least one is required.</param>
public sealed record CreateProjectRequest(
    string Name,
    string Description,
    string TargetAudience,
    GameGenre Genre,
    GameScale Scale,
    GameEngine Engine,
    CameraPerspective Perspective,
    MultiplayerMode Multiplayer,
    DevelopmentComplexity Complexity,
    VisualStyle VisualStyle,
    string TargetPerformance,
    IReadOnlyList<Platform> TargetPlatforms);
