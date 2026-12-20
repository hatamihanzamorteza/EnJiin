using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameStudio.Persistence;

/// <summary>
/// The mapping of the <see cref="DocumentationEntry"/> registry entity.
/// </summary>
public sealed class DocumentationEntryConfiguration : IEntityTypeConfiguration<DocumentationEntry>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentationEntry> builder)
    {
        builder.ToTable("documentation_entries");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Area)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(entry => entry.RelativePath)
            .HasMaxLength(500)
            .IsRequired();

        builder.HasIndex(entry => entry.RelativePath);

        // Registry rows are replaced wholesale on regeneration and carry no
        // audit or archive state, so they cascade with their project and have
        // no soft-delete query filter.
        builder.HasOne<GameProject>()
            .WithMany()
            .HasForeignKey(entry => entry.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(entry => entry.ProjectId);
    }
}
