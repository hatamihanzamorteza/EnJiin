using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using GameStudio.Desktop;
using GameStudio.Persistence;
using GameStudio.UI;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GameStudio.Desktop;

/// <summary>
/// Composition root of the desktop client: builds the generic host, wires
/// the shell window and runs optional startup work (theme from settings,
/// database migrations when enabled).
/// </summary>
public class App : Avalonia.Application
{
    private IHost? _host;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _host = HostComposition.BuildHost();
        var services = _host.Services;

        var settings = services.GetRequiredService<ISettingsService>().Load();
        services.GetRequiredService<IThemeService>().Apply(settings.ThemeMode);

        var mainWindow = new MainWindow
        {
            DataContext = services.GetRequiredService<MainWindowViewModel>(),
        };

        services.GetRequiredService<IDialogService>().SetOwnerResolver(() => mainWindow);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) =>
            {
                _host?.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                _host?.Dispose();
            };
        }

        if (settings.ApplyMigrationsOnStartup)
        {
            _ = RunStartupMigrationsAsync(services);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task RunStartupMigrationsAsync(IServiceProvider services)
    {
        try
        {
            await using var scope = services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<GameStudioDbContext>();
            await database.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
                services.GetRequiredService<ILogger<App>>().LogError(
                    ex, "Database migration on startup failed"));
        }
    }
}
