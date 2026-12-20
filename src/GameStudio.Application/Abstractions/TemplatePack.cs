namespace GameStudio.Application;

/// <summary>
/// A template pack: the set of documentation files rendered for a project
/// whose genre and scale match <see cref="Match"/>.
/// </summary>
/// <param name="Id">The unique identifier of the pack, for example "base".</param>
/// <param name="Name">The display name of the pack.</param>
/// <param name="Description">The description of the pack; may be null.</param>
/// <param name="Match">The genre and scale restrictions of the pack; null or empty lists act as wildcards.</param>
/// <param name="Files">The files the pack renders.</param>
public sealed record TemplatePack(
    string Id,
    string Name,
    string? Description,
    PackMatch Match,
    IReadOnlyList<PackFile> Files);
