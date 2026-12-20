using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameStudio.Persistence;

/// <summary>
/// The mapping of the <see cref="Character"/> aggregate.
/// </summary>
public sealed class CharacterConfiguration : IEntityTypeConfiguration<Character>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Character> builder)
    {
        builder.ToTable("characters");

        builder.HasKey(character => character.Id);

        builder.Property(character => character.Name)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(character => character.Slug)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(character => character.Summary)
            .HasMaxLength(1000);

        builder.Property(character => character.Role)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(character => character.CreatedBy)
            .HasMaxLength(100);

        builder.Property(character => character.ModifiedBy)
            .HasMaxLength(100);

        // Slug uniqueness is scoped to the project: two projects may each have
        // a character with the same slug.
        builder.HasIndex(character => new { character.ProjectId, character.Slug })
            .IsUnique();

        builder.HasOne<GameProject>()
            .WithMany()
            .HasForeignKey(character => character.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(character => character.ProjectId);

        builder.HasQueryFilter(character => !character.IsDeleted);
    }
}
