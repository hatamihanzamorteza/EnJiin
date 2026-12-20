using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class DocumentationEntryTests
{
    private static readonly Guid ProjectId = new("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Timestamp = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LaterTimestamp = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidInput_SetsAllFields()
    {
        DocumentationEntry entry = DocumentationEntry.Create(
            ProjectId,
            DocumentationArea.Game,
            "ProjectDocumentation/game/overview.md",
            Timestamp);

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal(ProjectId, entry.ProjectId);
        Assert.Equal(DocumentationArea.Game, entry.Area);
        Assert.Equal("ProjectDocumentation/game/overview.md", entry.RelativePath);
        Assert.Equal(Timestamp, entry.GeneratedUtc);
        Assert.Empty(entry.DomainEvents);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("/abs/path")]
    [InlineData("C:\\evil")]
    [InlineData("C:/evil")]
    [InlineData("\\evil")]
    [InlineData("..")]
    [InlineData("game/../../evil")]
    [InlineData("nested/..\\..\\evil")]
    [InlineData("   ")]
    public void Create_InvalidRelativePath_ThrowsDomainException(string relativePath)
    {
        Assert.Throws<DomainException>(() => DocumentationEntry.Create(
            ProjectId,
            DocumentationArea.Game,
            relativePath,
            Timestamp));
    }

    [Fact]
    public void Create_RelativePathExceedingMaxLength_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => DocumentationEntry.Create(
            ProjectId,
            DocumentationArea.Game,
            new string('p', 501),
            Timestamp));
    }

    [Fact]
    public void Create_EmptyProjectId_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => DocumentationEntry.Create(
            Guid.Empty,
            DocumentationArea.Game,
            "ProjectDocumentation/game/overview.md",
            Timestamp));
    }

    [Fact]
    public void Create_PathWithDotSegment_IsAcceptedAsRelative()
    {
        DocumentationEntry entry = DocumentationEntry.Create(
            ProjectId,
            DocumentationArea.Assets,
            "./Assets/Characters/hero.png",
            Timestamp);

        Assert.Equal("./Assets/Characters/hero.png", entry.RelativePath);
    }

    [Fact]
    public void MarkRegenerated_NewTimestamp_UpdatesGeneratedUtc()
    {
        DocumentationEntry entry = DocumentationEntry.Create(
            ProjectId,
            DocumentationArea.Game,
            "ProjectDocumentation/game/overview.md",
            Timestamp);

        entry.MarkRegenerated(LaterTimestamp);

        Assert.Equal(LaterTimestamp, entry.GeneratedUtc);
    }
}
