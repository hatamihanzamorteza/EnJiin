using CommunityToolkit.Mvvm.Input;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The view model of the confirmation dialog shown by
/// <see cref="GameStudio.UI.Services.IDialogService.ConfirmAsync"/>.
/// </summary>
public sealed partial class ConfirmDialogViewModel : DialogViewModelBase
{
    private readonly string _title;

    /// <summary>Initializes a new instance of the <see cref="ConfirmDialogViewModel"/> class.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The message to confirm.</param>
    public ConfirmDialogViewModel(string title, string message)
    {
        _title = title;
        Message = message;
    }

    /// <summary>Gets the dialog title.</summary>
    public override string Title => _title;

    /// <summary>Gets the message to confirm.</summary>
    public string Message { get; }

    /// <summary>Confirms the operation.</summary>
    /// <returns>A command that closes the dialog with true.</returns>
    [RelayCommand]
    private void Confirm()
    {
        Close(true);
    }

    /// <summary>Cancels the operation.</summary>
    /// <returns>A command that closes the dialog with false.</returns>
    [RelayCommand]
    private void Cancel()
    {
        Close(false);
    }
}
