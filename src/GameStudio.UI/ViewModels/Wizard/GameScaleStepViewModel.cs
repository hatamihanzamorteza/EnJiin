using CommunityToolkit.Mvvm.ComponentModel;
using GameStudio.Domain;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The second wizard step: the production scale with a one-line description
/// per option.
/// </summary>
public sealed partial class GameScaleStepViewModel : WizardStepViewModelBase
{
    /// <summary>Initializes a new instance of the <see cref="GameScaleStepViewModel"/> class.</summary>
    public GameScaleStepViewModel()
    {
        _selectedScaleOption = ScaleOptions[0];
    }

    /// <summary>Gets the display title of the step.</summary>
    public override string StepTitle => "Game scale";

    /// <summary>Gets the selectable scale options with their descriptions.</summary>
    public IReadOnlyList<ScaleOption> ScaleOptions { get; } =
        [.. Enum.GetValues<GameScale>().Select(scale => new ScaleOption(scale, EnumText.Scale(scale), EnumText.ScaleDescription(scale)))];

    /// <summary>Gets or sets the selected scale option.</summary>
    [ObservableProperty]
    private ScaleOption? _selectedScaleOption;

    /// <summary>Gets the selected scale.</summary>
    public GameScale SelectedScale => SelectedScaleOption?.Scale ?? GameScale.SmallIndie;

    /// <inheritdoc />
    public override void Reset()
    {
        SelectedScaleOption = ScaleOptions[0];
    }
}
