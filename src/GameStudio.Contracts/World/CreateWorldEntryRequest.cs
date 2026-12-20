using GameStudio.Domain;

namespace GameStudio.Contracts;

/// <summary>
/// The request to create a new world bible entry inside a game project.
/// </summary>
/// <param name="Kind">The kind of the entry: location, faction, item, quest or mechanic.</param>
/// <param name="Name">The display name of the entry; required, at most 100 characters.</param>
/// <param name="Summary">The short summary of the entry; at most 1000 characters, may be empty.</param>
public sealed record CreateWorldEntryRequest(
    WorldEntryKind Kind,
    string Name,
    string Summary);
