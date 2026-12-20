using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The New character dialog. The owning page sets <see cref="ProjectId"/>
/// before the dialog is shown; the view model is otherwise constructed by
/// dependency injection.
/// </summary>
public sealed partial class NewCharacterDialogViewModel : DialogViewModelBase
{
    private readonly ICharacterManagementService _characterManagementService;

    /// <summary>Initializes a new instance of the <see cref="NewCharacterDialogViewModel"/> class.</summary>
    /// <param name="characterManagementService">The character management service.</param>
    public NewCharacterDialogViewModel(ICharacterManagementService characterManagementService)
    {
        _characterManagementService = characterManagementService;
        _selectedRoleOption = RoleOptions.First(option => option.Value == CharacterRole.Supporting);
    }

    /// <summary>Gets the dialog title.</summary>
    public override string Title => "New character";

    /// <summary>Gets or sets the project the character is created in; set by the owning page.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>Gets the selectable narrative roles.</summary>
    public IReadOnlyList<EnumOption<CharacterRole>> RoleOptions { get; } = EnumText.CharacterRoleOptions;

    /// <summary>Gets or sets the character name.</summary>
    [ObservableProperty]
    private string _name = string.Empty;

    /// <summary>Gets or sets a value indicating whether the character is playable.</summary>
    [ObservableProperty]
    private bool _isPlayableCharacter;

    /// <summary>Gets or sets the age text; empty means unknown.</summary>
    [ObservableProperty]
    private string _ageText = string.Empty;

    /// <summary>Gets or sets the selected narrative role option.</summary>
    [ObservableProperty]
    private EnumOption<CharacterRole>? _selectedRoleOption;

    /// <summary>Gets or sets the character summary.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>Gets the selected narrative role.</summary>
    public CharacterRole SelectedRole => SelectedRoleOption?.Value ?? CharacterRole.Supporting;

    /// <summary>Validates the input and creates the character; closes with true on success.</summary>
    /// <returns>A command that saves the character.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        var name = Name.Trim();
        if (name.Length == 0)
        {
            StatusMessage = "Character name is required.";
            return;
        }

        if (!TryParseAge(out var age))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var command = new CreateCharacterCommand(name, IsPlayableCharacter, age, SelectedRole, Summary.Trim());
            var result = await _characterManagementService.CreateCharacterAsync(ProjectId, command, CancellationToken.None);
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
        IsPlayableCharacter = false;
        AgeText = string.Empty;
        SelectedRoleOption = RoleOptions.First(option => option.Value == CharacterRole.Supporting);
        Summary = string.Empty;
        StatusMessage = string.Empty;
    }

    private bool TryParseAge(out int? age)
    {
        age = null;

        var text = AgeText.Trim();
        if (text.Length == 0)
        {
            return true;
        }

        if (!int.TryParse(text, out var value) || value is < 1 or > 200)
        {
            StatusMessage = "Age must be a number between 1 and 200, or empty.";
            return false;
        }

        age = value;
        return true;
    }
}
