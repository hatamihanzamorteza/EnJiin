using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class WorldEntryTests
{
    private static readonly Guid ProjectId = new("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Timestamp = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LaterTimestamp = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    private static WorldEntry CreateEntry(
        string? name = null,
        string? slug = null,
        string? summary = null)
    {
        return WorldEntry.Create(
            ProjectId,
            WorldEntryKind.Location,
            name ?? "Ironkeep",
            slug ?? "ironkeep",
            summary ?? "A fortress city in the northern mountains.",
            "founder",
            Timestamp);
    }

    [Fact]
    public void Create_ValidInput_SetsAllFields()
    {
        WorldEntry entry = CreateEntry();

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(ProjectId, entry.ProjectId);
        Assert.Equal(WorldEntryKind.Location, entry.Kind);
        Assert.Equal("Ironkeep", entry.Name);
        Assert.Equal("ironkeep", entry.Slug);
        Assert.Equal("A fortress city in the northern mountains.", entry.Summary);
        Assert.Equal("founder", entry.CreatedBy);
        Assert.Equal(Timestamp, entry.CreatedUtc);
        Assert.Equal("founder", entry.ModifiedBy);
        Assert.Equal(Timestamp, entry.ModifiedUtc);
        Assert.False(entry.IsDeleted);
        Assert.Null(entry.DeletedUtc);
        Assert.Empty(entry.DomainEvents);
    }

    [Fact]
    public void Create_EmptyName_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateEntry(name: "   "));
    }

    [Theory]
    [InlineData("Ironkeep!")]
    [InlineData("Iron Keep")]
    [InlineData("")]
    public void Create_InvalidSlug_ThrowsDomainException(string slug)
    {
        Assert.Throws<DomainException>(() => CreateEntry(slug: slug));
    }

    [Fact]
    public void Create_SummaryExceedingMaxLength_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateEntry(summary: new string('s', 1001)));
    }

    [Fact]
    public void UpdateDetails_ValidInput_UpdatesFieldsAndAudit()
    {
        WorldEntry entry = CreateEntry();

        entry.UpdateDetails(
            "Ironkeep Rebuilt",
            "Rebuilt after the great fire.",
            "editor",
            LaterTimestamp);

        Assert.Equal("Ironkeep Rebuilt", entry.Name);
        Assert.Equal("Rebuilt after the great fire.", entry.Summary);
        Assert.Equal("editor", entry.ModifiedBy);
        Assert.Equal(LaterTimestamp, entry.ModifiedUtc);
        Assert.Equal("founder", entry.CreatedBy);
        Assert.Equal(Timestamp, entry.CreatedUtc);
    }

    [Fact]
    public void Archive_ValidInput_SetsDeletedStateAndAudit()
    {
        WorldEntry entry = CreateEntry();

        entry.Archive("admin", LaterTimestamp);

        Assert.True(entry.IsDeleted);
        Assert.Equal(LaterTimestamp, entry.DeletedUtc);
        Assert.Equal("admin", entry.ModifiedBy);
    }

    [Fact]
    public void Restore_ArchivedEntry_ClearsDeletedState()
    {
        WorldEntry entry = CreateEntry();
        entry.Archive("admin", LaterTimestamp);

        entry.Restore("owner", Timestamp);

        Assert.False(entry.IsDeleted);
        Assert.Null(entry.DeletedUtc);
    }
}
