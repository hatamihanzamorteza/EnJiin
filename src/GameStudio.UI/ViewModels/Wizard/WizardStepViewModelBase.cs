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

    /// <summary>Restores the default input values of the step.</summary>
    public virtual void Reset()
    {
    }
}
