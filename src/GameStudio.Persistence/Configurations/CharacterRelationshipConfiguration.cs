using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameStudio.Persistence;

/// <summary>
/// The mapping of the <see cref="CharacterRelationship"/> aggregate.
/// </summary>
public sealed class CharacterRelationshipConfiguration : IEntityTypeConfiguration<CharacterRelationship>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CharacterRelationship> builder)
    {
        builder.ToTable("character_relationships");

        builder.HasKey(relationship => relationship.Id);

        builder.Property(relationship => relationship.Type)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(relationship => relationship.Sentiment)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(relationship => relationship.SourcePerspective)
            .HasMaxLength(2000)
            .IsRequired();

        builder.Property(relationship => relationship.CreatedBy)
            .HasMaxLength(100);

        builder.Property(relationship => relationship.ModifiedBy)
            .HasMaxLength(100);

        // No unique index on (SourceCharacterId, TargetCharacterId):
        // direction uniqueness is checked by the application layer, which
        // respects soft deletes. A database constraint would block recreating
        // a relationship whose archived row still occupies the slot.
        builder.HasOne<GameProject>()
            .WithMany()
            .HasForeignKey(relationship => relationship.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(relationship => relationship.ProjectId);

        builder.HasOne<Character>()
            .WithMany()
            .HasForeignKey(relationship => relationship.SourceCharacterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(relationship => relationship.SourceCharacterId);

        builder.HasOne<Character>()
            .WithMany()
            .HasForeignKey(relationship => relationship.TargetCharacterId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(relationship => relationship.TargetCharacterId);

        builder.HasQueryFilter(relationship => !relationship.IsDeleted);
    }
}
