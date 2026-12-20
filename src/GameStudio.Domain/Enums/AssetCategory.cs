namespace GameStudio.Domain;

/// <summary>
/// The production category a game asset belongs to.
/// </summary>
public enum AssetCategory
{
    /// <summary>Character models, portraits and rigs.</summary>
    Characters,

    /// <summary>Environment, level and prop art.</summary>
    Environments,

    /// <summary>Weapon models and concept art.</summary>
    Weapons,

    /// <summary>Vehicle models and concept art.</summary>
    Vehicles,

    /// <summary>Creature models and concept art.</summary>
    Creatures,

    /// <summary>User interface art and icons.</summary>
    UserInterface
}
