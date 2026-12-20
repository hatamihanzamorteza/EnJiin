using GameStudio.Domain;
using GameStudio.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Round-trip and slug-uniqueness tests of the character repository.
/// </summary>
public sealed class CharacterRepositoryTests
{
    [Fact]
    public async Task CharacterRepository_RoundTrip()
    {
        using SqliteTestDatabase database = new();
        GameProject project = TestData.CreateProject();
        Character aria = TestData.CreateCharacter(project.Id, "Aria");
        Character balen = TestData.CreateCharacter(project.Id, "Balen");

        await using (GameStudioDbContext context = database.CreateContext())
        {
            context.Projects.Add(project);
            context.Characters.AddRange(aria, balen);
            await context.SaveChangesAsync();
        }

        await using (GameStudioDbContext context = database.CreateContext())
        {
            CharacterRepository repository = new(context);

            Character? loaded = await repository.GetByIdAsync(aria.Id, CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Equal("Aria", loaded.Name);
            Assert.Equal("aria", loaded.Slug);
            Assert.Equal(CharacterRole.Protagonist, loaded.Role);
            Assert.Equal(24, loaded.Age);
            Assert.True(loaded.IsPlayableCharacter);

            // Listed in ordinal name order: Balen before Aria would fail.
            IReadOnlyList<Character> listed = await repository.ListByProjectAsync(project.Id, CancellationToken.None);
            Assert.Equal(new[] { "Aria", "Balen" }, listed.Select(character => character.Name).ToArray());

            Assert.True(await repository.SlugExistsInProjectAsync(project.Id, "aria", CancellationToken.None));
            Assert.False(await repository.SlugExistsInProjectAsync(project.Id, "brann", CancellationToken.None));
        }
    }

    [Fact]
    public async Task CharacterRepository_DuplicateProjectSlug_FailsOnSave()
    {
        using SqliteTestDatabase database = new();
        GameProject project = TestData.CreateProject();

        await using (GameStudioDbContext context = database.CreateContext())
        {
            context.Projects.Add(project);
            await context.SaveChangesAsync();
        }

        await using GameStudioDbContext mutationContext = database.CreateContext();
        CharacterRepository repository = new(mutationContext);

        // Two distinct characters with the same slug in the same project; the
        // unique composite index rejects the second row.
        await repository.AddAsync(TestData.CreateCharacter(project.Id, "Aria"), CancellationToken.None);
        await repository.AddAsync(TestData.CreateCharacter(project.Id, "Aria"), CancellationToken.None);

        await Assert.ThrowsAsync<DbUpdateException>(
            () => mutationContext.SaveChangesAsync());
    }
}
