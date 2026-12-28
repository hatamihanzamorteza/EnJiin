
namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// The welcome step: what the wizard collects, what is stored where,
/// and that nothing is downloaded without consent.
/// </summary>
public sealed partial class WelcomeStepViewModel : WizardStepViewModelBase
{
    /// <inheritdoc />
    public override string StepTitle => "Welcome";
}
