using CommunityToolkit.Mvvm.ComponentModel;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The fifth wizard step: a read-only summary of the collected answers,
/// refreshed whenever the step becomes current.
/// </summary>
public sealed partial class ReviewStepViewModel : WizardStepViewModelBase
{
    private readonly BasicInfoStepViewModel _basicInfo;
    private readonly GameScaleStepViewModel _gameScale;
    private readonly GameTypeStepViewModel _gameType;
    private readonly TechnicalStepViewModel _technical;

    /// <summary>Initializes a new instance of the <see cref="ReviewStepViewModel"/> class.</summary>
    /// <param name="basicInfo">The basic information step.</param>
    /// <param name="gameScale">The game scale step.</param>
    /// <param name="gameType">The game type step.</param>
    /// <param name="technical">The technical choices step.</param>
    public ReviewStepViewModel(
        BasicInfoStepViewModel basicInfo,
        GameScaleStepViewModel gameScale,
        GameTypeStepViewModel gameType,
        TechnicalStepViewModel technical)
    {
        _basicInfo = basicInfo;
        _gameScale = gameScale;
        _gameType = gameType;
        _technical = technical;
    }

    /// <summary>Gets the display title of the step.</summary>
    public override string StepTitle => "Review";

    /// <summary>Gets or sets the summary of the project name.</summary>
    [ObservableProperty]
    private string _summaryName = string.Empty;

    /// <summary>Gets or sets the summary of genre, scale and perspective.</summary>
    [ObservableProperty]
    private string _summaryProfile = string.Empty;

    /// <summary>Gets or sets the summary of the technical choices.</summary>
    [ObservableProperty]
    private string _summaryTechnical = string.Empty;

    /// <summary>Gets or sets the summary of the target audience.</summary>
    [ObservableProperty]
    private string _summaryAudience = string.Empty;

    /// <summary>Rebuilds the summary strings from the other steps.</summary>
    public void Refresh()
    {
        SummaryName = _basicInfo.ProjectName.Trim();

        SummaryProfile = string.Join(
            " · ",
            EnumText.Genre(_gameType.SelectedGenre),
            EnumText.Scale(_gameScale.SelectedScale),
            EnumText.Perspective(_gameType.SelectedPerspective));

        var technicalLines = new[]
        {
            $"Engine: {EnumText.Engine(_technical.SelectedEngine)}",
            $"Multiplayer: {EnumText.Multiplayer(_technical.SelectedMultiplayer)}",
            $"Platforms: {string.Join(", ", _technical.SelectedPlatforms.Select(EnumText.PlatformName))}",
            $"Target performance: {FormatOptional(_technical.TargetPerformance.Trim())}",
        };
        SummaryTechnical = string.Join(Environment.NewLine, technicalLines);

        SummaryAudience = FormatOptional(_basicInfo.TargetAudience.Trim());
    }

    private static string FormatOptional(string value)
    {
        return value.Length == 0 ? "Not specified" : value;
    }
}
