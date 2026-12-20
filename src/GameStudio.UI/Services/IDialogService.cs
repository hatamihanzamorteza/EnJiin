using Avalonia.Controls;
using GameStudio.UI.ViewModels;

namespace GameStudio.UI.Services;

/// <summary>
/// Shows modal dialogs. The host wires the owner window once at startup via
/// <see cref="SetOwnerResolver"/>; view models only ever depend on this
/// interface, never on windows themselves.
/// </summary>
public interface IDialogService
{
    /// <summary>Wires the resolver for the window that owns every dialog.</summary>
    /// <param name="ownerResolver">A function returning the owner window.</param>
    void SetOwnerResolver(Func<Window> ownerResolver);

    /// <summary>Shows a confirmation dialog with OK and Cancel buttons.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The message to confirm.</param>
    /// <returns>True when the user confirmed; false otherwise.</returns>
    Task<bool> ConfirmAsync(string title, string message);

    /// <summary>Shows a message dialog with an OK button.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The message to show.</param>
    /// <returns>A task that completes when the dialog is closed.</returns>
    Task ShowMessageAsync(string title, string message);

    /// <summary>
    /// Shows the specified dialog window with the specified view model. The
    /// window is resolved from the service provider; its DataContext is set;
    /// the view model's <see cref="DialogViewModelBase.CloseRequested"/>
    /// event closes the window with the dialog result.
    /// </summary>
    /// <typeparam name="TDialogWindow">The dialog window type.</typeparam>
    /// <typeparam name="TDialogViewModel">The dialog view model type.</typeparam>
    /// <param name="viewModel">The dialog view model to show.</param>
    /// <returns>True when the dialog closed with a positive result; false otherwise.</returns>
    Task<bool> ShowDialogAsync<TDialogWindow, TDialogViewModel>(TDialogViewModel viewModel)
        where TDialogWindow : Window
        where TDialogViewModel : DialogViewModelBase;
}
