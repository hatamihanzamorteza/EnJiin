using GameStudio.SharedKernel;
using Xunit;

namespace GameStudio.Domain.Tests;

public class CharacterRelationshipTests
{
    private static readonly Guid ProjectId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SourceCharacterId = new("22222222-2222-2222-2222-222222222222");
    private static readonly Guid TargetCharacterId = new("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset Timestamp = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LaterTimestamp = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    private static CharacterRelationship CreateRelationship(
        Guid? sourceCharacterId = null,
        Guid? targetCharacterId = null,
        string? sourcePerspective = null)
    {
        return CharacterRelationship.Create(
            ProjectId,
            sourceCharacterId ?? SourceCharacterId,
            targetCharacterId ?? TargetCharacterId,
            RelationshipType.Ally,
            RelationshipSentiment.Positive,
            sourcePerspective ?? "Aria trusts Bex with her life.",
            "founder",
            Timestamp);
    }

    [Fact]
    public void Create_SourceEqualsTarget_ThrowsDomainException()
    {
        DomainException exception = Assert.Throws<DomainException>(
            () => CreateRelationship(sourceCharacterId: SourceCharacterId, targetCharacterId: SourceCharacterId));

        Assert.Equal("A character cannot have a relationship with itself.", exception.Message);
    }

    [Fact]
    public void Create_ValidInput_StoresPerspectiveAndFields()
    {
        CharacterRelationship relationship = CreateRelationship();

        Assert.NotEqual(Guid.Empty, relationship.Id);
        Assert.Equal(ProjectId, relationship.ProjectId);
        Assert.Equal(SourceCharacterId, relationship.SourceCharacterId);
        Assert.Equal(TargetCharacterId, relationship.TargetCharacterId);
        Assert.Equal(RelationshipType.Ally, relationship.Type);
        Assert.Equal(RelationshipSentiment.Positive, relationship.Sentiment);
        Assert.Equal("Aria trusts Bex with her life.", relationship.SourcePerspective);
        Assert.Equal("founder", relationship.CreatedBy);
        Assert.Equal(Timestamp, relationship.CreatedUtc);
        Assert.Equal("founder", relationship.ModifiedBy);
        Assert.Equal(Timestamp, relationship.ModifiedUtc);
        Assert.False(relationship.IsDeleted);
        Assert.Null(relationship.DeletedUtc);
    }

    [Fact]
    public void Create_EmptyPerspective_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateRelationship(sourcePerspective: "   "));
    }

    [Fact]
    public void Create_PerspectiveExceedingMaxLength_ThrowsDomainException()
    {
        Assert.Throws<DomainException>(() => CreateRelationship(sourcePerspective: new string('p', 2001)));
    }

    [Fact]
    public void UpdatePerspective_ValidInput_UpdatesTypeSentimentAndAudit()
    {
        CharacterRelationship relationship = CreateRelationship();

        relationship.UpdatePerspective(
            RelationshipType.Rival,
            RelationshipSentiment.Mixed,
            "Aria no longer trusts Bex.",
            "editor",
            LaterTimestamp);

        Assert.Equal(RelationshipType.Rival, relationship.Type);
        Assert.Equal(RelationshipSentiment.Mixed, relationship.Sentiment);
        Assert.Equal("Aria no longer trusts Bex.", relationship.SourcePerspective);
        Assert.Equal("editor", relationship.ModifiedBy);
        Assert.Equal(LaterTimestamp, relationship.ModifiedUtc);
        Assert.Equal("founder", relationship.CreatedBy);
        Assert.Equal(Timestamp, relationship.CreatedUtc);
    }

    [Fact]
    public void Create_ReversePerspective_YieldsIndependentRelationship()
    {
        // Directional domain rule: A -> B and B -> A are two separate
        // instances that never mirror each other.
        CharacterRelationship forward = CreateRelationship();

        CharacterRelationship backward = CharacterRelationship.Create(
            ProjectId,
            TargetCharacterId,
            SourceCharacterId,
            RelationshipType.Rival,
            RelationshipSentiment.Negative,
            "Bex resents Aria.",
            "founder",
            Timestamp);

        Assert.NotSame(forward, backward);
        Assert.NotEqual(forward, backward);
        Assert.NotEqual(forward.GetHashCode(), backward.GetHashCode());

        Assert.Equal(SourceCharacterId, forward.SourceCharacterId);
        Assert.Equal(TargetCharacterId, forward.TargetCharacterId);
        Assert.Equal(TargetCharacterId, backward.SourceCharacterId);
        Assert.Equal(SourceCharacterId, backward.TargetCharacterId);

        Assert.Equal(RelationshipType.Ally, forward.Type);
        Assert.Equal(RelationshipType.Rival, backward.Type);
        Assert.Equal("Aria trusts Bex with her life.", forward.SourcePerspective);
        Assert.Equal("Bex resents Aria.", backward.SourcePerspective);
    }

    [Fact]
    public void UpdatePerspective_ForwardRelationship_DoesNotAffectReverseRelationship()
    {
        CharacterRelationship forward = CreateRelationship();
        CharacterRelationship backward = CharacterRelationship.Create(
            ProjectId,
            TargetCharacterId,
            SourceCharacterId,
            RelationshipType.Rival,
            RelationshipSentiment.Negative,
            "Bex resents Aria.",
            "founder",
            Timestamp);

        forward.UpdatePerspective(
            RelationshipType.Enemy,
            RelationshipSentiment.Negative,
            "Aria has cut all ties with Bex.",
            "editor",
            LaterTimestamp);

        Assert.Equal(RelationshipType.Enemy, forward.Type);
        Assert.Equal(RelationshipType.Rival, backward.Type);
        Assert.Equal("Bex resents Aria.", backward.SourcePerspective);
        Assert.Equal("founder", backward.ModifiedBy);
        Assert.Equal(Timestamp, backward.ModifiedUtc);
    }

    [Fact]
    public void Archive_ValidInput_SetsDeletedStateAndAudit()
    {
        CharacterRelationship relationship = CreateRelationship();

        relationship.Archive("admin", LaterTimestamp);

        Assert.True(relationship.IsDeleted);
        Assert.Equal(LaterTimestamp, relationship.DeletedUtc);
        Assert.Equal("admin", relationship.ModifiedBy);
    }

    [Fact]
    public void Restore_ArchivedRelationship_ClearsDeletedState()
    {
        CharacterRelationship relationship = CreateRelationship();
        relationship.Archive("admin", LaterTimestamp);

        relationship.Restore("owner", Timestamp);

        Assert.False(relationship.IsDeleted);
        Assert.Null(relationship.DeletedUtc);
    }
}
