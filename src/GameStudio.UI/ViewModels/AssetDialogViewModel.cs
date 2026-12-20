using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The New asset dialog. The owning page sets <see cref="ProjectId"/> before
/// the dialog is shown.
/// </summary>
public sealed partial class AssetDialogViewModel : DialogViewModelBase
{
    private readonly IAssetManagementService _assetManagementService;

    /// <summary>Initializes a new instance of the <see cref="AssetDialogViewModel"/> class.</summary>
    /// <param name="assetManagementService">The asset management service.</param>
    public AssetDialogViewModel(IAssetManagementService assetManagementService)
    {
        _assetManagementService = assetManagementService;
        _selectedCategoryOption = CategoryOptions.First(option => option.Value == AssetCategory.Characters);
        _selectedStatusOption = StatusOptions.First(option => option.Value == AssetStatus.Proposed);
    }

    /// <summary>Gets the dialog title.</summary>
    public override string Title => "New asset";

    /// <summary>Gets or sets the project the asset belongs to; set by the owning page.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>Gets the selectable asset categories.</summary>
    public IReadOnlyList<EnumOption<AssetCategory>> CategoryOptions { get; } = EnumText.AssetCategoryOptions;

    /// <summary>Gets the selectable asset lifecycle statuses.</summary>
    public IReadOnlyList<EnumOption<AssetStatus>> StatusOptions { get; } = EnumText.AssetStatusOptions;

    /// <summary>Gets or sets the selected category option.</summary>
    [ObservableProperty]
    private EnumOption<AssetCategory>? _selectedCategoryOption;

    /// <summary>Gets or sets the selected status option.</summary>
    [ObservableProperty]
    private EnumOption<AssetStatus>? _selectedStatusOption;

    /// <summary>Gets or sets the asset name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Gets or sets the asset description.</summary>
    [ObservableProperty]
    private string _description = string.Empty;

    /// <summary>Gets or sets the production requirements.</summary>
    [ObservableProperty]
    private string _requirements = string.Empty;

    /// <summary>Gets or sets the working notes.</summary>
    [ObservableProperty]
    private string _notes = string.Empty;

    /// <summary>Gets the selected asset category.</summary>
    public AssetCategory SelectedCategory => SelectedCategoryOption?.Value ?? AssetCategory.Characters;

    /// <summary>Gets the selected asset lifecycle status.</summary>
    public AssetStatus SelectedStatus => SelectedStatusOption?.Value ?? AssetStatus.Proposed;

    /// <summary>Validates the input and creates the asset; closes with true on success.</summary>
    /// <returns>A command that saves the asset.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        var name = Name.Trim();
        if (name.Length == 0)
        {
            StatusMessage = "Asset name is required.";
            return;
        }

        IsBusy = true;
        try
        {
            var command = new CreateAssetCommand(SelectedCategory, name, Description.Trim(), SelectedStatus, Requirements.Trim(), Notes.Trim(), []);
            var result = await _assetManagementService.CreateAssetAsync(ProjectId, command, CancellationToken.None);
            if (result.IsSuccess)
            {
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

    /// <summary>Closes the dialog without creating anything.</summary>
    /// <returns>A command that cancels the dialog.</returns>
    [RelayCommand]
    private void Cancel()
    {
        Close(false);
    }

    /// <summary>Restores the input defaults before the dialog is shown again.</summary>
    public void Reset()
    {
        SelectedCategoryOption = CategoryOptions.First(option => option.Value == AssetCategory.Characters);
        SelectedStatusOption = StatusOptions.First(option => option.Value == AssetStatus.Proposed);
        Name = string.Empty;
        Description = string.Empty;
        Requirements = string.Empty;
        Notes = string.Empty;
        StatusMessage = string.Empty;
    }
}
