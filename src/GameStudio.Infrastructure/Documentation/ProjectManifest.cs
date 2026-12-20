namespace GameStudio.Infrastructure;

/// <summary>
/// The structured manifest of a generated project workspace, written as
/// project.json at the workspace root so the workspace can be indexed and
/// inspected by later tooling. Serialized camelCase and indented.
/// </summary>
/// <param name="SchemaVersion">The version of the manifest layout.</param>
/// <param name="Name">The display name of the project.</param>
/// <param name="Slug">The unique, kebab-case slug of the project.</param>
/// <param name="Genre">The primary genre of the project.</param>
/// <param name="Scale">The production scale of the project.</param>
/// <param name="Engine">The engine the project is built with.</param>
/// <param name="Perspective">The camera perspective of the project.</param>
/// <param name="Multiplayer">The multiplayer arrangement of the project.</param>
/// <param name="Complexity">The estimated development complexity of the project.</param>
/// <param name="VisualStyle">The visual style of the project.</param>
/// <param name="TargetPlatforms">The platforms the project targets.</param>
/// <param name="TargetAudience">The intended audience of the project.</param>
/// <param name="TargetPerformance">The intended performance target of the project.</param>
/// <param name="CreatedAt">The UTC time at which the project was created.</param>
/// <param name="GeneratedAt">The UTC time at which the workspace was generated.</param>
/// <param name="DocumentationRoot">The root folder of the generated documentation.</param>
/// <param name="AssetsRoot">The root folder of the generated asset briefs.</param>
public sealed record ProjectManifest(
    int SchemaVersion,
    string Name,
    string Slug,
    string Genre,
    string Scale,
    string Engine,
    string Perspective,
    string Multiplayer,
    string Complexity,
    string VisualStyle,
    IReadOnlyList<string> TargetPlatforms,
    string TargetAudience,
    string TargetPerformance,
    DateTimeOffset CreatedAt,
    DateTimeOffset GeneratedAt,
    string DocumentationRoot,
    string AssetsRoot)
{
    /// <summary>The current version of the manifest layout.</summary>
    public const int CurrentSchemaVersion = 1;
}
