using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.UI.Services;
using GameStudio.UI.Views;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The world page: the world bible entries of the selected project, grouped
/// by kind in tab-like filters.
/// </summary>
public sealed partial class WorldViewModel : ProjectAwareViewModelBase
{
    private readonly IWorldService _worldService;
    private readonly IDialogService _dialogService;
    private readonly WorldEntryDialogViewModel _worldEntryViewModel;

    /// <summary>Initializes a new instance of the <see cref="WorldViewModel"/> class.</summary>
    /// <param name="activeProjectService">The active project service.</param>
    /// <param name="projectManagementService">The project management service.</param>
    /// <param name="worldService">The world service.</param>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="worldEntryViewModel">The view model of the world entry dialog.</param>
    public WorldViewModel(
        IActiveProjectService activeProjectService,
        IProjectManagementService projectManagementService,
        IWorldService worldService,
        IDialogService dialogService,
        WorldEntryDialogViewModel worldEntryViewModel)
        : base(activeProjectService, projectManagementService)
    {
        _worldService = worldService;
        _dialogService = dialogService;
        _worldEntryViewModel = worldEntryViewModel;
        _selectedKindTab = KindTabs[0];
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "World";

    /// <summary>Gets the kind tabs of the world bible.</summary>
    public IReadOnlyList<WorldKindTab> KindTabs { get; } =
    [
        new WorldKindTab(WorldEntryKind.Location, "Locations"),
        new WorldKindTab(WorldEntryKind.Faction, "Factions"),
        new WorldKindTab(WorldEntryKind.Item, "Items"),
        new WorldKindTab(WorldEntryKind.Quest, "Quests"),
        new WorldKindTab(WorldEntryKind.Mechanic, "Mechanics"),
    ];

    /// <summary>Gets or sets the selected kind tab.</summary>
    [ObservableProperty]
    private WorldKindTab? _selectedKindTab;

    /// <summary>Gets the world entries of the selected kind.</summary>
    public ObservableCollection<WorldEntryItem> Entries { get; } = [];

    /// <summary>Gets a value indicating whether the selected kind has any entry.</summary>
    public bool HasEntries => Entries.Count > 0;

    /// <summary>Gets the kind of the selected tab.</summary>
    public WorldEntryKind SelectedKind => SelectedKindTab?.Kind ?? WorldEntryKind.Location;

    /// <inheritdoc />
    protected override async Task LoadProjectDataAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            Entries.Clear();

            if (SelectedProject is not null)
            {
                var entries = await _worldService.ListWorldEntriesAsync(SelectedProject.Id, SelectedKind, cancellationToken);
                foreach (var entry in entries)
                {
                    Entries.Add(new WorldEntryItem(entry));
                }
            }

            OnPropertyChanged(nameof(HasEntries));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc />
    protected override void ClearProjectData()
    {
        Entries.Clear();
        OnPropertyChanged(nameof(HasEntries));
    }

    /// <summary>Opens the New entry dialog for the selected kind; a saved entry reloads the list.</summary>
    /// <returns>A command that opens the dialog.</returns>
    [RelayCommand]
    private async Task NewEntryAsync()
    {
        if (SelectedProject is null)
        {
            StatusMessage = "Select a project before creating a world entry.";
            return;
        }

        _worldEntryViewModel.Reset();
        _worldEntryViewModel.ProjectId = SelectedProject.Id;
        _worldEntryViewModel.Kind = SelectedKind;
        var created = await _dialogService.ShowDialogAsync<WorldEntryDialog, WorldEntryDialogViewModel>(_worldEntryViewModel);
        if (created)
        {
            StatusMessage = string.Empty;
            await LoadProjectDataAsync(CancellationToken.None);
        }
    }

    /// <summary>Archives a world entry after confirmation, then reloads the list.</summary>
    /// <param name="entryId">The identifier of the world entry.</param>
    /// <returns>A command that archives the entry.</returns>
    [RelayCommand]
    private async Task ArchiveEntryAsync(Guid entryId)
    {
        var entry = Entries.FirstOrDefault(e => e.EntryId == entryId);
        var name = entry?.Name ?? "this entry";
        var confirmed = await _dialogService.ConfirmAsync(
            "Archive entry",
            $"Archive '{name}'? It is hidden from the project but not deleted.");
        if (!confirmed)
        {
            return;
        }

        var result = await _worldService.ArchiveWorldEntryAsync(entryId, CancellationToken.None);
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

    partial void OnSelectedKindTabChanged(WorldKindTab? value)
    {
        if (SelectedProject is not null)
        {
            ViewModelTasks.RunAndSurface(this, () => LoadProjectDataAsync(CancellationToken.None));
        }
    }
}
