using Avalonia.Controls;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;

namespace GameStudio.UI.Tests;

/// <summary>
/// Dialog service fake: never touches windows, records every shown dialog,
/// confirmation and message, and returns configurable results.
/// </summary>
internal sealed class FakeDialogService : IDialogService
{
    /// <summary>Gets or sets the value confirmations return; true by default.</summary>
    public bool ConfirmResult { get; set; } = true;

    /// <summary>Gets or sets the value dialogs return; true by default.</summary>
    public bool DialogResult { get; set; } = true;

    /// <summary>Gets a value indicating whether an owner resolver was set.</summary>
    public bool OwnerResolverSet { get; private set; }

    /// <summary>Gets the dialog view models shown, in order.</summary>
    public List<DialogViewModelBase> ShownDialogs { get; } = [];

    /// <summary>Gets the confirmations shown, as title/message pairs.</summary>
    public List<(string Title, string Message)> Confirmations { get; } = [];

    /// <summary>Gets the messages shown, as title/message pairs.</summary>
    public List<(string Title, string Message)> Messages { get; } = [];

    /// <inheritdoc />
    public void SetOwnerResolver(Func<Window> ownerResolver)
    {
        ArgumentNullException.ThrowIfNull(ownerResolver);

        OwnerResolverSet = true;
    }

    /// <inheritdoc />
    public Task<bool> ConfirmAsync(string title, string message)
    {
        Confirmations.Add((title, message));

        return Task.FromResult(ConfirmResult);
    }

    /// <inheritdoc />
    public Task ShowMessageAsync(string title, string message)
    {
        Messages.Add((title, message));

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<bool> ShowDialogAsync<TDialogWindow, TDialogViewModel>(TDialogViewModel viewModel)
        where TDialogWindow : Window
        where TDialogViewModel : DialogViewModelBase
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        ShownDialogs.Add(viewModel);

        return Task.FromResult(DialogResult);
    }
}
