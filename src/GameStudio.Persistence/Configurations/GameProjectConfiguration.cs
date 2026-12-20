using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameStudio.Persistence;

/// <summary>
/// The mapping of the <see cref="GameProject"/> aggregate.
/// </summary>
public sealed class GameProjectConfiguration : IEntityTypeConfiguration<GameProject>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameProject> builder)
    {
        builder.ToTable("game_projects");

        builder.HasKey(project => project.Id);

        builder.Property(project => project.Name)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(project => project.Slug)
            .HasConversion(slug => slug.Value, value => ProjectSlug.Create(value))
            .HasMaxLength(64)
            .IsRequired();

        builder.HasIndex(project => project.Slug)
            .IsUnique();

        builder.Property(project => project.Description)
            .HasMaxLength(2000);

        builder.Property(project => project.TargetAudience)
            .HasMaxLength(200);

        builder.Property(project => project.TargetPerformance)
            .HasMaxLength(200);

        builder.Property(project => project.CreatedBy)
            .HasMaxLength(100);

        builder.Property(project => project.ModifiedBy)
            .HasMaxLength(100);

        builder.Property(project => project.Genre)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(project => project.Scale)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(project => project.Engine)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(project => project.Perspective)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(project => project.Multiplayer)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(project => project.Complexity)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(project => project.VisualStyle)
            .HasConversion<string>()
            .HasMaxLength(32);

        // The read-only TargetPlatforms collection maps to its private
        // _targetPlatforms backing field and persists as a primitive
        // collection (a JSON column) of platform names. The element
        // conversion to string keeps the values human-readable and portable
        // between the SQLite test provider and the PostgreSQL production
        // provider, which both map the column to text JSON.
        builder.PrimitiveCollection(project => project.TargetPlatforms)
            .ElementType()
            .HasConversion(typeof(string));

        // Soft-delete query filters are configured here, in the entity
        // configurations, as the single place that owns them.
        builder.HasQueryFilter(project => !project.IsDeleted);
    }
}
