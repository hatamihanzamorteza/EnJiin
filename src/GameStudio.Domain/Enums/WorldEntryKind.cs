namespace GameStudio.Domain;

/// <summary>
/// Distinguishes the kind of an entry in the project world bible.
/// </summary>
public enum WorldEntryKind
{
    /// <summary>A place in the game world.</summary>
    Location,

    /// <summary>An organized group inside the game world.</summary>
    Faction,

    /// <summary>A significant object in the game world.</summary>
    Item,

    /// <summary>A mission or task in the game world.</summary>
    Quest,

    /// <summary>A game system or rule of the game world.</summary>
    Mechanic
}
