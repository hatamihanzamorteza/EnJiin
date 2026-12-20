using GameStudio.Domain;
using GameStudio.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Tests of the EF Core model: entity types, string-backed enum columns and
/// the unique indexes.
/// </summary>
public sealed class ModelBuilderTests
{
    [Fact]
    public void ModelBuilder_BuildsAllEntityTypes()
    {
        using SqliteTestDatabase database = new();
        using GameStudioDbContext context = database.CreateContext();

        IModel model = context.Model;

        Assert.NotNull(model.FindEntityType(typeof(GameProject)));
        Assert.NotNull(model.FindEntityType(typeof(Character)));
        Assert.NotNull(model.FindEntityType(typeof(CharacterRelationship)));
        Assert.NotNull(model.FindEntityType(typeof(WorldEntry)));
        Assert.NotNull(model.FindEntityType(typeof(GameAsset)));
        Assert.NotNull(model.FindEntityType(typeof(DocumentationEntry)));

        // Enum properties are stored as strings.
        IEntityType project = model.FindEntityType(typeof(GameProject))!;
        Assert.Equal(typeof(string), project.FindProperty(nameof(GameProject.Genre))!.GetProviderClrType());
        Assert.Equal(typeof(string), project.FindProperty(nameof(GameProject.Scale))!.GetProviderClrType());
        Assert.Equal(typeof(string), project.FindProperty(nameof(GameProject.Engine))!.GetProviderClrType());

        IEntityType character = model.FindEntityType(typeof(Character))!;
        Assert.Equal(typeof(string), character.FindProperty(nameof(Character.Role))!.GetProviderClrType());

        IEntityType asset = model.FindEntityType(typeof(GameAsset))!;
        Assert.Equal(typeof(string), asset.FindProperty(nameof(GameAsset.Category))!.GetProviderClrType());
        Assert.Equal(typeof(string), asset.FindProperty(nameof(GameAsset.Status))!.GetProviderClrType());

        IEntityType entry = model.FindEntityType(typeof(WorldEntry))!;
        Assert.Equal(typeof(string), entry.FindProperty(nameof(WorldEntry.Kind))!.GetProviderClrType());

        IEntityType documentation = model.FindEntityType(typeof(DocumentationEntry))!;
        Assert.Equal(typeof(string), documentation.FindProperty(nameof(DocumentationEntry.Area))!.GetProviderClrType());

        // The project slug carries a unique index.
        Assert.Contains(
            project.GetIndexes(),
            index => index.IsUnique
                && index.Properties.Count == 1
                && index.Properties[0].Name == nameof(GameProject.Slug));

        // Slug uniqueness of characters is scoped to the project.
        Assert.Contains(
            character.GetIndexes(),
            index => index.IsUnique
                && index.Properties.Select(property => property.Name).SequenceEqual(
                    [nameof(Character.ProjectId), nameof(Character.Slug)]));

        // The soft-delete query filters live on the aggregates, not on the
        // documentation registry.
        Assert.NotEmpty(project.GetDeclaredQueryFilters());
        Assert.NotEmpty(character.GetDeclaredQueryFilters());
        Assert.NotEmpty(asset.GetDeclaredQueryFilters());
        Assert.Empty(documentation.GetDeclaredQueryFilters());
    }

    [Fact]
    public void ModelBuilder_BuildsForNpgsqlProvider()
    {
        // The production provider must build the same model without a
        // connection; this catches mapping incompatibilities between the
        // SQLite test provider and PostgreSQL upfront.
        DbContextOptionsBuilder<GameStudioDbContext> builder = new();
        builder.UseNpgsql("Host=localhost;Port=5432;Database=gamestudio;Username=gamestudio;Password=gamestudio");

        using GameStudioDbContext context = new(builder.Options);

        IModel model = context.Model;

        Assert.Equal(6, model.GetEntityTypes().Count());
        Assert.NotNull(model.FindEntityType(typeof(GameProject))!
            .FindProperty(nameof(GameProject.TargetPlatforms)));
    }
}
