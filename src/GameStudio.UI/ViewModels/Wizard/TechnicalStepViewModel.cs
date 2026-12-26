using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GameStudio.Domain;
using GamePlatform = GameStudio.Domain.Platform;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The fourth wizard step: the engine, the multiplayer arrangement, the
/// target platforms and the performance target.
/// </summary>
public sealed partial class TechnicalStepViewModel : WizardStepViewModelBase
{
    /// <summary>Initializes a new instance of the <see cref="TechnicalStepViewModel"/> class.</summary>
    public TechnicalStepViewModel()
    {
        _selectedEngineOption = EngineOptions.First(option => option.Value == GameEngine.Unity);
        _selectedMultiplayerOption = MultiplayerOptions.First(option => option.Value == MultiplayerMode.None);
    }

    /// <summary>Gets the display title of the step.</summary>
    public override string StepTitle => "Technical choices";

    /// <summary>Gets the selectable engine options.</summary>
    public IReadOnlyList<EnumOption<GameEngine>> EngineOptions { get; } = EnumText.EngineOptions;

    /// <summary>Gets the selectable multiplayer options.</summary>
    public IReadOnlyList<EnumOption<MultiplayerMode>> MultiplayerOptions { get; } = EnumText.MultiplayerOptions;

    /// <summary>Gets the target platforms; Windows is preselected.</summary>
    public ObservableCollection<PlatformOption> Platforms { get; } =
        [.. Enum.GetValues<GamePlatform>().Select(platform => new PlatformOption(platform, EnumText.PlatformName(platform), platform == GamePlatform.Windows))];

    /// <summary>Gets or sets the selected engine option.</summary>
    [ObservableProperty]
    private EnumOption<GameEngine>? _selectedEngineOption;

    /// <summary>Gets or sets the selected multiplayer option.</summary>
    [ObservableProperty]
    private EnumOption<MultiplayerMode>? _selectedMultiplayerOption;

    /// <summary>Gets or sets the performance target.</summary>
    [ObservableProperty]
    private string _targetPerformance = string.Empty;

    /// <summary>Gets the selected engine.</summary>
    public GameEngine SelectedEngine => SelectedEngineOption?.Value ?? GameEngine.Unity;

    /// <summary>Gets the selected multiplayer arrangement.</summary>
    public MultiplayerMode SelectedMultiplayer => SelectedMultiplayerOption?.Value ?? MultiplayerMode.None;

    /// <summary>Gets the selected target platforms.</summary>
    public IReadOnlyList<GamePlatform> SelectedPlatforms => [.. Platforms.Where(platform => platform.IsSelected).Select(platform => platform.Platform)];

    /// <inheritdoc />
    public override string? Validate()
    {
        return SelectedPlatforms.Count == 0 ? "Select at least one target platform." : null;
    }

    /// <inheritdoc />
    public override void Reset()
    {
        SelectedEngineOption = EngineOptions.First(option => option.Value == GameEngine.Unity);
        SelectedMultiplayerOption = MultiplayerOptions.First(option => option.Value == MultiplayerMode.None);
        TargetPerformance = string.Empty;
        foreach (var platform in Platforms)
        {
            platform.IsSelected = platform.Platform == GamePlatform.Windows;
        }
    }
}
