using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class CharacterTests
{
    private static readonly Guid ProjectId = new("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Timestamp = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LaterTimestamp = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    private static Character CreateCharacter(
        string? name = null,
        string? slug = null,
        int? age = 28,
        string? summary = null)
    {
        return Character.Create(
            ProjectId,
            name ?? "Aria",
            slug ?? "aria",
            isPlayableCharacter: true,
            age,
            CharacterRole.Protagonist,
            summary ?? "The hero of the story.",
            "founder",
            Timestamp);
    }

    [Fact]
    public void Create_ValidInput_SetsAllFieldsAndRaisesEvent()
    {
        Character character = CreateCharacter();

        Assert.NotEqual(Guid.Empty, character.Id);
        Assert.Equal(ProjectId, character.ProjectId);
        Assert.Equal("Aria", character.Name);
        Assert.Equal("aria", character.Slug);
        Assert.True(character.IsPlayableCharacter);
        Assert.Equal(28, character.Age);
        Assert.Equal(CharacterRole.Protagonist, character.Role);
        Assert.Equal("The hero of the story.", character.Summary);
        Assert.Equal("founder", character.CreatedBy);
        Assert.Equal(Timestamp, character.CreatedUtc);
        Assert.Equal("founder", character.ModifiedBy);
        Assert.Equal(Timestamp, character.ModifiedUtc);
        Assert.False(character.IsDeleted);
        Assert.Null(character.DeletedUtc);

        CharacterCreatedDomainEvent created = Assert.IsType<CharacterCreatedDomainEvent>(
            Assert.Single(character.DomainEvents));

        Assert.Equal(ProjectId, created.ProjectId);
        Assert.Equal(character.Id, created.CharacterId);
        Assert.Equal("Aria", created.Name);
    }

    [Fact]
    public void Create_NegativeAge_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateCharacter(age: -1));
    }

    [Fact]
    public void Create_AgeAbove200_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateCharacter(age: 201));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(200)]
    public void Create_BoundaryAge_AcceptsValue(int age)
    {
        Character character = CreateCharacter(age: age);

        Assert.Equal(age, character.Age);
    }

    [Fact]
    public void Create_UnknownAge_StoresNull()
    {
        Character character = CreateCharacter(age: null);

        Assert.Null(character.Age);
    }

    [Fact]
    public void Create_EmptyName_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateCharacter(name: "   "));
    }

    [Theory]
    [InlineData("Aria")]
    [InlineData("aria the hero")]
    [InlineData("")]
    public void Create_InvalidSlug_ThrowsDomainException(string slug)
    {
        Assert.Throws<DomainException>(() => CreateCharacter(slug: slug));
    }

    [Fact]
    public void Create_EmptyProjectId_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => Character.Create(
            Guid.Empty,
            "Aria",
            "aria",
            isPlayableCharacter: true,
            28,
            CharacterRole.Protagonist,
            "The hero of the story.",
            "founder",
            Timestamp));
    }

    [Fact]
    public void UpdateProfile_ValidInput_UpdatesFieldsAndAudit()
    {
        Character character = CreateCharacter();

        character.UpdateProfile(
            "Aria the Redeemed",
            isPlayableCharacter: false,
            30,
            CharacterRole.Mentor,
            "Now guiding the next generation.",
            "editor",
            LaterTimestamp);

        Assert.Equal("Aria the Redeemed", character.Name);
        Assert.False(character.IsPlayableCharacter);
        Assert.Equal(30, character.Age);
        Assert.Equal(CharacterRole.Mentor, character.Role);
        Assert.Equal("Now guiding the next generation.", character.Summary);
        Assert.Equal("editor", character.ModifiedBy);
        Assert.Equal(LaterTimestamp, character.ModifiedUtc);
        Assert.Equal("founder", character.CreatedBy);
        Assert.Equal(Timestamp, character.CreatedUtc);
    }

    [Fact]
    public void UpdateProfile_NegativeAge_ThrowsDomainException()
    {
        Character character = CreateCharacter();

        Assert.Throws<DomainException>(() => character.UpdateProfile(
            "Aria",
            isPlayableCharacter: true,
            -5,
            CharacterRole.Protagonist,
            "Summary.",
            "editor",
            LaterTimestamp));
    }

    [Fact]
    public void Archive_ValidInput_SetsDeletedStateAndAudit()
    {
        Character character = CreateCharacter();

        character.Archive("admin", LaterTimestamp);

        Assert.True(character.IsDeleted);
        Assert.Equal(LaterTimestamp, character.DeletedUtc);
        Assert.Equal("admin", character.ModifiedBy);
        Assert.Equal(LaterTimestamp, character.ModifiedUtc);
    }

    [Fact]
    public void Restore_ArchivedCharacter_ClearsDeletedState()
    {
        Character character = CreateCharacter();
        character.Archive("admin", LaterTimestamp);

        character.Restore("owner", Timestamp);

        Assert.False(character.IsDeleted);
        Assert.Null(character.DeletedUtc);
    }
}
