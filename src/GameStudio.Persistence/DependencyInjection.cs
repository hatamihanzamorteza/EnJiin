using GameStudio.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GameStudio.Persistence;

/// <summary>
/// Registers the Persistence layer services: the database context with its
/// audit interceptor, the repositories and the unit of work.
/// </summary>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Persistence layer services to the collection.
    /// </summary>
    /// <param name="services">The service collection to register in.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<GameStudioDbContext>((sp, options) =>
        {
            string? connectionString = configuration.GetConnectionString("GameStudio")
                ?? throw new InvalidOperationException(
                    "Connection string 'GameStudio' is not configured.");

            options.UseNpgsql(connectionString);
            options.AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
        });

        services.AddScoped<IGameProjectRepository, GameProjectRepository>();
        services.AddScoped<ICharacterRepository, CharacterRepository>();
        services.AddScoped<ICharacterRelationshipRepository, CharacterRelationshipRepository>();
        services.AddScoped<IWorldEntryRepository, WorldEntryRepository>();
        services.AddScoped<IGameAssetRepository, GameAssetRepository>();
        services.AddScoped<IDocumentationRepository, DocumentationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        return services;
    }
}
