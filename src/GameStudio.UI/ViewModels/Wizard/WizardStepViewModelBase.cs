using CommunityToolkit.Mvvm.ComponentModel;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One step of the project creation wizard: a title, an optional validation
/// rule and the reset that restores the defaults.
/// </summary>
public abstract partial class WizardStepViewModelBase : ViewModelBase
{
    /// <summary>Gets the display title of the step.</summary>
    public abstract string StepTitle { get; }

    /// <summary>Gets or sets a value indicating whether this step is the current one.</summary>
    [ObservableProperty]
    private bool _isCurrent;

    /// <summary>Validates the step before moving forward.</summary>
    /// <returns>An error message that blocks the move, or null when the step is valid.</returns>
    public virtual string? Validate()
    {
        return null;
    }

    /// <summary>
    /// Validates the step asynchronously before moving forward; the
    /// default delegates to <see cref="Validate"/>.
    /// </summary>
    /// <returns>An error message that blocks the move, or null when the step is valid.</returns>
    public virtual Task<string?> ValidateAsync()
    {
        return Task.FromResult(Validate());
    }

    /// <summary>
    /// Called every time the step becomes the current one, so it can
    /// load or refresh its data.
    /// </summary>
    /// <returns>A task that completes when the step is ready to show.</returns>
    public virtual Task OnEnteredAsync()
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// Gets the task of the last <see cref="OnEnteredAsync"/> call, so
    /// hosts and tests can await the step's data being ready.
    /// </summary>
    public Task EnteredCompletion { get; internal set; } = Task.CompletedTask;

    /// <summary>Restores the default input values of the step.</summary>
    public virtual void Reset()
    {
    }
}
