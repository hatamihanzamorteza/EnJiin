using GameStudio.Domain;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One tab of the world page's kind filter.
/// </summary>
/// <param name="Kind">The world entry kind of the tab.</param>
/// <param name="DisplayName">The display name of the tab, for example "Locations".</param>
public sealed record WorldKindTab(WorldEntryKind Kind, string DisplayName);
