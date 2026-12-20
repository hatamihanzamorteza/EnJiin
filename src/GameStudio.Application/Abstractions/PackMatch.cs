namespace GameStudio.Application;

/// <summary>
/// The matching restrictions of a <see cref="TemplatePack"/>. A null or
/// empty list means "matches any".
/// </summary>
/// <param name="Genres">The genres the pack applies to; null or empty matches any genre.</param>
/// <param name="Scales">The scales the pack applies to; null or empty matches any scale.</param>
public sealed record PackMatch(
    IReadOnlyList<string>? Genres,
    IReadOnlyList<string>? Scales);
