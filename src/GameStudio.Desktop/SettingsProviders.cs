using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.Infrastructure.Database;
using GameStudio.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GameStudio.Desktop;

/// <summary>
/// The desktop implementations of the settings ports: opening folders
/// and links through the shell, the clipboard, the database status
/// snapshot from the resolved roots, the about facts from the build,
/// the redacted diagnostics from the startup context, and the update
/// check through the same update service the banner and the command
/// line use. The logic that used to live in the failure window's
/// code-behind moved here and behind the ports, so the views stay free
/// of it.
/// </summary>
internal static class SettingsProviders
{
    /// <summary>
    /// Registers the settings ports against the resolved startup
    /// context.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="context">The startup context with the resolved roots.</param>
    public static void AddSettingsProviders(this IServiceCollection services, StartupContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(context);

        services.AddSingleton<IHostIntegration, ShellHostIntegration>();
        services.AddSingleton<IDiagnosticsProvider>(_ => new StartupDiagnosticsProvider(context));

        var stateRoot = context.Storage!.StateRoot;
        var componentsRoot = context.Storage.ComponentsRoot;
        services.AddSingleton<IDatabaseStatusProvider>(_ => new ManagedDatabaseStatusProvider(stateRoot));
        services.AddSingleton<IAboutInfoProvider, DesktopAboutInfoProvider>();

        services.AddSingleton<Func<IComponentService>>(_ => () =>
        {
            var policy = GameStudio.Platform.Policy.MachinePolicy.Load();
            var settings = new JsonSettingsService(stateRoot).Load();
            return Startup.ComponentServiceBuilder.Build(componentsRoot, settings, policy, stateRoot);
        });

        services.AddSingleton<IUpdateSettingsService>(sp => new UpdateServiceAdapter(
            sp.GetRequiredService<IUpdateService>(),
            sp.GetRequiredService<IUpdateStateStore>()));
    }

    /// <summary>
    /// Opens directories and links through the OS shell; the clipboard
    /// goes through the main window on its UI thread.
    /// </summary>
    private sealed class ShellHostIntegration : IHostIntegration
    {
        public void OpenDirectory(string path)
        {
            StartShell(path);
        }

        public void OpenLink(string url)
        {
            StartShell(url);
        }

        public void CopyToClipboard(string text)
        {
            ArgumentException.ThrowIfNullOrEmpty(text);

            if (Dispatcher.UIThread.CheckAccess())
            {
                Copy(text);
            }
            else
            {
                // The settings commands run on the UI thread; this branch
                // is the safety net for callers from a worker.
                Dispatcher.UIThread.Post(() => Copy(text));
            }
        }

        private static void Copy(string text)
        {
            if (GetMainWindow()?.Clipboard is { } clipboard)
            {
                clipboard.SetTextAsync(text);
            }
        }

        private static Window? GetMainWindow()
        {
            return Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow
                : null;
        }

        private static void StartShell(string target)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo
                {
                    FileName = target,
                    UseShellExecute = true,
                });
            }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
            {
                // Opening is best-effort; the path is always shown in
                // the settings text as well.
            }
        }
    }

    /// <summary>
    /// The database snapshot from the resolved state root: the mode, the
    /// cluster's PG_VERSION major and the backup directory.
    /// </summary>
    private sealed class ManagedDatabaseStatusProvider(string stateRoot) : IDatabaseStatusProvider
    {
        public DatabaseStatusSnapshot GetStatus()
        {
            var settings = new JsonSettingsService(stateRoot).Load();
            var dataDirectory = PostgresCluster.GetDataDirectory(stateRoot);
            return new DatabaseStatusSnapshot(
                settings.DatabaseMode,
                PostgresCluster.TryReadMajor(dataDirectory),
                dataDirectory,
                Path.Combine(Path.GetDirectoryName(dataDirectory)!, "backups"));
        }
    }

    /// <summary>
    /// The about facts: the product version, the source revision from
    /// the assembly metadata, the licence, and the shipped compliance
    /// documents.
    /// </summary>
    private sealed class DesktopAboutInfoProvider : IAboutInfoProvider
    {
        public AboutInfo Load()
        {
            return new AboutInfo(
                ProductInfo.InformationalVersion,
                ReadSourceRevision(),
                "EnJiin is proprietary software. The full licence text ships with the installation, " +
                "alongside the third-party notices and the SBOM.",
                ExistingOrNull("LICENSE.txt"),
                ExistingOrNull("THIRD-PARTY-NOTICES.txt"),
                ExistingOrNull("sbom.json"));
        }

        private static string? ReadSourceRevision()
        {
            // MinVer embeds the commit as build metadata in the
            // informational version (x.y.z+HASH).
            var version = ProductInfo.InformationalVersion;
            var plus = version.IndexOf('+');
            return plus >= 0 && version.Length > plus + 1 ? version[(plus + 1)..] : null;
        }

        private static string? ExistingOrNull(string fileName)
        {
            var path = Path.Combine(AppContext.BaseDirectory, fileName);
            return File.Exists(path) ? path : null;
        }
    }

    /// <summary>
    /// The redacted diagnostics through the startup context that already
    /// builds them for the failure window.
    /// </summary>
    private sealed class StartupDiagnosticsProvider(StartupContext context) : IDiagnosticsProvider
    {
        public string? LogDirectory => context.FileLog is null
            ? null
            : Path.GetDirectoryName(context.FileLog.CurrentFilePath);

        public string BuildRedactedDiagnostics()
        {
            return context.BuildDiagnostics();
        }
    }

    /// <summary>
    /// The settings-page update check through the shared update service
    /// and the persisted state.
    /// </summary>
    private sealed class UpdateServiceAdapter(IUpdateService updates, IUpdateStateStore state) : IUpdateSettingsService
    {
        public DateTimeOffset? LastCheckUtc => state.Load().LastCheckUtc;

        public async Task<UpdateAvailability> CheckNowAsync(CancellationToken cancellationToken)
        {
            var availability = await updates.CheckForUpdateAsync(cancellationToken).ConfigureAwait(true);
            var record = state.Load();
            state.Save(record with
            {
                LastCheckUtc = DateTimeOffset.UtcNow,
                ConsecutiveFailures = availability.FailureReason is null ? 0 : record.ConsecutiveFailures + 1,
                LastFailureReason = availability.FailureReason,
            });
            return availability;
        }
    }
}
