using GameStudio.Application;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the characters page: listing the characters and relationships of
/// the active project.
/// </summary>
public sealed class CharactersViewModelTests
{
    [Fact]
    public async Task LoadAsync_WithActiveProject_ListsCharacters()
    {
        Guid projectId = Guid.NewGuid();
        ProjectDto project = TestDtos.MakeProject(projectId);

        FakeProjectManagementService projectService = new();
        projectService.Projects.Add(project);

        FakeCharacterManagementService characterService = new();
        CharacterDto aria = TestDtos.MakeCharacter(projectId, "Aria");
        CharacterDto balen = TestDtos.MakeCharacter(projectId, "Balen");
        characterService.Characters.AddRange([aria, balen]);
        characterService.Relationships.Add(TestDtos.MakeRelationship(projectId, aria.Id, balen.Id));

        // The real active project service works without an Avalonia
        // application; pages follow its change event.
        ActiveProjectService activeProjectService = new();

        using CharactersViewModel viewModel = new(
            activeProjectService,
            projectService,
            characterService,
            new FakeDialogService(),
            new NewCharacterDialogViewModel(characterService),
            new RelationshipDialogViewModel(characterService));

        activeProjectService.Set(project);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(project.Id, viewModel.SelectedProject?.Id);
        Assert.True(viewModel.HasProject);
        Assert.Equal(
            new[] { "Aria", "Balen" },
            viewModel.Characters.Select(character => character.Name).ToArray());
        Assert.True(viewModel.HasCharacters);

        RelationshipItem relationship = Assert.Single(viewModel.Relationships);
        Assert.Equal("Aria → Balen", relationship.RelationshipText);
        Assert.True(viewModel.HasRelationships);
    }
}
