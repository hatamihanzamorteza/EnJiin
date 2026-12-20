using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.UI.Services;
using GameStudio.UI.Views;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The assets page: the production assets of the selected project, filtered
/// by category.
/// </summary>
public sealed partial class AssetsViewModel : ProjectAwareViewModelBase
{
    private readonly IAssetManagementService _assetManagementService;
    private readonly IDialogService _dialogService;
    private readonly AssetDialogViewModel _assetDialogViewModel;

    /// <summary>Initializes a new instance of the <see cref="AssetsViewModel"/> class.</summary>
    /// <param name="activeProjectService">The active project service.</param>
    /// <param name="projectManagementService">The project management service.</param>
    /// <param name="assetManagementService">The asset management service.</param>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="assetDialogViewModel">The view model of the asset dialog.</param>
    public AssetsViewModel(
        IActiveProjectService activeProjectService,
        IProjectManagementService projectManagementService,
        IAssetManagementService assetManagementService,
        IDialogService dialogService,
        AssetDialogViewModel assetDialogViewModel)
        : base(activeProjectService, projectManagementService)
    {
        _assetManagementService = assetManagementService;
        _dialogService = dialogService;
        _assetDialogViewModel = assetDialogViewModel;
        _selectedCategoryOption = CategoryOptions[0];
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Assets";

    /// <summary>Gets the category filter options; the first entry shows all categories.</summary>
    public IReadOnlyList<AssetCategoryOption> CategoryOptions { get; } =
    [
        new AssetCategoryOption(null, "All"),
        .. Enum.GetValues<AssetCategory>().Select(category => new AssetCategoryOption(category, EnumText.AssetCategoryName(category))),
    ];

    /// <summary>Gets or sets the selected category filter option.</summary>
    [ObservableProperty]
    private AssetCategoryOption? _selectedCategoryOption;

    /// <summary>Gets the asset cards of the selected project and category.</summary>
    public ObservableCollection<AssetItem> Assets { get; } = [];

    /// <summary>Gets a value indicating whether the filter matches any asset.</summary>
    public bool HasAssets => Assets.Count > 0;

    /// <summary>Gets the filtered category, or null for all categories.</summary>
    public AssetCategory? SelectedCategory => SelectedCategoryOption?.Category;

    /// <inheritdoc />
    protected override async Task LoadProjectDataAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            Assets.Clear();

            if (SelectedProject is not null)
            {
                var assets = await _assetManagementService.ListAssetsAsync(SelectedProject.Id, SelectedCategory, cancellationToken);
                foreach (var asset in assets)
                {
                    Assets.Add(new AssetItem(asset));
                }
            }

            OnPropertyChanged(nameof(HasAssets));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc />
    protected override void ClearProjectData()
    {
        Assets.Clear();
        OnPropertyChanged(nameof(HasAssets));
    }

    /// <summary>Opens the New asset dialog; a saved asset reloads the list.</summary>
    /// <returns>A command that opens the dialog.</returns>
    [RelayCommand]
    private async Task NewAssetAsync()
    {
        if (SelectedProject is null)
        {
            StatusMessage = "Select a project before creating an asset.";
            return;
        }

        _assetDialogViewModel.Reset();
        _assetDialogViewModel.ProjectId = SelectedProject.Id;
        var created = await _dialogService.ShowDialogAsync<AssetDialog, AssetDialogViewModel>(_assetDialogViewModel);
        if (created)
        {
            StatusMessage = string.Empty;
            await LoadProjectDataAsync(CancellationToken.None);
        }
    }

    /// <summary>Archives an asset after confirmation, then reloads the list.</summary>
    /// <param name="assetId">The identifier of the asset.</param>
    /// <returns>A command that archives the asset.</returns>
    [RelayCommand]
    private async Task ArchiveAssetAsync(Guid assetId)
    {
        var asset = Assets.FirstOrDefault(a => a.AssetId == assetId);
        var name = asset?.Name ?? "this asset";
        var confirmed = await _dialogService.ConfirmAsync(
            "Archive asset",
            $"Archive '{name}'? It is hidden from the project but not deleted.");
        if (!confirmed)
        {
            return;
        }

        var result = await _assetManagementService.ArchiveAssetAsync(assetId, CancellationToken.None);
        if (result.IsSuccess)
        {
            StatusMessage = string.Empty;
            await LoadProjectDataAsync(CancellationToken.None);
        }
        else
        {
            Fail(result);
        }
    }

    partial void OnSelectedCategoryOptionChanged(AssetCategoryOption? value)
    {
        if (SelectedProject is not null)
        {
            ViewModelTasks.RunAndSurface(this, () => LoadProjectDataAsync(CancellationToken.None));
        }
    }
}
