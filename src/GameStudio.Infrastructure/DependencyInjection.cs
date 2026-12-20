using GameStudio.Application;
using GameStudio.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GameStudio.Infrastructure;

/// <summary>
/// Registers the Infrastructure layer services: the clock, the local user
/// context, file storage, the workspace locator, the template provider and
/// the documentation generator.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Infrastructure layer services to the collection and binds the
    /// workspace and template options from configuration.
    /// </summary>
    /// <param name="services">The service collection to register in.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The service collection, for chaining.</returns>
    /// <remarks>
    /// Hosts replace the <see cref="ICurrentUserContext"/> registration with
    /// a real identity source when authentication arrives.
    /// </remarks>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<WorkspaceOptions>()
            .Configure(options => options.RootPath =
                configuration[$"{WorkspaceOptions.SectionName}:{nameof(WorkspaceOptions.RootPath)}"] ?? options.RootPath);

        services.AddOptions<TemplateOptions>()
            .Configure(options => options.RootPath =
                configuration[$"{TemplateOptions.SectionName}:{nameof(TemplateOptions.RootPath)}"] ?? options.RootPath);

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ICurrentUserContext, LocalCurrentUserContext>();
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<IProjectWorkspaceLocator, ProjectWorkspaceLocator>();
        services.AddSingleton<ITemplateProvider, TemplateProvider>();
        services.AddScoped<IDocumentationGenerator, DocumentationGenerator>();

        return services;
    }
}
