using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The application-layer representation of a game project.
/// </summary>
/// <param name="Id">The unique identifier of the project.</param>
/// <param name="Name">The display name of the project.</param>
/// <param name="Slug">The unique, kebab-case slug of the project.</param>
/// <param name="Description">The free-text description of the project.</param>
/// <param name="Genre">The primary genre of the project.</param>
/// <param name="Scale">The production scale of the project.</param>
/// <param name="Engine">The engine the project is built with.</param>
/// <param name="Perspective">The camera perspective of the project.</param>
/// <param name="Multiplayer">The multiplayer arrangement of the project.</param>
/// <param name="Complexity">The estimated development complexity of the project.</param>
/// <param name="VisualStyle">The visual style of the project.</param>
/// <param name="TargetAudience">The intended audience of the project.</param>
/// <param name="TargetPerformance">The intended performance target of the project.</param>
/// <param name="TargetPlatforms">The platforms the project targets.</param>
/// <param name="CreatedUtc">The UTC time at which the project was created.</param>
/// <param name="CreatedBy">The user who created the project.</param>
/// <param name="ModifiedUtc">The UTC time of the last modification.</param>
/// <param name="ModifiedBy">The user who performed the last modification.</param>
/// <param name="IsArchived">A value indicating whether the project is archived.</param>
public sealed record ProjectDto(
    Guid Id,
    string Name,
    string Slug,
    string Description,
    GameGenre Genre,
    GameScale Scale,
    GameEngine Engine,
    CameraPerspective Perspective,
    MultiplayerMode Multiplayer,
    DevelopmentComplexity Complexity,
    VisualStyle VisualStyle,
    string TargetAudience,
    string TargetPerformance,
    IReadOnlyList<Platform> TargetPlatforms,
    DateTimeOffset CreatedUtc,
    string CreatedBy,
    DateTimeOffset ModifiedUtc,
    string ModifiedBy,
    bool IsArchived);
