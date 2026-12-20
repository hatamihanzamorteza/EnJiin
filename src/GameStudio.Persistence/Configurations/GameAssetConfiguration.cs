using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameStudio.Persistence;

/// <summary>
/// The mapping of the <see cref="GameAsset"/> aggregate.
/// </summary>
public sealed class GameAssetConfiguration : IEntityTypeConfiguration<GameAsset>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameAsset> builder)
    {
        builder.ToTable("game_assets");

        builder.HasKey(asset => asset.Id);

        builder.Property(asset => asset.Category)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(asset => asset.Status)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(asset => asset.Name)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(asset => asset.Description)
            .HasMaxLength(4000);

        builder.Property(asset => asset.Requirements)
            .HasMaxLength(2000);

        builder.Property(asset => asset.Notes)
            .HasMaxLength(2000);

        builder.Property(asset => asset.CreatedBy)
            .HasMaxLength(100);

        builder.Property(asset => asset.ModifiedBy)
            .HasMaxLength(100);

        // The read-only References collection maps to its private _references
        // backing field and persists as a primitive collection (a JSON column
        // of strings), the same portable strategy as the project target
        // platforms: one mapping that the SQLite test provider and the
        // PostgreSQL production provider both translate to text JSON.
        builder.PrimitiveCollection(asset => asset.References);

        builder.HasOne<GameProject>()
            .WithMany()
            .HasForeignKey(asset => asset.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(asset => asset.ProjectId);

        builder.HasQueryFilter(asset => !asset.IsDeleted);
    }
}
