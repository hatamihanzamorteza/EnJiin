using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class GameAssetTests
{
    private static readonly Guid ProjectId = new("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Timestamp = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LaterTimestamp = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    private static GameAsset CreateAsset(IReadOnlyCollection<string>? references = null)
    {
        return GameAsset.Create(
            ProjectId,
            AssetCategory.Weapons,
            "Hero Sword",
            "The legendary blade of the protagonist.",
            AssetStatus.Concept,
            "Must glow in the dark.",
            "Rig to the hero skeleton.",
            references ?? ["concept-art/hero-sword.png"],
            "founder",
            Timestamp);
    }

    [Fact]
    public void Create_ValidInput_SetsAllFields()
    {
        GameAsset asset = CreateAsset();

        Assert.NotEqual(Guid.Empty, asset.Id);
        Assert.Equal(ProjectId, asset.ProjectId);
        Assert.Equal(AssetCategory.Weapons, asset.Category);
        Assert.Equal("Hero Sword", asset.Name);
        Assert.Equal("The legendary blade of the protagonist.", asset.Description);
        Assert.Equal(AssetStatus.Concept, asset.Status);
        Assert.Equal("Must glow in the dark.", asset.Requirements);
        Assert.Equal("Rig to the hero skeleton.", asset.Notes);
        Assert.Equal("concept-art/hero-sword.png", Assert.Single(asset.References));
        Assert.Equal("founder", asset.CreatedBy);
        Assert.Equal(Timestamp, asset.CreatedUtc);
        Assert.Equal("founder", asset.ModifiedBy);
        Assert.Equal(Timestamp, asset.ModifiedUtc);
        Assert.False(asset.IsDeleted);
        Assert.Null(asset.DeletedUtc);
    }

    [Fact]
    public void Create_EmptyName_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => GameAsset.Create(
            ProjectId,
            AssetCategory.Weapons,
            "   ",
            "Description.",
            AssetStatus.Proposed,
            "Requirements.",
            "Notes.",
            [],
            "founder",
            Timestamp));
    }

    [Fact]
    public void Create_DescriptionExceedingMaxLength_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => GameAsset.Create(
            ProjectId,
            AssetCategory.Weapons,
            "Hero Sword",
            new string('d', 4001),
            AssetStatus.Proposed,
            "Requirements.",
            "Notes.",
            [],
            "founder",
            Timestamp));
    }

    [Fact]
    public void Create_TooManyReferences_ThrowsDomainException()
    {
        string[] references = Enumerable.Range(1, 21)
            .Select(index => $"reference-{index}")
            .ToArray();

        Assert.Throws<DomainException>(() => CreateAsset(references: references));
    }

    [Fact]
    public void Create_ReferenceExceedingMaxLength_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateAsset(references: [new string('r', 501)]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_EmptyReference_ThrowsDomainException(string reference)
    {
        Assert.Throws<DomainException>(() => CreateAsset(references: [reference]));
    }

    [Fact]
    public void Create_ReferencesAtLimits_AreAccepted()
    {
        string[] references = Enumerable.Range(1, 20)
            .Select(index => new string('r', 25) + index)
            .ToArray();

        GameAsset asset = CreateAsset(references: references);

        Assert.Equal(20, asset.References.Count);
    }

    [Fact]
    public void Update_ValidInput_UpdatesFieldsReferencesAndAudit()
    {
        GameAsset asset = CreateAsset();

        asset.Update(
            "Hero Sword V2",
            "A refined blade.",
            AssetStatus.InProgress,
            "Must glow and hum.",
            "New rig notes.",
            ["model/hero-sword-v2.glb", "textures/blade.png"],
            "editor",
            LaterTimestamp);

        Assert.Equal("Hero Sword V2", asset.Name);
        Assert.Equal("A refined blade.", asset.Description);
        Assert.Equal(AssetStatus.InProgress, asset.Status);
        Assert.Equal("Must glow and hum.", asset.Requirements);
        Assert.Equal("New rig notes.", asset.Notes);
        Assert.Equal(2, asset.References.Count);
        Assert.Contains("model/hero-sword-v2.glb", asset.References);
        Assert.Contains("textures/blade.png", asset.References);
        Assert.Equal("editor", asset.ModifiedBy);
        Assert.Equal(LaterTimestamp, asset.ModifiedUtc);
        Assert.Equal("founder", asset.CreatedBy);
        Assert.Equal(Timestamp, asset.CreatedUtc);
    }

    [Fact]
    public void Update_TooManyReferences_ThrowsDomainException()
    {
        GameAsset asset = CreateAsset();
        string[] references = Enumerable.Range(1, 21)
            .Select(index => $"reference-{index}")
            .ToArray();

        Assert.Throws<DomainException>(() => asset.Update(
            "Hero Sword",
            "Description.",
            AssetStatus.Review,
            "Requirements.",
            "Notes.",
            references,
            "editor",
            LaterTimestamp));
    }

    [Fact]
    public void Archive_ValidInput_SetsDeletedStateAndAudit()
    {
        GameAsset asset = CreateAsset();

        asset.Archive("admin", LaterTimestamp);

        Assert.True(asset.IsDeleted);
        Assert.Equal(LaterTimestamp, asset.DeletedUtc);
        Assert.Equal("admin", asset.ModifiedBy);
    }

    [Fact]
    public void Restore_ArchivedAsset_ClearsDeletedState()
    {
        GameAsset asset = CreateAsset();
        asset.Archive("admin", LaterTimestamp);

        asset.Restore("owner", Timestamp);

        Assert.False(asset.IsDeleted);
        Assert.Null(asset.DeletedUtc);
    }
}
