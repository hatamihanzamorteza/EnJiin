using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;
using GameStudio.UI.Views;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The characters page: the characters and the directional relationships of
/// the selected project.
/// </summary>
public sealed partial class CharactersViewModel : ProjectAwareViewModelBase
{
    private readonly ICharacterManagementService _characterManagementService;
    private readonly IDialogService _dialogService;
    private readonly NewCharacterDialogViewModel _newCharacterViewModel;
    private readonly RelationshipDialogViewModel _relationshipViewModel;

    /// <summary>Initializes a new instance of the <see cref="CharactersViewModel"/> class.</summary>
    /// <param name="activeProjectService">The active project service.</param>
    /// <param name="projectManagementService">The project management service.</param>
    /// <param name="characterManagementService">The character management service.</param>
    /// <param name="dialogService">The dialog service.</param>
    /// <param name="newCharacterViewModel">The view model of the new character dialog.</param>
    /// <param name="relationshipViewModel">The view model of the relationship dialog.</param>
    public CharactersViewModel(
        IActiveProjectService activeProjectService,
        IProjectManagementService projectManagementService,
        ICharacterManagementService characterManagementService,
        IDialogService dialogService,
        NewCharacterDialogViewModel newCharacterViewModel,
        RelationshipDialogViewModel relationshipViewModel)
        : base(activeProjectService, projectManagementService)
    {
        _characterManagementService = characterManagementService;
        _dialogService = dialogService;
        _newCharacterViewModel = newCharacterViewModel;
        _relationshipViewModel = relationshipViewModel;
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Characters";

    /// <summary>Gets the character cards of the selected project.</summary>
    public ObservableCollection<CharacterItem> Characters { get; } = [];

    /// <summary>Gets the relationship cards of the selected project.</summary>
    public ObservableCollection<RelationshipItem> Relationships { get; } = [];

    /// <summary>Gets a value indicating whether the project has any character.</summary>
    public bool HasCharacters => Characters.Count > 0;

    /// <summary>Gets a value indicating whether the project has any relationship.</summary>
    public bool HasRelationships => Relationships.Count > 0;

    /// <inheritdoc />
    protected override async Task LoadProjectDataAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            Characters.Clear();
            Relationships.Clear();

            if (SelectedProject is not null)
            {
                var characters = await _characterManagementService.ListCharactersAsync(SelectedProject.Id, cancellationToken);
                foreach (var character in characters)
                {
                    Characters.Add(new CharacterItem(character));
                }

                var relationships = await _characterManagementService.ListRelationshipsAsync(SelectedProject.Id, cancellationToken);
                var names = characters.ToDictionary(c => c.Id, c => c.Name);
                foreach (var relationship in relationships)
                {
                    var sourceName = names.GetValueOrDefault(relationship.SourceCharacterId, "Unknown");
                    var targetName = names.GetValueOrDefault(relationship.TargetCharacterId, "Unknown");
                    Relationships.Add(new RelationshipItem(relationship, sourceName, targetName));
                }
            }

            OnPropertyChanged(nameof(HasCharacters));
            OnPropertyChanged(nameof(HasRelationships));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc />
    protected override void ClearProjectData()
    {
        Characters.Clear();
        Relationships.Clear();
        OnPropertyChanged(nameof(HasCharacters));
        OnPropertyChanged(nameof(HasRelationships));
    }

    /// <summary>Opens the New character dialog; a saved character reloads the page data.</summary>
    /// <returns>A command that opens the dialog.</returns>
    [RelayCommand]
    private async Task NewCharacterAsync()
    {
        if (SelectedProject is null)
        {
            StatusMessage = "Select a project before creating a character.";
            return;
        }

        _newCharacterViewModel.Reset();
        _newCharacterViewModel.ProjectId = SelectedProject.Id;
        var created = await _dialogService.ShowDialogAsync<NewCharacterDialog, NewCharacterDialogViewModel>(_newCharacterViewModel);
        if (created)
        {
            StatusMessage = string.Empty;
            await LoadProjectDataAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Opens the New relationship dialog with the project's characters; a
    /// saved relationship reloads the page data.
    /// </summary>
    /// <returns>A command that opens the dialog.</returns>
    [RelayCommand]
    private async Task NewRelationshipAsync()
    {
        if (SelectedProject is null)
        {
            StatusMessage = "Select a project before defining a relationship.";
            return;
        }

        if (Characters.Count < 2)
        {
            StatusMessage = "Create at least two characters before defining a relationship.";
            return;
        }

        _relationshipViewModel.Reset();
        _relationshipViewModel.ProjectId = SelectedProject.Id;
        _relationshipViewModel.Characters = [.. Characters.Select(c => c.Dto)];
        var created = await _dialogService.ShowDialogAsync<RelationshipDialog, RelationshipDialogViewModel>(_relationshipViewModel);
        if (created)
        {
            StatusMessage = string.Empty;
            await LoadProjectDataAsync(CancellationToken.None);
        }
    }

    /// <summary>Archives a character after confirmation, then reloads the page data.</summary>
    /// <param name="characterId">The identifier of the character.</param>
    /// <returns>A command that archives the character.</returns>
    [RelayCommand]
    private async Task ArchiveCharacterAsync(Guid characterId)
    {
        var character = Characters.FirstOrDefault(c => c.CharacterId == characterId);
        var name = character?.Name ?? "this character";
        var confirmed = await _dialogService.ConfirmAsync(
            "Archive character",
            $"Archive '{name}'? It is hidden from the project but not deleted.");
        if (!confirmed)
        {
            return;
        }

        var result = await _characterManagementService.ArchiveCharacterAsync(characterId, CancellationToken.None);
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
}
