using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The application-layer representation of a production asset.
/// </summary>
/// <param name="Id">The unique identifier of the asset.</param>
/// <param name="ProjectId">The identifier of the owning project.</param>
/// <param name="Category">The production category of the asset.</param>
/// <param name="Name">The display name of the asset.</param>
/// <param name="Description">The description of the asset.</param>
/// <param name="Status">The lifecycle status of the asset.</param>
/// <param name="Requirements">The production requirements of the asset.</param>
/// <param name="Notes">The working notes of the asset.</param>
/// <param name="References">The external references of the asset.</param>
/// <param name="CreatedUtc">The UTC time at which the asset was created.</param>
/// <param name="ModifiedUtc">The UTC time of the last modification.</param>
/// <param name="IsArchived">A value indicating whether the asset is archived.</param>
public sealed record AssetDto(
    Guid Id,
    Guid ProjectId,
    AssetCategory Category,
    string Name,
    string Description,
    AssetStatus Status,
    string Requirements,
    string Notes,
    IReadOnlyList<string> References,
    DateTimeOffset CreatedUtc,
    DateTimeOffset ModifiedUtc,
    bool IsArchived);
