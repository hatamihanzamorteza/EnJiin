using GameStudio.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Tests of the unit of work commit semantics.
/// </summary>
public sealed class UnitOfWorkTests
{
    [Fact]
    public async Task UnitOfWork_SaveChangesAsync_PersistsAndReturnsCount()
    {
        using SqliteTestDatabase database = new();
        await using GameStudioDbContext context = database.CreateContext();

        UnitOfWork unitOfWork = new(context);
        context.Projects.Add(TestData.CreateProject());

        int affected = await unitOfWork.SaveChangesAsync(CancellationToken.None);

        Assert.Equal(1, affected);
        Assert.Equal(1, await context.Projects.CountAsync());
    }
}
