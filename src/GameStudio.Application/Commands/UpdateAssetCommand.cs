using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The command to partially update a production asset. Only fields that are
/// not null are applied; null means "leave the current value unchanged". The
/// category of an asset cannot be changed.
/// </summary>
/// <param name="Name">The new display name; at most 100 characters, or null to keep the current name.</param>
/// <param name="Description">The new description; at most 4000 characters, or null to keep the current description.</param>
/// <param name="Status">The new lifecycle status, or null to keep the current status.</param>
/// <param name="Requirements">The new production requirements; at most 2000 characters, or null to keep the current value.</param>
/// <param name="Notes">The new working notes; at most 2000 characters, or null to keep the current value.</param>
/// <param name="References">The full replacement list of external references, or null to keep the current references.</param>
public sealed record UpdateAssetCommand(
    string? Name,
    string? Description,
    AssetStatus? Status,
    string? Requirements,
    string? Notes,
    IReadOnlyList<string>? References);
