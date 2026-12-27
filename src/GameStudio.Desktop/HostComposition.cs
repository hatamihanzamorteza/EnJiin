using GameStudio.Application;
using GameStudio.Desktop.Logging;
using GameStudio.Desktop.Startup;
using GameStudio.Infrastructure;
using GameStudio.Persistence;
using GameStudio.UI;
using GameStudio.UI.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GameStudio.Desktop;

/// <summary>
/// Builds the generic host for the desktop client from the state the
/// startup pipeline resolved: configuration from the shipped appsettings
/// plus environment variables, then the settings-derived overrides
/// (workspace root, external connection string) and the file log opened
/// during startup.
/// </summary>
internal static class HostComposition
{
    public static IHost BuildHost(StartupContext context)
    {
        var builder = Host.CreateApplicationBuilder();

        // appsettings.json ships with the executable. It contains no
        // credentials: development values live only in
        // appsettings.Development.json and docker-compose.yml.
        builder.Configuration.AddJsonFile(
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            optional: true,
            reloadOnChange: false);

        // Development overrides (docker compose database) apply only in
        // the development environment.
        builder.Configuration.AddJsonFile(
            Path.Combine(AppContext.BaseDirectory, "appsettings.Development.json"),
            optional: true,
            reloadOnChange: false);

        var overrides = new Dictionary<string, string?>();

        // A connection string validated by the startup pipeline wins;
        // GAMESTUDIO_CONNECTION_STRING remains the escape hatch for
        // development and CI.
        var environmentConnection = Environment.GetEnvironmentVariable("GAMESTUDIO_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(context.DatabaseConnectionString))
        {
            overrides["ConnectionStrings:GameStudio"] = context.DatabaseConnectionString;
        }
        else if (!string.IsNullOrWhiteSpace(environmentConnection))
        {
            overrides["ConnectionStrings:GameStudio"] = environmentConnection;
        }

        // The workspace root is always an absolute, user-chosen path by
        // this point; nothing downstream resolves relative paths.
        overrides[$"{WorkspaceOptions.SectionName}:{nameof(WorkspaceOptions.RootPath)}"] =
            context.Storage?.WorkspaceRoot;

        if (context.FileLog is not null)
        {
            overrides[$"{TemplateOptions.SectionName}:{nameof(TemplateOptions.UserRootPath)}"] =
                Path.Combine(context.Storage!.StateRoot, "user-templates");
        }

        builder.Configuration.AddInMemoryCollection(overrides);

        builder.Services
            .AddApplication()
            .AddInfrastructure(builder.Configuration)
            .AddPersistence(builder.Configuration)
            .AddUi();

        // The settings and secret services are rooted at the resolved
        // state directory.
        if (context.Storage is not null)
        {
            var stateRoot = context.Storage.StateRoot;
            builder.Services.AddSingleton<ISettingsService>(_ => new JsonSettingsService(stateRoot));
            builder.Services.AddSecretStore(stateRoot);

            // The settings pages' ports: the shell, the database
            // snapshot, the about facts, the diagnostics and the update
            // check - all against the same resolved roots and services.
            builder.Services.AddSettingsProviders(context);

            // The update subsystem: the Velopack adapter (Infrastructure),
            // the persisted check/health state, and the policy coordinator
            // (Application, no Velopack types). The channel comes from the
            // machine policy or the user's settings, resolved once here.
            var policy = GameStudio.Platform.Policy.MachinePolicy.Load();
            var settings = context.Settings;
            var channel = UpdateWatcher.EffectiveChannel(
                policy.UpdateChannel,
                settings?.UpdateChannel ?? GameStudio.UI.Services.AppSettings.DefaultUpdateChannel);
            builder.Services.AddSingleton<GameStudio.Application.IUpdateStateStore>(_ =>
                new GameStudio.Infrastructure.Updates.UpdateStateStore(stateRoot));
            builder.Services.AddSingleton<GameStudio.Application.IUpdateService>(sp =>
                new GameStudio.Infrastructure.Updates.VelopackUpdateService(
                    channel,
                    policy.UpdateFeedUrl,
                    policy.Offline == true,
                    sp.GetService<ILogger<GameStudio.Infrastructure.Updates.VelopackUpdateService>>()));
            builder.Services.AddSingleton(sp => new GameStudio.Application.UpdateCoordinator(
                sp.GetRequiredService<GameStudio.Application.IUpdateService>(),
                sp.GetRequiredService<GameStudio.Application.IUpdateStateStore>()));
        }

        if (context.FileLog is not null)
        {
            builder.Logging.AddProvider(new FileLoggerProvider(context.FileLog));
        }

        builder.Logging.SetMinimumLevel(LogLevel.Information);

        return builder.Build();
    }
}
