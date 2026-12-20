using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The command to create a new game project, mirroring the five-step
/// creation wizard.
/// </summary>
/// <param name="Name">The display name; required, at most 100 characters.</param>
/// <param name="Description">The free-text description; at most 2000 characters, may be empty.</param>
/// <param name="TargetAudience">The intended audience; at most 200 characters, may be empty.</param>
/// <param name="Genre">The primary genre.</param>
/// <param name="Scale">The production scale.</param>
/// <param name="Engine">The engine used.</param>
/// <param name="Perspective">The camera perspective.</param>
/// <param name="Multiplayer">The multiplayer arrangement.</param>
/// <param name="Complexity">The estimated development complexity.</param>
/// <param name="VisualStyle">The visual style.</param>
/// <param name="TargetPerformance">The performance target; at most 200 characters, may be empty.</param>
/// <param name="TargetPlatforms">The target platforms; at least one is required.</param>
public sealed record CreateProjectCommand(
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
