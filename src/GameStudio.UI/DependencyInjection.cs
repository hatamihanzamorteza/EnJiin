using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
using GameStudio.UI.Views;
using Microsoft.Extensions.DependencyInjection;

namespace GameStudio.UI;

/// <summary>
/// Registers the presentation services, view models and dialog windows of
/// the EnJiin desktop client. Call from the host composition root.
/// </summary>
public static class UIServiceCollectionExtensions
{
    /// <summary>Adds the UI services: singletons for navigation, active project, dialogs, settings and theming; transients for pages, the wizard, the dialog view models and the dialog windows.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddUi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IActiveProjectService, ActiveProjectService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<ISettingsService, JsonSettingsService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IComponentFileOperations, ComponentFileOperations>();
        services.AddSingleton<MainWindowViewModel>();

        services.AddTransient<DashboardViewModel>();
        services.AddTransient<ProjectsViewModel>();
        services.AddTransient<CharactersViewModel>();
        services.AddTransient<WorldViewModel>();
        services.AddTransient<AssetsViewModel>();
        services.AddTransient<DocumentationViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<ComponentStorageViewModel>();
        services.AddTransient<UpdatesSettingsViewModel>();
        services.AddTransient<DatabaseSettingsViewModel>();
        services.AddTransient<AboutViewModel>();
        services.AddTransient<DiagnosticsViewModel>();

        services.AddTransient<ProjectWizardViewModel>();
        services.AddTransient<BasicInfoStepViewModel>();
        services.AddTransient<GameScaleStepViewModel>();
        services.AddTransient<GameTypeStepViewModel>();
        services.AddTransient<TechnicalStepViewModel>();

        services.AddTransient<NewCharacterDialogViewModel>();
        services.AddTransient<RelationshipDialogViewModel>();
        services.AddTransient<WorldEntryDialogViewModel>();
        services.AddTransient<AssetDialogViewModel>();

        services.AddTransient<ProjectWizardDialog>();
        services.AddTransient<NewCharacterDialog>();
        services.AddTransient<RelationshipDialog>();
        services.AddTransient<WorldEntryDialog>();
        services.AddTransient<AssetDialog>();
        services.AddTransient<ConfirmDialog>();
        services.AddTransient<MessageDialog>();

        return services;
    }
}
