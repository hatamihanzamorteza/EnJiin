using GameStudio.Domain;
using GameStudio.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Tests of the audit stamping performed by the SaveChanges interceptor.
/// </summary>
public sealed class AuditInterceptorTests
{
    [Fact]
    public async Task AuditInterceptor_SetsCreatedAndModifiedOnAdd()
    {
        using SqliteTestDatabase database = new();
        await using GameStudioDbContext context = database.CreateContext();

        GameProject project = TestData.CreateProject();
        context.Projects.Add(project);

        // Simulate an entity reaching the store without domain audit state.
        context.Entry(project).Property(nameof(GameProject.CreatedUtc)).CurrentValue = default(DateTimeOffset);
        context.Entry(project).Property(nameof(GameProject.CreatedBy)).CurrentValue = string.Empty;

        await context.SaveChangesAsync();

        Assert.Equal(TestData.Now, project.CreatedUtc);
        Assert.Equal("tester", project.CreatedBy);
        Assert.Equal(TestData.Now, project.ModifiedUtc);
        Assert.Equal("tester", project.ModifiedBy);
    }

    [Fact]
    public async Task AuditInterceptor_UpdatesModifiedOnChange()
    {
        using SqliteTestDatabase database = new();

        await using (GameStudioDbContext context = database.CreateContext())
        {
            context.Projects.Add(TestData.CreateProject());
            await context.SaveChangesAsync();
        }

        database.Clock.UtcNow = TestData.Later;

        await using (GameStudioDbContext context = database.CreateContext())
        {
            GameProject project = await context.Projects.SingleAsync();

            // Mutate through the change tracker so only the interceptor can
            // refresh the modification stamp.
            context.Entry(project).Property(nameof(GameProject.Name)).CurrentValue = "Renamed";

            await context.SaveChangesAsync();

            Assert.Equal(TestData.Later, project.ModifiedUtc);
            Assert.Equal("tester", project.ModifiedBy);
            Assert.Equal(TestData.Now, project.CreatedUtc);
            Assert.Equal("founder", project.CreatedBy);
        }
    }
}
