using GameStudio.Application;
using GameStudio.Domain;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One row of the world page: wraps a <see cref="WorldEntryDto"/> with
/// display-ready text.
/// </summary>
public sealed class WorldEntryItem
{
    /// <summary>Initializes a new instance of the <see cref="WorldEntryItem"/> class.</summary>
    /// <param name="entry">The wrapped world entry.</param>
    public WorldEntryItem(WorldEntryDto entry)
    {
        Dto = entry;
    }

    /// <summary>Gets the wrapped world entry.</summary>
    public WorldEntryDto Dto { get; }

    /// <summary>Gets the entry identifier.</summary>
    public Guid EntryId => Dto.Id;

    /// <summary>Gets the display name of the entry.</summary>
    public string Name => Dto.Name;

    /// <summary>Gets the display text of the entry kind.</summary>
    public string KindText => EnumText.Kind(Dto.Kind);

    /// <summary>Gets the summary of the entry.</summary>
    public string Summary => Dto.Summary;
}
