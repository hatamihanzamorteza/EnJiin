using GameStudio.Domain;

namespace GameStudio.Contracts;

/// <summary>
/// The request to create a new production asset inside a game project.
/// </summary>
/// <param name="Category">The production category of the asset.</param>
/// <param name="Name">The display name of the asset; required, at most 100 characters.</param>
/// <param name="Description">The description of the asset; at most 4000 characters, may be empty.</param>
/// <param name="Status">The lifecycle status of the asset.</param>
/// <param name="Requirements">The production requirements; at most 2000 characters, may be empty.</param>
/// <param name="Notes">The working notes; at most 2000 characters, may be empty.</param>
/// <param name="References">The external references; at most 20 entries of 1 to 500 characters each.</param>
public sealed record CreateAssetRequest(
    AssetCategory Category,
    string Name,
    string Description,
    AssetStatus Status,
    string Requirements,
    string Notes,
    IReadOnlyList<string> References);
