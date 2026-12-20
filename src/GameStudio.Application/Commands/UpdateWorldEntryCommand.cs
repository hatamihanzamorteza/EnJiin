namespace GameStudio.Application;

/// <summary>
/// The command to partially update a world bible entry. Only fields that are
/// not null are applied; null means "leave the current value unchanged".
/// </summary>
/// <param name="Name">The new display name; at most 100 characters, or null to keep the current name.</param>
/// <param name="Summary">The new summary; at most 1000 characters, or null to keep the current summary.</param>
public sealed record UpdateWorldEntryCommand(
    string? Name,
    string? Summary);
