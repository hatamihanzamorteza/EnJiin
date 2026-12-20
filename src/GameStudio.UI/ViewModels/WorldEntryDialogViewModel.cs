using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The New world entry dialog. The owning page sets <see cref="ProjectId"/>
/// and the <see cref="Kind"/> taken from the selected tab before the dialog
/// is shown.
/// </summary>
public sealed partial class WorldEntryDialogViewModel : DialogViewModelBase
{
    private readonly IWorldService _worldService;

    /// <summary>Initializes a new instance of the <see cref="WorldEntryDialogViewModel"/> class.</summary>
    /// <param name="worldService">The world service.</param>
    public WorldEntryDialogViewModel(IWorldService worldService)
    {
        _worldService = worldService;
    }

    /// <summary>Gets the dialog title, derived from the entry kind.</summary>
    public override string Title => $"New {EnumText.Kind(Kind).ToLowerInvariant()}";

    /// <summary>Gets or sets the project the entry belongs to; set by the owning page.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>Gets or sets the kind of the entry; fixed from the selected world tab.</summary>
    public WorldEntryKind Kind { get; set; } = WorldEntryKind.Location;

    /// <summary>Gets or sets the entry name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Gets or sets the entry summary.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>Validates the input and creates the world entry; closes with true on success.</summary>
    /// <returns>A command that saves the entry.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        var name = Name.Trim();
        if (name.Length == 0)
        {
            StatusMessage = "Name is required.";
            return;
        }

        IsBusy = true;
        try
        {
            var command = new CreateWorldEntryCommand(Kind, name, Summary.Trim());
            var result = await _worldService.CreateWorldEntryAsync(ProjectId, command, CancellationToken.None);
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
        Name = string.Empty;
        Summary = string.Empty;
        StatusMessage = string.Empty;
    }
}
