using CommunityToolkit.Mvvm.ComponentModel;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The first wizard step: the project name, description and target audience.
/// </summary>
public sealed partial class BasicInfoStepViewModel : WizardStepViewModelBase
{
    /// <summary>Gets the display title of the step.</summary>
    public override string StepTitle => "Basic information";

    /// <summary>Gets or sets the project name.</summary>
    [ObservableProperty]
    private string _projectName = string.Empty;

    /// <summary>Gets or sets the project description.</summary>
    [ObservableProperty]
    private string _description = string.Empty;

    /// <summary>Gets or sets the target audience.</summary>
    [ObservableProperty]
    private string _targetAudience = string.Empty;

    /// <inheritdoc />
    public override string? Validate()
    {
        return string.IsNullOrWhiteSpace(ProjectName) ? "Project name is required." : null;
    }

    /// <inheritdoc />
    public override void Reset()
    {
        ProjectName = string.Empty;
        Description = string.Empty;
        TargetAudience = string.Empty;
    }
}
