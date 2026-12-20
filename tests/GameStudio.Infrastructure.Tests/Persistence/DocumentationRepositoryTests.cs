using GameStudio.Domain;
using GameStudio.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Round-trip tests of the documentation registry repository.
/// </summary>
public sealed class DocumentationRepositoryTests
{
    [Fact]
    public async Task DocumentationRepository_AddAndList()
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
            DocumentationRepository repository = new(context);

            await repository.AddRangeAsync(
            [
                DocumentationEntry.Create(
                    project.Id,
                    DocumentationArea.Project,
                    "README.md",
                    TestData.Now),
                DocumentationEntry.Create(
                    project.Id,
                    DocumentationArea.Characters,
                    "ProjectDocumentation/characters/aria/identity.md",
                    TestData.Now),
            ],
            CancellationToken.None);

            await context.SaveChangesAsync();
        }

        await using (GameStudioDbContext context = database.CreateContext())
        {
            DocumentationRepository repository = new(context);

            IReadOnlyList<DocumentationEntry> entries =
                await repository.ListByProjectAsync(project.Id, CancellationToken.None);

            // Ordered by relative path: ProjectDocumentation/... sorts before
            // README.md in ordinal order.
            Assert.Equal(
                new[]
                {
                    "ProjectDocumentation/characters/aria/identity.md",
                    "README.md",
                },
                entries.Select(entry => entry.RelativePath).ToArray());

            await repository.RemoveRangeAsync(
                entries.Where(entry => entry.Area == DocumentationArea.Project),
                CancellationToken.None);

            await context.SaveChangesAsync();
        }

        await using (GameStudioDbContext context = database.CreateContext())
        {
            DocumentationRepository repository = new(context);

            IReadOnlyList<DocumentationEntry> remaining =
                await repository.ListByProjectAsync(project.Id, CancellationToken.None);

            Assert.Single(remaining);
        }
    }
}
