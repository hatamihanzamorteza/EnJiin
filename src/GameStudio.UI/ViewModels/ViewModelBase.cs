using CommunityToolkit.Mvvm.ComponentModel;
using GameStudio.SharedKernel;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The base class of every view model: a page title, a busy flag, a status
/// message and the optional asynchronous load hook of a page. Failures are
/// surfaced through <see cref="StatusMessage"/>, never through exceptions.
/// </summary>
public abstract partial class ViewModelBase : ObservableObject
{
    /// <summary>Gets the page header of the view model.</summary>
    public virtual string Title => string.Empty;

    /// <summary>Gets or sets a value indicating whether a load or command is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Gets or sets the human-readable status or error message of the page.</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Loads or refreshes the data of the page.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the load finished.</returns>
    public virtual Task LoadAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /// <summary>Surfaces the first error of a failed result in <see cref="StatusMessage"/>.</summary>
    /// <param name="result">The failed result; a success clears nothing and is ignored.</param>
    protected void Fail(Result result)
    {
        StatusMessage = FormatFirstError(result.Errors);
    }

    /// <summary>Surfaces the first error of a failed result in <see cref="StatusMessage"/>.</summary>
    /// <typeparam name="T">The type of the value the result produces.</typeparam>
    /// <param name="result">The failed result; a success is ignored.</param>
    protected void Fail<T>(Result<T> result)
    {
        StatusMessage = FormatFirstError(result.Errors);
    }

    private static string FormatFirstError(IReadOnlyList<Error> errors)
    {
        var error = errors.Count > 0 ? errors[0] : null;
        return error is null ? "The operation failed." : $"{error.Code}: {error.Description}";
    }
}
