namespace GameStudio.UI.ViewModels;

/// <summary>
/// One entry of the shell navigation sidebar.
/// </summary>
/// <param name="Title">The display title of the navigation entry.</param>
/// <param name="ViewModelType">The type of the page view model the entry navigates to.</param>
/// <param name="IsPrimary">A value indicating whether the entry is a primary destination.</param>
public sealed record NavItem(string Title, Type ViewModelType, bool IsPrimary);
