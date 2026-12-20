using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The application-layer representation of a registered documentation file
/// of a project workspace.
/// </summary>
/// <param name="Id">The unique identifier of the registry entry.</param>
/// <param name="ProjectId">The identifier of the owning project.</param>
/// <param name="Area">The documentation area the file belongs to.</param>
/// <param name="RelativePath">The workspace-relative path of the file, with forward slashes.</param>
/// <param name="GeneratedUtc">The UTC time at which the file was generated.</param>
public sealed record DocumentationEntryDto(
    Guid Id,
    Guid ProjectId,
    DocumentationArea Area,
    string RelativePath,
    DateTimeOffset GeneratedUtc);
