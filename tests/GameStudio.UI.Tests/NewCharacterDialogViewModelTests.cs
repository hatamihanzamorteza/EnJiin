using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the New character dialog: validation, the built command and the
/// close behavior.
/// </summary>
public sealed class NewCharacterDialogViewModelTests
{
    private readonly Guid _projectId = Guid.NewGuid();

    [Fact]
    public async Task Save_WithEmptyName_ShowsError()
    {
        FakeCharacterManagementService characterService = new();
        NewCharacterDialogViewModel dialog = CreateDialog(characterService);
        dialog.ProjectId = _projectId;
        dialog.Name = "   ";

        await dialog.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Character name is required.", dialog.StatusMessage);
        Assert.Null(characterService.ReceivedCreateCharacterCommand);
    }

    [Fact]
    public async Task Save_WithInvalidAge_ShowsError()
    {
        FakeCharacterManagementService characterService = new();
        NewCharacterDialogViewModel dialog = CreateDialog(characterService);
        dialog.ProjectId = _projectId;
        dialog.Name = "Aria";
        dialog.AgeText = "300";

        await dialog.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Age must be a number between 1 and 200, or empty.", dialog.StatusMessage);
        Assert.Null(characterService.ReceivedCreateCharacterCommand);
    }

    [Fact]
    public async Task Save_WithValidInput_CallsServiceAndCloses()
    {
        FakeCharacterManagementService characterService = new();
        NewCharacterDialogViewModel dialog = CreateDialog(characterService);
        dialog.ProjectId = _projectId;
        dialog.Name = "  Aria  ";
        dialog.IsPlayableCharacter = true;
        dialog.AgeText = " 24 ";
        dialog.SelectedRoleOption =
            dialog.RoleOptions.First(option => option.Value == CharacterRole.Protagonist);
        dialog.Summary = "  A hardened ranger.  ";

        bool? closeResult = null;
        dialog.CloseRequested += (_, result) => closeResult = result;

        await dialog.SaveCommand.ExecuteAsync(null);

        CreateCharacterCommand? command = characterService.ReceivedCreateCharacterCommand;
        Assert.NotNull(command);
        Assert.Equal(_projectId, characterService.ReceivedCreateCharacterProjectId);
        Assert.Equal("Aria", command.Name);
        Assert.True(command.IsPlayableCharacter);
        Assert.Equal(24, command.Age);
        Assert.Equal(CharacterRole.Protagonist, command.Role);
        Assert.Equal("A hardened ranger.", command.Summary);

        Assert.True(closeResult);
        Assert.True(dialog.DialogResult);
        Assert.False(dialog.IsBusy);
    }

    private NewCharacterDialogViewModel CreateDialog(FakeCharacterManagementService characterService)
    {
        return new NewCharacterDialogViewModel(characterService);
    }
}
