using GameStudio.Application;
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
/// Builds the generic host for the desktop client: configuration (shipped
/// appsettings plus user settings overrides), the application, infrastructure,
/// persistence and UI layers.
/// </summary>
internal static class HostComposition
{
    public static IHost BuildHost()
    {
        var builder = Host.CreateApplicationBuilder();

        // appsettings.json ships with the executable; environment variables
        // (for example GAMESTUDIO_CONNECTION_STRING) apply on top of it.
        builder.Configuration.AddJsonFile(
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            optional: true,
            reloadOnChange: false);

        // User settings edited on the Settings page override the defaults.
        var userSettings = new JsonSettingsService().Load();
        var overrides = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(userSettings.ConnectionString))
        {
            overrides["ConnectionStrings:GameStudio"] = userSettings.ConnectionString;
        }

        if (!string.IsNullOrWhiteSpace(userSettings.WorkspaceRoot))
        {
            overrides["Workspace:RootPath"] = userSettings.WorkspaceRoot;
        }

        if (overrides.Count > 0)
        {
            builder.Configuration.AddInMemoryCollection(overrides);
        }

        builder.Services
            .AddApplication()
            .AddInfrastructure(builder.Configuration)
            .AddPersistence(builder.Configuration)
            .AddUi();

        builder.Logging.SetMinimumLevel(LogLevel.Information);

        return builder.Build();
    }
}
