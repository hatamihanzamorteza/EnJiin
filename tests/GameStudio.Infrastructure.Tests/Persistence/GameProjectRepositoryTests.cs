using GameStudio.Domain;
using GameStudio.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using GamePlatform = GameStudio.Domain.Platform;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Round-trip and query-filter tests of the game project repository.
/// </summary>
public sealed class GameProjectRepositoryTests
{
    [Fact]
    public async Task GameProjectRepository_RoundTrip()
    {
        using SqliteTestDatabase database = new();
        GameProject project = TestData.CreateProject();

        await using (GameStudioDbContext context = database.CreateContext())
        {
            GameProjectRepository repository = new(context);
            await repository.AddAsync(project, CancellationToken.None);
            await context.SaveChangesAsync();
        }

        await using (GameStudioDbContext context = database.CreateContext())
        {
            GameProjectRepository repository = new(context);

            GameProject? loaded = await repository.GetByIdAsync(project.Id, CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Equal("My Game", loaded.Name);
            Assert.Equal("my-game", loaded.Slug.Value);
            Assert.Equal(GameGenre.Rpg, loaded.Genre);
            Assert.Equal(GameScale.Aaa, loaded.Scale);
            Assert.Equal([GamePlatform.Windows, GamePlatform.Linux], loaded.TargetPlatforms);

            Assert.True(await repository.SlugExistsAsync("my-game", CancellationToken.None));
            Assert.False(await repository.SlugExistsAsync("other-game", CancellationToken.None));

            IReadOnlyList<GameProject> listed = await repository.ListAsync(CancellationToken.None);
            Assert.Single(listed);
        }
    }

    [Fact]
    public async Task GameProjectRepository_SoftDeleteFilterHidesArchived()
    {
        using SqliteTestDatabase database = new();
        GameProject project = TestData.CreateProject();

        await using (GameStudioDbContext context = database.CreateContext())
        {
            context.Projects.Add(project);
            await context.SaveChangesAsync();
        }

        await using (GameStudioDbContext context = database.CreateContext())
        {
            GameProject stored = await context.Projects.SingleAsync();
            stored.Archive("tester", TestData.Later);
            await context.SaveChangesAsync();
        }

        await using (GameStudioDbContext context = database.CreateContext())
        {
            GameProjectRepository repository = new(context);

            GameProject? loaded = await repository.GetByIdAsync(project.Id, CancellationToken.None);

            Assert.Null(loaded);
            Assert.Empty(await repository.ListAsync(CancellationToken.None));
            Assert.False(await repository.SlugExistsAsync("my-game", CancellationToken.None));
        }
    }
}
