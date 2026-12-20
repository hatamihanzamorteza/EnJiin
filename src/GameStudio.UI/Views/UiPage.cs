using Avalonia.Controls;
using GameStudio.UI.ViewModels;

namespace GameStudio.UI.Views;

/// <summary>
/// Loads the DataContext view model of a page view when it arrives, so a
/// page also loads when it is shown outside the shell navigation flow. A
/// page that is already loading is left alone.
/// </summary>
internal static class UiPage
{
    /// <summary>Starts the load of the view model bound to the specified page view.</summary>
    /// <param name="view">The page view whose DataContext is loaded.</param>
    public static void LoadViewModel(UserControl view)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (view.DataContext is ViewModelBase viewModel && !viewModel.IsBusy)
        {
            ViewModelTasks.RunAndSurface(viewModel, () => viewModel.LoadAsync(CancellationToken.None));
        }
    }
}
