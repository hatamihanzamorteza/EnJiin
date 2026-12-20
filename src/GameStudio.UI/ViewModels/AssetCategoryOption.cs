using GameStudio.Domain;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One entry of the asset category filter; a null category means "All".
/// </summary>
/// <param name="Category">The filtered category, or null to show all categories.</param>
/// <param name="DisplayName">The display name of the filter entry.</param>
public sealed record AssetCategoryOption(AssetCategory? Category, string DisplayName);
