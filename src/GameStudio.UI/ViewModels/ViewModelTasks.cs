namespace GameStudio.UI.ViewModels;

/// <summary>
/// Runs view model operations that are started by UI events (navigation,
/// selection changes). Every exception is observed and surfaced in the
/// owning view model's status message so a failing load never crashes the
/// application.
/// </summary>
internal static class ViewModelTasks
{
    /// <summary>Runs the operation, surfacing failures in the owner's status message.</summary>
    /// <param name="owner">The view model whose status message receives failures.</param>
    /// <param name="operation">The operation to run.</param>
    public static async void RunAndSurface(ViewModelBase owner, Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(operation);

        try
        {
            await operation();
        }
        catch (OperationCanceledException)
        {
            // Cancellation is not an error; leave the status untouched.
        }
        catch (Exception ex)
        {
            owner.StatusMessage = ex.Message;
        }
    }
}
