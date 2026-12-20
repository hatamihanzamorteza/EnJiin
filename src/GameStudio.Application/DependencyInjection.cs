using Microsoft.Extensions.DependencyInjection;

namespace GameStudio.Application;

/// <summary>
/// Registers the application layer services in the dependency injection
/// container. Cross-layer infrastructure abstractions (IClock,
/// ICurrentUserContext, the repositories, IUnitOfWork,
/// IDocumentationGenerator, IFileStorage, IProjectWorkspaceLocator and
/// ITemplateProvider) are implemented and registered by the Infrastructure
/// and Persistence layers.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Adds the application layer services to the collection.
    /// </summary>
    /// <param name="services">The service collection to register in.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IProjectManagementService, ProjectManagementService>();
        services.AddScoped<ICharacterManagementService, CharacterManagementService>();
        services.AddScoped<IWorldService, WorldService>();
        services.AddScoped<IAssetManagementService, AssetManagementService>();
        services.AddScoped<IDocumentationService, DocumentationService>();

        return services;
    }
}
