using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The genre and scale a project selected, matched against the
/// restrictions of the <see cref="TemplatePack"/> entries.
/// </summary>
/// <param name="Genre">The primary genre of the project.</param>
/// <param name="Scale">The production scale of the project.</param>
public sealed record TemplateSelection(
    GameGenre Genre,
    GameScale Scale);
