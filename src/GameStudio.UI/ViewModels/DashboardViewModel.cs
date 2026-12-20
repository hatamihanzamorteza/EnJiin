using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The dashboard page: totals across all projects and the recently modified
/// projects.
/// </summary>
public sealed partial class DashboardViewModel : ViewModelBase
{
    private const int RecentProjectCount = 5;

    private readonly IProjectManagementService _projectManagementService;
    private readonly ICharacterManagementService _characterManagementService;
    private readonly IAssetManagementService _assetManagementService;
    private readonly INavigationService _navigationService;

    /// <summary>Initializes a new instance of the <see cref="DashboardViewModel"/> class.</summary>
    /// <param name="projectManagementService">The project management service.</param>
    /// <param name="characterManagementService">The character management service.</param>
    /// <param name="assetManagementService">The asset management service.</param>
    /// <param name="navigationService">The navigation service used by the New project action.</param>
    public DashboardViewModel(
        IProjectManagementService projectManagementService,
        ICharacterManagementService characterManagementService,
        IAssetManagementService assetManagementService,
        INavigationService navigationService)
    {
        _projectManagementService = projectManagementService;
        _characterManagementService = characterManagementService;
        _assetManagementService = assetManagementService;
        _navigationService = navigationService;
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Dashboard";

    /// <summary>Gets or sets the number of live projects.</summary>
    [ObservableProperty]
    private int _projectCount;

    /// <summary>Gets or sets the number of characters across all projects.</summary>
    [ObservableProperty]
    private int _characterCount;

    /// <summary>Gets or sets the number of assets across all projects.</summary>
    [ObservableProperty]
    private int _assetCount;

    /// <summary>Gets or sets the projects modified last, newest first.</summary>
    [ObservableProperty]
    private IReadOnlyList<ProjectDto> _recentProjects = [];

    /// <summary>Gets a value indicating whether any project exists.</summary>
    public bool HasProjects => RecentProjects.Count > 0;

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            var projects = await _projectManagementService.ListProjectsAsync(cancellationToken);
            ProjectCount = projects.Count;
            RecentProjects = [.. projects.OrderByDescending(p => p.ModifiedUtc).Take(RecentProjectCount)];
            OnPropertyChanged(nameof(HasProjects));

            var characterCount = 0;
            var assetCount = 0;
            foreach (var project in projects)
            {
                var characters = await _characterManagementService.ListCharactersAsync(project.Id, cancellationToken);
                characterCount += characters.Count;

                var assets = await _assetManagementService.ListAssetsAsync(project.Id, null, cancellationToken);
                assetCount += assets.Count;
            }

            CharacterCount = characterCount;
            AssetCount = assetCount;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Reloads the dashboard statistics.</summary>
    /// <returns>A command that reloads the page.</returns>
    [RelayCommand]
    private Task RefreshAsync()
    {
        return LoadAsync(CancellationToken.None);
    }

    /// <summary>Opens the projects page, which hosts the New project wizard.</summary>
    /// <returns>A command that navigates to the projects page.</returns>
    [RelayCommand]
    private void NewProject()
    {
        _navigationService.NavigateTo<ProjectsViewModel>();
    }
}
