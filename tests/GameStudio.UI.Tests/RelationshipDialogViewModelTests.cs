using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the New relationship dialog: the same-character guard and the
/// direction of the command the service receives.
/// </summary>
public sealed class RelationshipDialogViewModelTests
{
    private readonly Guid _projectId = Guid.NewGuid();

    [Fact]
    public async Task Save_WithSameSourceAndTarget_ShowsError()
    {
        FakeCharacterManagementService characterService = new();
        RelationshipDialogViewModel dialog = CreateDialog(characterService);

        CharacterDto aria = TestDtos.MakeCharacter(_projectId, "Aria");
        CharacterDto balen = TestDtos.MakeCharacter(_projectId, "Balen");
        dialog.Characters = [aria, balen];
        dialog.ProjectId = _projectId;
        dialog.SelectedSource = aria;
        dialog.SelectedTarget = aria;
        dialog.SourcePerspective = "They are the same person.";

        await dialog.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Source and target must be different characters.", dialog.StatusMessage);
        Assert.Null(characterService.ReceivedRelationshipCommand);
    }

    [Fact]
    public async Task Save_WithValidSelection_CallsServiceWithDirection()
    {
        FakeCharacterManagementService characterService = new();
        RelationshipDialogViewModel dialog = CreateDialog(characterService);

        CharacterDto aria = TestDtos.MakeCharacter(_projectId, "Aria");
        CharacterDto balen = TestDtos.MakeCharacter(_projectId, "Balen");
        dialog.Characters = [aria, balen];
        dialog.ProjectId = _projectId;
        dialog.SelectedSource = aria;
        dialog.SelectedTarget = balen;
        dialog.SelectedTypeOption =
            dialog.TypeOptions.First(option => option.Value == RelationshipType.Mentor);
        dialog.SelectedSentimentOption =
            dialog.SentimentOptions.First(option => option.Value == RelationshipSentiment.Positive);
        dialog.SourcePerspective = "  Balen guides Aria.  ";

        bool? closeResult = null;
        dialog.CloseRequested += (_, result) => closeResult = result;

        await dialog.SaveCommand.ExecuteAsync(null);

        CreateRelationshipCommand? command = characterService.ReceivedRelationshipCommand;
        Assert.NotNull(command);
        Assert.Equal(_projectId, characterService.ReceivedRelationshipProjectId);
        Assert.Equal(aria.Id, command.SourceCharacterId);
        Assert.Equal(balen.Id, command.TargetCharacterId);
        Assert.Equal(RelationshipType.Mentor, command.Type);
        Assert.Equal(RelationshipSentiment.Positive, command.Sentiment);
        Assert.Equal("Balen guides Aria.", command.SourcePerspective);

        Assert.True(closeResult);
        Assert.True(dialog.DialogResult);
    }

    private RelationshipDialogViewModel CreateDialog(FakeCharacterManagementService characterService)
    {
        return new RelationshipDialogViewModel(characterService);
    }
}
