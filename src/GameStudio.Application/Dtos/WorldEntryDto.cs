using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The application-layer representation of a world bible entry.
/// </summary>
/// <param name="Id">The unique identifier of the entry.</param>
/// <param name="ProjectId">The identifier of the owning project.</param>
/// <param name="Kind">The kind of the entry: location, faction, item, quest or mechanic.</param>
/// <param name="Name">The display name of the entry.</param>
/// <param name="Slug">The unique, kebab-case slug of the entry within its project and kind.</param>
/// <param name="Summary">The short summary of the entry.</param>
/// <param name="CreatedUtc">The UTC time at which the entry was created.</param>
/// <param name="ModifiedUtc">The UTC time of the last modification.</param>
/// <param name="IsArchived">A value indicating whether the entry is archived.</param>
public sealed record WorldEntryDto(
    Guid Id,
    Guid ProjectId,
    WorldEntryKind Kind,
    string Name,
    string Slug,
    string Summary,
    DateTimeOffset CreatedUtc,
    DateTimeOffset ModifiedUtc,
    bool IsArchived);
