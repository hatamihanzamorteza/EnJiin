using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class SlugTests
{
    [Fact]
    public void TryGenerate_MessyName_ProducesKebabCaseSlug()
    {
        bool success = Slug.TryGenerate("My Game!!!", out string slug);

        Assert.True(success);
        Assert.Equal("my-game", slug);
    }

    [Fact]
    public void TryGenerate_LeadingAndTrailingSeparators_AreTrimmed()
    {
        bool success = Slug.TryGenerate("  -- My Game --  ", out string slug);

        Assert.True(success);
        Assert.Equal("my-game", slug);
    }

    [Fact]
    public void TryGenerate_NameWithUppercaseLetters_IsLowercased()
    {
        bool success = Slug.TryGenerate("IronKeep", out string slug);

        Assert.True(success);
        Assert.Equal("ironkeep", slug);
    }

    [Fact]
    public void TryGenerate_NameWithNonAsciiCharacters_ReplacesWithHyphen()
    {
        bool success = Slug.TryGenerate("Pokémon Legends", out string slug);

        Assert.True(success);
        Assert.Equal("pok-mon-legends", slug);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData("...")]
    public void TryGenerate_NameWithoutSlugContent_ReturnsFalse(string? name)
    {
        Assert.False(Slug.TryGenerate(name, out string slug));
        Assert.Equal(string.Empty, slug);
    }

    [Fact]
    public void TryGenerate_NameBeyondMaxLength_ReturnsFalse()
    {
        Assert.False(Slug.TryGenerate(new string('a', 65), out _));
    }

    [Fact]
    public void TryGenerate_NameAtMaxLength_Succeeds()
    {
        string maxLengthName = new('a', 64);

        Assert.True(Slug.TryGenerate(maxLengthName, out string slug));
        Assert.Equal(maxLengthName, slug);
    }

    [Fact]
    public void Generate_ValidName_ReturnsSlug()
    {
        Assert.Equal("my-game", Slug.Generate("My Game"));
    }

    [Fact]
    public void Generate_NameWithoutSlugContent_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Slug.Generate("!!!"));
    }

    [Fact]
    public void Generate_NameBeyondMaxLength_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Slug.Generate(new string('a', 65)));
    }

    [Theory]
    [InlineData("aaa-bbb-123")]
    [InlineData("a")]
    [InlineData("0")]
    [InlineData("0-9")]
    [InlineData("my-game")]
    public void IsValid_ValidSlug_ReturnsTrue(string value)
    {
        Assert.True(Slug.IsValid(value));
    }

    [Theory]
    [InlineData("Aaa")]
    [InlineData("a--")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("-abc")]
    [InlineData("abc-")]
    [InlineData("a b")]
    [InlineData("a_b")]
    [InlineData("abc\n")]
    public void IsValid_InvalidSlug_ReturnsFalse(string? value)
    {
        Assert.False(Slug.IsValid(value));
    }

    [Fact]
    public void IsValid_SlugBeyondMaxLength_ReturnsFalse()
    {
        Assert.False(Slug.IsValid(new string('a', 65)));
    }

    [Fact]
    public void IsValid_SlugAtMaxLength_ReturnsTrue()
    {
        Assert.True(Slug.IsValid(new string('a', 64)));
    }
}
