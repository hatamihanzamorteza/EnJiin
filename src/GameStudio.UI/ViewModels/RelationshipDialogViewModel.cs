using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The New relationship dialog. Relationships are strictly directional: this
/// dialog defines only the source-to-target direction; the reverse
/// perspective is a separate relationship that must be defined on its own.
/// The owning page sets <see cref="ProjectId"/> and <see cref="Characters"/>
/// before the dialog is shown.
/// </summary>
public sealed partial class RelationshipDialogViewModel : DialogViewModelBase
{
    private readonly ICharacterManagementService _characterManagementService;

    /// <summary>Initializes a new instance of the <see cref="RelationshipDialogViewModel"/> class.</summary>
    /// <param name="characterManagementService">The character management service.</param>
    public RelationshipDialogViewModel(ICharacterManagementService characterManagementService)
    {
        _characterManagementService = characterManagementService;
        _selectedSentimentOption = SentimentOptions.First(option => option.Value == RelationshipSentiment.Neutral);
    }

    /// <summary>Gets the dialog title.</summary>
    public override string Title => "New relationship";

    /// <summary>Gets or sets the project the relationship belongs to; set by the owning page.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>Gets or sets the characters that can be related; set by the owning page.</summary>
    public IReadOnlyList<CharacterDto> Characters { get; set; } = [];

    /// <summary>Gets the selectable relationship types.</summary>
    public IReadOnlyList<EnumOption<RelationshipType>> TypeOptions { get; } = EnumText.RelationshipTypeOptions;

    /// <summary>Gets the selectable sentiments.</summary>
    public IReadOnlyList<EnumOption<RelationshipSentiment>> SentimentOptions { get; } = EnumText.SentimentOptions;

    /// <summary>Gets or sets the source character: the one whose perspective is described.</summary>
    [ObservableProperty]
    private CharacterDto? _selectedSource;

    /// <summary>Gets or sets the target character: the one being related to.</summary>
    [ObservableProperty]
    private CharacterDto? _selectedTarget;

    /// <summary>Gets or sets the selected relationship type option.</summary>
    [ObservableProperty]
    private EnumOption<RelationshipType>? _selectedTypeOption;

    /// <summary>Gets or sets the selected sentiment option.</summary>
    [ObservableProperty]
    private EnumOption<RelationshipSentiment>? _selectedSentimentOption;

    /// <summary>Gets or sets the perspective of the source character on the target.</summary>
    [ObservableProperty]
    private string _sourcePerspective = string.Empty;

    /// <summary>Gets the selected relationship type.</summary>
    public RelationshipType SelectedType => SelectedTypeOption?.Value ?? RelationshipType.Other;

    /// <summary>Gets the selected sentiment.</summary>
    public RelationshipSentiment SelectedSentiment => SelectedSentimentOption?.Value ?? RelationshipSentiment.Neutral;

    /// <summary>Validates the selection and defines the relationship; closes with true on success.</summary>
    /// <returns>A command that saves the relationship.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (SelectedSource is null || SelectedTarget is null)
        {
            StatusMessage = "Select both the source and the target character.";
            return;
        }

        if (SelectedSource.Id == SelectedTarget.Id)
        {
            StatusMessage = "Source and target must be different characters.";
            return;
        }

        var perspective = SourcePerspective.Trim();
        if (perspective.Length == 0)
        {
            StatusMessage = "Describe how the source character sees the target.";
            return;
        }

        IsBusy = true;
        try
        {
            var command = new CreateRelationshipCommand(SelectedSource.Id, SelectedTarget.Id, SelectedType, SelectedSentiment, perspective);
            var result = await _characterManagementService.DefineRelationshipAsync(ProjectId, command, CancellationToken.None);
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

    /// <summary>Closes the dialog without defining anything.</summary>
    /// <returns>A command that cancels the dialog.</returns>
    [RelayCommand]
    private void Cancel()
    {
        Close(false);
    }

    /// <summary>Restores the input defaults before the dialog is shown again.</summary>
    public void Reset()
    {
        SelectedSource = null;
        SelectedTarget = null;
        SelectedTypeOption = null;
        SelectedSentimentOption = SentimentOptions.First(option => option.Value == RelationshipSentiment.Neutral);
        SourcePerspective = string.Empty;
        StatusMessage = string.Empty;
    }
}
