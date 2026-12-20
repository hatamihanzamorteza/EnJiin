using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameStudio.Persistence;

/// <summary>
/// The mapping of the <see cref="WorldEntry"/> aggregate.
/// </summary>
public sealed class WorldEntryConfiguration : IEntityTypeConfiguration<WorldEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<WorldEntry> builder)
    {
        builder.ToTable("world_entries");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Kind)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(entry => entry.Name)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(entry => entry.Slug)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(entry => entry.Summary)
            .HasMaxLength(1000);

        builder.Property(entry => entry.CreatedBy)
            .HasMaxLength(100);

        builder.Property(entry => entry.ModifiedBy)
            .HasMaxLength(100);

        // Slug uniqueness is scoped to the project and kind: a location and a
        // faction of the same project may share a slug.
        builder.HasIndex(entry => new { entry.ProjectId, entry.Kind, entry.Slug })
            .IsUnique();

        builder.HasOne<GameProject>()
            .WithMany()
            .HasForeignKey(entry => entry.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(entry => entry.ProjectId);

        builder.HasQueryFilter(entry => !entry.IsDeleted);
    }
}
