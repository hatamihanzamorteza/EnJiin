using GameStudio.Domain;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One selectable row of the game scale wizard step: a scale with its display
/// name and one-line description.
/// </summary>
/// <param name="Scale">The scale value.</param>
/// <param name="DisplayName">The display name of the scale.</param>
/// <param name="Description">The one-line description of the scale.</param>
public sealed record ScaleOption(GameScale Scale, string DisplayName, string Description);
