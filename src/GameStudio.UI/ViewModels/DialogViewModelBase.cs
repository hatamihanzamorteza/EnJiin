namespace GameStudio.UI.ViewModels;

/// <summary>
/// The base class of dialog view models. The dialog service shows the window,
/// sets this view model as its DataContext and closes the window when
/// <see cref="Close"/> raises <see cref="CloseRequested"/>.
/// </summary>
public abstract partial class DialogViewModelBase : ViewModelBase
{
    /// <summary>Gets the result the dialog closed with.</summary>
    public bool DialogResult { get; private set; }

    /// <summary>Raised when the view model requests the owning dialog to close.</summary>
    public event EventHandler<bool>? CloseRequested;

    /// <summary>Requests the owning dialog to close with the specified result.</summary>
    /// <param name="result">The dialog result to close with.</param>
    protected void Close(bool result)
    {
        DialogResult = result;
        CloseRequested?.Invoke(this, result);
    }
}
