using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.SharedKernel;
using GameStudio.UI.Services;
using GameStudio.UI.Views;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The projects page: the project cards, the creation wizard and the
/// per-project actions.
/// </summary>
public sealed partial class ProjectsViewModel : ViewModelBase
{
    private readonly IProjectManagementService _projectManagementService;
    private readonly IDocumentationService _documentationService;
    private readonly IDialogService _dialogService;
    private readonly IActiveProjectService _activeProjectService;
    private readonly INavigationService _navigationService;
    private readonly ProjectWizardViewModel _wizardViewModel;

    /// <summary>Initializes a new instance of the <see cref="ProjectsViewModel"/> class.</summary>
    /// <param name="projectManagementService">The project management service.</param>
    /// <param name="documentationService">The documentation service.</param>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="activeProjectService">The active project service.</param>
    /// <param name="navigationService">The navigation service used by the open action.</param>
    /// <param name="wizardViewModel">The view model of the creation wizard dialog.</param>
    public ProjectsViewModel(
        IProjectManagementService projectManagementService,
        IDocumentationService documentationService,
        IDialogService dialogService,
        IActiveProjectService activeProjectService,
        INavigationService navigationService,
        ProjectWizardViewModel wizardViewModel)
    {
        _projectManagementService = projectManagementService;
        _documentationService = documentationService;
        _dialogService = dialogService;
        _activeProjectService = activeProjectService;
        _navigationService = navigationService;
        _wizardViewModel = wizardViewModel;
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Projects";

    /// <summary>Gets the project cards.</summary>
    public ObservableCollection<ProjectListItem> Projects { get; } = [];

    /// <summary>Gets a value indicating whether any project exists.</summary>
    public bool HasProjects => Projects.Count > 0;

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            var projects = await _projectManagementService.ListProjectsAsync(cancellationToken);
            Projects.Clear();
            foreach (var project in projects)
            {
                Projects.Add(new ProjectListItem(project));
            }

            OnPropertyChanged(nameof(HasProjects));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Reloads the project list.</summary>
    /// <returns>A command that reloads the page.</returns>
    [RelayCommand]
    private Task RefreshAsync()
    {
        return LoadAsync(CancellationToken.None);
    }

    /// <summary>Opens the New project wizard; a completed wizard reloads the list.</summary>
    /// <returns>A command that opens the wizard.</returns>
    [RelayCommand]
    private async Task NewProjectAsync()
    {
        _wizardViewModel.Reset();
        var created = await _dialogService.ShowDialogAsync<ProjectWizardDialog, ProjectWizardViewModel>(_wizardViewModel);
        if (!created)
        {
            return;
        }

        if (_wizardViewModel.Result is { } result)
        {
            StatusMessage = $"Project '{result.Project.Name}' created with {result.GeneratedFiles.Count} generated files.";
        }

        await LoadAsync(CancellationToken.None);
    }

    /// <summary>Regenerates the project structure documentation of a project.</summary>
    /// <param name="projectId">The identifier of the project.</param>
    /// <returns>A command that regenerates the documentation.</returns>
    [RelayCommand]
    private async Task RegenerateDocumentationAsync(Guid projectId)
    {
        IsBusy = true;
        try
        {
            var result = await _documentationService.RegenerateProjectStructureAsync(projectId, CancellationToken.None);
            if (result.IsSuccess)
            {
                StatusMessage = $"Regenerated {result.Value.Count} documentation files.";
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

    /// <summary>Archives a project after confirmation, then reloads the list.</summary>
    /// <param name="projectId">The identifier of the project.</param>
    /// <returns>A command that archives the project.</returns>
    [RelayCommand]
    private async Task ArchiveProjectAsync(Guid projectId)
    {
        var project = Projects.FirstOrDefault(p => p.ProjectId == projectId);
        var name = project?.Name ?? "this project";
        var confirmed = await _dialogService.ConfirmAsync(
            "Archive project",
            $"Archive '{name}'? It is hidden from the workspace but not deleted.");
        if (!confirmed)
        {
            return;
        }

        var result = await _projectManagementService.ArchiveProjectAsync(projectId, CancellationToken.None);
        if (result.IsSuccess)
        {
            StatusMessage = string.Empty;
            await LoadAsync(CancellationToken.None);
        }
        else
        {
            Fail(result);
        }
    }

    /// <summary>Opens a project and shows its documentation page.</summary>
    /// <param name="projectId">The identifier of the project.</param>
    /// <returns>A command that opens the project.</returns>
    [RelayCommand]
    private void OpenProject(Guid projectId)
    {
        var project = Projects.FirstOrDefault(p => p.ProjectId == projectId);
        if (project is null)
        {
            return;
        }

        _activeProjectService.Set(project.Dto);
        _navigationService.NavigateTo<DocumentationViewModel>();
    }
}
