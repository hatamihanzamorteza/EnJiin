using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class ProjectSlugTests
{
    [Fact]
    public void Create_ValidSlug_ReturnsSlugWithValue()
    {
        ProjectSlug slug = ProjectSlug.Create("my-game");

        Assert.Equal("my-game", slug.Value);
        Assert.Equal("my-game", slug.ToString());
    }

    [Theory]
    [InlineData("My Game")]
    [InlineData("my_game")]
    [InlineData("Aaa")]
    [InlineData("a--")]
    [InlineData("-my-game")]
    [InlineData("my-game-")]
    [InlineData("")]
    public void Create_InvalidSlug_ThrowsDomainException(string slug)
    {
        Assert.Throws<DomainException>(() => ProjectSlug.Create(slug));
    }

    [Fact]
    public void Create_NullSlug_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => ProjectSlug.Create(null!));
    }

    [Fact]
    public void FromName_MessyName_GeneratesKebabCaseSlug()
    {
        ProjectSlug slug = ProjectSlug.FromName("My Game!!!");

        Assert.Equal("my-game", slug.Value);
    }

    [Fact]
    public void Equality_SameValue_SlugsAreEqual()
    {
        ProjectSlug first = ProjectSlug.Create("my-game");
        ProjectSlug second = ProjectSlug.Create("my-game");

        Assert.Equal(first, second);
        Assert.True(first == second);
        Assert.False(first != second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Equality_DifferentValues_SlugsAreNotEqual()
    {
        ProjectSlug first = ProjectSlug.Create("my-game");
        ProjectSlug second = ProjectSlug.Create("other-game");

        Assert.NotEqual(first, second);
        Assert.True(first != second);
        Assert.False(first == second);
    }

    [Fact]
    public void Equality_NullOperand_ComparesToNull()
    {
        ProjectSlug slug = ProjectSlug.Create("my-game");

        Assert.True(slug != null);
        Assert.False(slug == null);
    }
}
