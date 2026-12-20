using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The New project wizard: five steps collected into a
/// <see cref="CreateProjectCommand"/>. On success the created project and
/// its generated files are exposed through <see cref="Result"/> before the
/// dialog closes.
/// </summary>
public sealed partial class ProjectWizardViewModel : DialogViewModelBase
{
    private readonly IProjectManagementService _projectManagementService;

    /// <summary>Initializes a new instance of the <see cref="ProjectWizardViewModel"/> class.</summary>
    /// <param name="projectManagementService">The project management service.</param>
    /// <param name="basicInfo">The basic information step.</param>
    /// <param name="gameScale">The game scale step.</param>
    /// <param name="gameType">The game type step.</param>
    /// <param name="technical">The technical choices step.</param>
    public ProjectWizardViewModel(
        IProjectManagementService projectManagementService,
        BasicInfoStepViewModel basicInfo,
        GameScaleStepViewModel gameScale,
        GameTypeStepViewModel gameType,
        TechnicalStepViewModel technical)
    {
        _projectManagementService = projectManagementService;
        BasicInfo = basicInfo;
        ScaleStep = gameScale;
        GameType = gameType;
        Technical = technical;
        Review = new ReviewStepViewModel(basicInfo, gameScale, gameType, technical);
        Steps = [basicInfo, gameScale, gameType, technical, Review];
        _currentStep = basicInfo;
        GoToStep(0);
    }

    /// <summary>Gets the dialog title.</summary>
    public override string Title => "New project";

    /// <summary>Gets the basic information step.</summary>
    public BasicInfoStepViewModel BasicInfo { get; }

    /// <summary>Gets the game scale step.</summary>
    public GameScaleStepViewModel ScaleStep { get; }

    /// <summary>Gets the game type step.</summary>
    public GameTypeStepViewModel GameType { get; }

    /// <summary>Gets the technical choices step.</summary>
    public TechnicalStepViewModel Technical { get; }

    /// <summary>Gets the review step.</summary>
    public ReviewStepViewModel Review { get; }

    /// <summary>Gets the wizard steps in display order.</summary>
    public IReadOnlyList<WizardStepViewModelBase> Steps { get; }

    /// <summary>Gets or sets the step that is currently shown.</summary>
    [ObservableProperty]
    private WizardStepViewModelBase _currentStep;

    /// <summary>Gets or sets the index of the current step.</summary>
    [ObservableProperty]
    private int _currentIndex;

    /// <summary>Gets or sets the files generated for the created project.</summary>
    [ObservableProperty]
    private IReadOnlyList<GeneratedFileDto> _generatedFiles = [];

    /// <summary>Gets or sets the outcome of a successful creation.</summary>
    [ObservableProperty]
    private CreatedProjectResult? _result;

    /// <summary>Gets a value indicating whether the last step is shown, where Next becomes Finish.</summary>
    public bool IsLastStep => CurrentIndex == Steps.Count - 1;

    /// <summary>Gets a value indicating whether a previous step exists.</summary>
    public bool CanGoBack => CurrentIndex > 0;

    /// <summary>Gets a value indicating whether a next step exists.</summary>
    public bool CanGoNext => CurrentIndex < Steps.Count - 1;

    /// <summary>Gets the progress display text, for example "Step 2 of 5".</summary>
    public string StepProgress => $"Step {CurrentIndex + 1} of {Steps.Count}";

    /// <summary>Moves to the next step; on the last step this finishes the wizard.</summary>
    /// <returns>A command that advances or finishes the wizard.</returns>
    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync()
    {
        var error = CurrentStep.Validate();
        if (error is not null)
        {
            StatusMessage = error;
            return;
        }

        if (IsLastStep)
        {
            await FinishAsync();
            return;
        }

        GoToStep(CurrentIndex + 1);
    }

    /// <summary>Moves back to the previous step.</summary>
    /// <returns>A command that moves back.</returns>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        GoToStep(CurrentIndex - 1);
    }

    /// <summary>Creates the project from the collected answers and closes the dialog.</summary>
    /// <returns>A command that finishes the wizard.</returns>
    [RelayCommand]
    private async Task FinishAsync()
    {
        var error = CurrentStep.Validate();
        if (error is not null)
        {
            StatusMessage = error;
            return;
        }

        IsBusy = true;
        try
        {
            var command = BuildCommand();
            var result = await _projectManagementService.CreateProjectAsync(command, CancellationToken.None);
            if (result.IsSuccess)
            {
                Result = result.Value;
                GeneratedFiles = result.Value.GeneratedFiles;
                Close(true);
            }
            else
            {
                Fail(result);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Closes the wizard without creating anything.</summary>
    /// <returns>A command that cancels the wizard.</returns>
    [RelayCommand]
    private void Cancel()
    {
        Close(false);
    }

    /// <summary>Restores the wizard to its initial state before it is shown again.</summary>
    public void Reset()
    {
        foreach (var step in Steps)
        {
            step.Reset();
        }

        Result = null;
        GeneratedFiles = [];
        GoToStep(0);
    }

    /// <summary>
    /// Builds the creation command from the steps. The wizard collects no
    /// visual style, so <see cref="VisualStyle.Other"/> is used as the
    /// documented default; the development complexity is derived from the
    /// selected scale.
    /// </summary>
    /// <returns>The command for <see cref="IProjectManagementService.CreateProjectAsync"/>.</returns>
    private CreateProjectCommand BuildCommand()
    {
        return new CreateProjectCommand(
            BasicInfo.ProjectName.Trim(),
            BasicInfo.Description.Trim(),
            BasicInfo.TargetAudience.Trim(),
            GameType.SelectedGenre,
            ScaleStep.SelectedScale,
            Technical.SelectedEngine,
            GameType.SelectedPerspective,
            Technical.SelectedMultiplayer,
            MapComplexity(ScaleStep.SelectedScale),
            VisualStyle.Other,
            Technical.TargetPerformance.Trim(),
            Technical.SelectedPlatforms);
    }

    private static DevelopmentComplexity MapComplexity(GameScale scale)
    {
        return scale switch
        {
            GameScale.SmallIndie => DevelopmentComplexity.Low,
            GameScale.Medium => DevelopmentComplexity.Medium,
            GameScale.Large => DevelopmentComplexity.High,
            _ => DevelopmentComplexity.VeryHigh,
        };
    }

    private void GoToStep(int index)
    {
        CurrentIndex = index;
        for (var i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsCurrent = i == index;
        }

        if (Steps[index] is ReviewStepViewModel review)
        {
            review.Refresh();
        }

        CurrentStep = Steps[index];
        StatusMessage = string.Empty;
    }

    partial void OnCurrentIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(StepProgress));
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
    }
}
