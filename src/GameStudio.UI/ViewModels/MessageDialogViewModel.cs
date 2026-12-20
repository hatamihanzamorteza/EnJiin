using CommunityToolkit.Mvvm.Input;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The view model of the message dialog shown by
/// <see cref="GameStudio.UI.Services.IDialogService.ShowMessageAsync"/>.
/// </summary>
public sealed partial class MessageDialogViewModel : DialogViewModelBase
{
    private readonly string _title;

    /// <summary>Initializes a new instance of the <see cref="MessageDialogViewModel"/> class.</summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="message">The message to show.</param>
    public MessageDialogViewModel(string title, string message)
    {
        _title = title;
        Message = message;
    }

    /// <summary>Gets the dialog title.</summary>
    public override string Title => _title;

    /// <summary>Gets the message to show.</summary>
    public string Message { get; }

    /// <summary>Acknowledges the message.</summary>
    /// <returns>A command that closes the dialog.</returns>
    [RelayCommand]
    private void Ok()
    {
        Close(true);
    }
}
