using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The shell view model: the sidebar navigation, the current page and the
/// active project indicator. Pages are pushed by the navigation service and
/// load asynchronously when they become current.
/// </summary>
public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;

    /// <summary>Initializes a new instance of the <see cref="MainWindowViewModel"/> class.</summary>
    /// <param name="navigationService">The navigation service that supplies the pages.</param>
    /// <param name="activeProjectService">The service holding the active project.</param>
    /// <param name="updateService">The update port, when the shell provides one; null in tests and designer runs.</param>
    public MainWindowViewModel(INavigationService navigationService, IActiveProjectService activeProjectService, IUpdateService? updateService = null)
    {
        _navigationService = navigationService;
        navigationService.CurrentChanged += OnCurrentChanged;
        activeProjectService.CurrentProjectChanged += OnActiveProjectChanged;
        UpdateBanner = new UpdateBannerViewModel(updateService);
    }

    /// <summary>Gets the "Restart to update" banner, driven by the update watcher.</summary>
    public UpdateBannerViewModel UpdateBanner { get; }

    /// <summary>Gets the primary navigation entries of the sidebar.</summary>
    public IReadOnlyList<NavItem> PrimaryNavigation { get; } =
    [
        new NavItem("Dashboard", typeof(DashboardViewModel), true),
        new NavItem("Projects", typeof(ProjectsViewModel), true),
        new NavItem("Characters", typeof(CharactersViewModel), true),
        new NavItem("World", typeof(WorldViewModel), true),
        new NavItem("Assets", typeof(AssetsViewModel), true),
        new NavItem("Documentation", typeof(DocumentationViewModel), true),
    ];

    /// <summary>Gets the secondary navigation entries, pinned to the bottom of the sidebar.</summary>
    public IReadOnlyList<NavItem> SecondaryNavigation { get; } =
    [
        new NavItem("Settings", typeof(SettingsViewModel), false),
    ];

    /// <summary>Gets or sets the page view model that is currently displayed.</summary>
    [ObservableProperty]
    private ViewModelBase? _currentPage;

    /// <summary>Gets or sets the name of the project the user is working in.</summary>
    [ObservableProperty]
    private string _activeProjectName = string.Empty;

    /// <summary>Navigates to the page of the specified navigation entry.</summary>
    /// <param name="item">The navigation entry to open.</param>
    [RelayCommand]
    private void Navigate(NavItem? item)
    {
        if (item is not null)
        {
            _navigationService.NavigateTo(item.ViewModelType);
        }
    }

    private void OnCurrentChanged(object? sender, ViewModelBase page)
    {
        CurrentPage = page;
        ViewModelTasks.RunAndSurface(page, () => page.LoadAsync(CancellationToken.None));
    }

    private void OnActiveProjectChanged(object? sender, ProjectDto? project)
    {
        ActiveProjectName = project?.Name ?? string.Empty;
    }
}
