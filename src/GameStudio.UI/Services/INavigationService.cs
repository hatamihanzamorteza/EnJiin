using GameStudio.UI.ViewModels;

namespace GameStudio.UI.Services;

/// <summary>
/// Navigates the application shell between pages by resolving page view
/// models from the service provider.
/// </summary>
public interface INavigationService
{
    /// <summary>Gets the page view model that is currently displayed.</summary>
    ViewModelBase? Current { get; }

    /// <summary> Raised after <see cref="Current"/> changed.</summary>
    event EventHandler<ViewModelBase>? CurrentChanged;

    /// <summary>Navigates to the page of the specified view model type.</summary>
    /// <typeparam name="TViewModel">The page view model type.</typeparam>
    void NavigateTo<TViewModel>() where TViewModel : ViewModelBase;

    /// <summary>Navigates to the page of the specified view model type.</summary>
    /// <param name="viewModelType">The page view model type; must derive from <see cref="ViewModelBase"/>.</param>
    void NavigateTo(Type viewModelType);
}
