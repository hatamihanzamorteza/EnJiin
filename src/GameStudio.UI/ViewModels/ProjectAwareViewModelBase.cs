using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// Base class of the pages that operate on the selected project: loads the
/// project list, keeps the selection in sync with the active project and
/// reloads the project-scoped data whenever the selection changes.
/// </summary>
public abstract partial class ProjectAwareViewModelBase : ViewModelBase, IDisposable
{
    private readonly IActiveProjectService _activeProjectService;
    private readonly IProjectManagementService _projectManagementService;
    private bool _suppressSelectionReload;

    /// <summary>Initializes a new instance of the <see cref="ProjectAwareViewModelBase"/> class.</summary>
    /// <param name="activeProjectService">The active project service.</param>
    /// <param name="projectManagementService">The project management service.</param>
    protected ProjectAwareViewModelBase(IActiveProjectService activeProjectService, IProjectManagementService projectManagementService)
    {
        _activeProjectService = activeProjectService;
        _projectManagementService = projectManagementService;
        activeProjectService.CurrentProjectChanged += OnActiveProjectChanged;
    }

    /// <summary>Gets the projects the user can pick from.</summary>
    [ObservableProperty]
    private IReadOnlyList<ProjectDto> _projects = [];

    /// <summary>Gets or sets the project whose content is shown.</summary>
    [ObservableProperty]
    private ProjectDto? _selectedProject;

    /// <summary>Gets a value indicating whether a project is selected.</summary>
    public bool HasProject => SelectedProject is not null;

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            var projects = await _projectManagementService.ListProjectsAsync(cancellationToken);
            Projects = projects;

            var current = SelectedProject is null ? null : projects.FirstOrDefault(p => p.Id == SelectedProject.Id);
            var target = current ?? projects.FirstOrDefault(p => p.Id == _activeProjectService.CurrentProjectId);

            _suppressSelectionReload = true;
            try
            {
                SelectedProject = target;
            }
            finally
            {
                _suppressSelectionReload = false;
            }

            await LoadProjectDataAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Reloads the project list and the project-scoped data.</summary>
    /// <returns>A command that reloads the page.</returns>
    [RelayCommand]
    private Task RefreshAsync()
    {
        return LoadAsync(CancellationToken.None);
    }

    /// <summary>
    /// Unsubscribes from the active project service; the navigation service
    /// disposes a page when the user navigates away from it.
    /// </summary>
    public void Dispose()
    {
        _activeProjectService.CurrentProjectChanged -= OnActiveProjectChanged;
    }

    /// <summary>Loads the data scoped to <see cref="SelectedProject"/>; called after every selection change.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that completes when the project data is loaded.</returns>
    protected abstract Task LoadProjectDataAsync(CancellationToken cancellationToken);

    /// <summary>Clears the project-scoped data when the selection becomes empty.</summary>
    protected virtual void ClearProjectData()
    {
    }

    partial void OnSelectedProjectChanged(ProjectDto? value)
    {
        OnPropertyChanged(nameof(HasProject));

        if (_suppressSelectionReload)
        {
            return;
        }

        if (value is null)
        {
            ClearProjectData();
            return;
        }

        ViewModelTasks.RunAndSurface(this, () => LoadProjectDataAsync(CancellationToken.None));
    }

    private void OnActiveProjectChanged(object? sender, ProjectDto? project)
    {
        if (project is null)
        {
            SelectedProject = null;
            return;
        }

        if (SelectedProject?.Id == project.Id)
        {
            return;
        }

        SelectedProject = Projects.FirstOrDefault(p => p.Id == project.Id);
    }
}
