using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;
using GameStudio.UI.ViewModels;
using Xunit;
using GamePlatform = GameStudio.Domain.Platform;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the project wizard: step navigation, validation, the built
/// creation command and the failure path.
/// </summary>
public sealed class ProjectWizardViewModelTests
{
    [Fact]
    public async Task Next_FromInvalidFirstStep_Blocks()
    {
        FakeProjectManagementService projectService = new();
        ProjectWizardViewModel wizard = CreateWizard(projectService);
        wizard.BasicInfo.ProjectName = "   ";

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(0, wizard.CurrentIndex);
        Assert.Contains("Project name is required", wizard.StatusMessage);
        Assert.Equal(0, projectService.CreateCallCount);
    }

    [Fact]
    public async Task Next_AdvancesThroughAllFiveSteps()
    {
        FakeProjectManagementService projectService = new();
        ProjectWizardViewModel wizard = CreateWizard(projectService);
        wizard.BasicInfo.ProjectName = "My Game";

        Assert.Equal(5, wizard.Steps.Count);
        Assert.Equal(0, wizard.CurrentIndex);

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(1, wizard.CurrentIndex);

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(2, wizard.CurrentIndex);

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(3, wizard.CurrentIndex);

        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(4, wizard.CurrentIndex);

        Assert.True(wizard.IsLastStep);
        Assert.False(wizard.CanGoNext);
        Assert.Equal("Step 5 of 5", wizard.StepProgress);
        Assert.Equal("My Game", wizard.Review.SummaryName);
        Assert.Equal(0, projectService.CreateCallCount);
    }

    [Fact]
    public async Task Next_WithoutSelectedPlatforms_Blocks()
    {
        FakeProjectManagementService projectService = new();
        ProjectWizardViewModel wizard = CreateWizard(projectService);
        wizard.BasicInfo.ProjectName = "My Game";

        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(3, wizard.CurrentIndex);

        foreach (PlatformOption platform in wizard.Technical.Platforms)
        {
            platform.IsSelected = false;
        }

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(3, wizard.CurrentIndex);
        Assert.Contains("platform", wizard.StatusMessage);
        Assert.Equal(0, projectService.CreateCallCount);
    }

    [Fact]
    public async Task Back_DecrementsIndex()
    {
        FakeProjectManagementService projectService = new();
        ProjectWizardViewModel wizard = CreateWizard(projectService);
        wizard.BasicInfo.ProjectName = "My Game";

        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(2, wizard.CurrentIndex);
        Assert.True(wizard.CanGoBack);

        wizard.BackCommand.Execute(null);

        Assert.Equal(1, wizard.CurrentIndex);
        wizard.BackCommand.Execute(null);
        Assert.Equal(0, wizard.CurrentIndex);
        Assert.False(wizard.CanGoBack);
    }

    [Fact]
    public async Task Finish_BuildsCommandFromStepsAndCallsService()
    {
        FakeProjectManagementService projectService = new();
        ProjectWizardViewModel wizard = CreateWizard(projectService);

        // Step 1: basic information.
        wizard.BasicInfo.ProjectName = "  My Game  ";
        wizard.BasicInfo.Description = "A dark fantasy RPG.";
        wizard.BasicInfo.TargetAudience = "Teenagers";

        // Step 2: game scale.
        wizard.ScaleStep.SelectedScaleOption =
            wizard.ScaleStep.ScaleOptions.First(option => option.Scale == GameScale.Medium);

        // Step 3: genre and perspective.
        wizard.GameType.SelectedGenreOption =
            wizard.GameType.GenreOptions.First(option => option.Value == GameGenre.Horror);
        wizard.GameType.SelectedPerspectiveOption =
            wizard.GameType.PerspectiveOptions.First(option => option.Value == CameraPerspective.FirstPerson);

        // Step 4: technical choices.
        wizard.Technical.SelectedEngineOption =
            wizard.Technical.EngineOptions.First(option => option.Value == GameEngine.Godot);
        wizard.Technical.SelectedMultiplayerOption =
            wizard.Technical.MultiplayerOptions.First(option => option.Value == MultiplayerMode.Cooperative);
        wizard.Technical.TargetPerformance = " 1080p at 60 FPS ";
        foreach (PlatformOption platform in wizard.Technical.Platforms)
        {
            platform.IsSelected = false;
        }

        wizard.Technical.Platforms.First(option => option.Platform == GamePlatform.Linux).IsSelected = true;
        wizard.Technical.Platforms.First(option => option.Platform == GamePlatform.Mobile).IsSelected = true;

        // Advance to the review step and finish, as the view does.
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(4, wizard.CurrentIndex);

        bool? closeResult = null;
        wizard.CloseRequested += (_, result) => closeResult = result;

        await wizard.FinishCommand.ExecuteAsync(null);

        CreateProjectCommand? command = projectService.ReceivedCreateCommand;
        Assert.NotNull(command);
        Assert.Equal(1, projectService.CreateCallCount);
        Assert.Equal("My Game", command.Name);
        Assert.Equal("A dark fantasy RPG.", command.Description);
        Assert.Equal("Teenagers", command.TargetAudience);
        Assert.Equal(GameGenre.Horror, command.Genre);
        Assert.Equal(GameScale.Medium, command.Scale);
        Assert.Equal(GameEngine.Godot, command.Engine);
        Assert.Equal(CameraPerspective.FirstPerson, command.Perspective);
        Assert.Equal(MultiplayerMode.Cooperative, command.Multiplayer);
        Assert.Equal(DevelopmentComplexity.Medium, command.Complexity);
        Assert.Equal(VisualStyle.Other, command.VisualStyle);
        Assert.Equal("1080p at 60 FPS", command.TargetPerformance);
        Assert.Equal(new[] { GamePlatform.Linux, GamePlatform.Mobile }, command.TargetPlatforms);

        Assert.NotNull(wizard.Result);
        Assert.Equal("My Game", wizard.Result.Project.Name);
        Assert.Single(wizard.GeneratedFiles);
        Assert.True(closeResult);
        Assert.True(wizard.DialogResult);
    }

    [Fact]
    public async Task Finish_WithServiceFailure_ShowsErrorAndStaysOpen()
    {
        Error failure = new("Project.NameRequired", "The project name is required.");
        FakeProjectManagementService projectService = new(failure);
        ProjectWizardViewModel wizard = CreateWizard(projectService);
        wizard.BasicInfo.ProjectName = "My Game";

        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.NextCommand.ExecuteAsync(null);

        bool closeRequested = false;
        wizard.CloseRequested += (_, _) => closeRequested = true;

        await wizard.FinishCommand.ExecuteAsync(null);

        Assert.False(closeRequested);
        Assert.Contains("Project.NameRequired", wizard.StatusMessage);
        Assert.Null(wizard.Result);
        Assert.False(wizard.IsBusy);
    }

    private static ProjectWizardViewModel CreateWizard(FakeProjectManagementService projectService)
    {
        return new ProjectWizardViewModel(
            projectService,
            new BasicInfoStepViewModel(),
            new GameScaleStepViewModel(),
            new GameTypeStepViewModel(),
            new TechnicalStepViewModel());
    }
}
