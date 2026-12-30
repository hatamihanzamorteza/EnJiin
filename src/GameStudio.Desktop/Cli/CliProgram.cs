using GameStudio.Application;
using GameStudio.Components.Manifest;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.Cli;

using GameStudio.Desktop.Startup;

/// <summary>
/// The command-line surface of the same executable: component
/// management, updates and diagnostics, without starting the UI. A
/// recognized subcommand runs headlessly and returns an exit code;
/// anything else returns null and the desktop app starts.
///
///   EnJiin components list
///   EnJiin components verify [id]
///   EnJiin components scan [id]
///   EnJiin components install
///   EnJiin components import &lt;id&gt; &lt;version&gt; &lt;path&gt; &lt;entry-point&gt;
///   EnJiin components gc
///   EnJiin update check|download|apply|status [--channel ...] [--json] [--no-restart]
///   EnJiin diagnose
///
/// The commands share the production services the GUI startup uses:
/// the same embedded manifest, the same machine policy, the same
/// registry-aware discovery, the same signed-catalog verification and,
/// for update, the same coordinator and feed the watcher and banner
/// use (ADR 0011).
/// </summary>
public static class CliProgram
{
    /// <summary>
    /// Handles the command line when it names a CLI subcommand.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <returns>The exit code, or null when the GUI should start.</returns>
    public static int? TryHandle(string[] args)
    {
        if (args.Length == 0)
        {
            return null;
        }

        return args[0].ToLowerInvariant() switch
        {
            "components" => HandleComponents(args[1..]),
            "update" => HandleUpdate(args[1..]),
            "database" => HandleDatabase(args[1..]),
            "diagnose" => Diagnose(),
            _ => null,
        };
    }

    private static int? HandleComponents(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: EnJiin components <list|verify|scan|install|import|gc> [...]");
            return 2;
        }

        return args[0].ToLowerInvariant() switch
        {
            "list" => List(),
            "verify" => Verify(args.Length > 1 ? args[1] : null),
            "scan" => Scan(args.Length > 1 ? args[1] : null),
            "install" => Install(),
            "import" => Import(args),
            "gc" => CollectGarbage(),
            _ => Unknown($"components {args[0]}"),
        };
    }

    /// <summary>
    /// Prints the same machine scan the wizard's "Where I looked" list
    /// shows: every location searched for each requirement, every
    /// installation found and how it fits, and which catalog this build
    /// would use. Read-only - nothing is downloaded, installed or changed.
    /// </summary>
    /// <param name="id">Only scan this requirement, when set.</param>
    /// <returns>0 when every applicable requirement has a usable installation, 1 otherwise.</returns>
    private static int Scan(string? id)
    {
        using var services = BuildServices();
        var settings = LoadSettings();

        Console.WriteLine($"Machine scan for the {settings.Settings.DatabaseMode.ToString().ToLowerInvariant()} database mode");
        Console.WriteLine($"Catalog: {services.Service.DescribeCatalog()}");
        Console.WriteLine();

        var reports = services.Service
            .ScanAsync(settings.Settings.DatabaseMode, CancellationToken.None, id)
            .GetAwaiter().GetResult();

        var allUsable = true;
        foreach (var report in reports)
        {
            var usable = report.Installations.Count(i => i.Fit == ComponentScanFit.Usable);
            Console.WriteLine($"{report.Id}: {report.Summary}");
            foreach (var installation in report.Installations)
            {
                var note = installation.ArchitectureNote is null
                    ? string.Empty
                    : $" [{installation.ArchitectureNote}]";
                Console.WriteLine($"  {installation.Version,-10} {FitText(installation.Fit),-22} {installation.ExecutablePath}{note}");
            }

            Console.WriteLine("  Where I looked:");
            foreach (var probe in report.Probes)
            {
                var detail = probe.Detail is null ? string.Empty : $" ({probe.Detail})";
                Console.WriteLine($"    [{probe.Kind}] {probe.Location}: {probe.Result}{detail}");
            }

            Console.WriteLine();
            allUsable &= usable > 0;
        }

        if (reports.Count == 0)
        {
            Console.WriteLine(id is null
                ? "No requirements apply to this configuration."
                : $"No requirement named '{id}' exists in this build.");
            return id is null ? 0 : 2;
        }

        return allUsable ? 0 : 1;
    }

    private static string FitText(ComponentScanFit fit)
    {
        return fit switch
        {
            ComponentScanFit.Usable => "usable",
            ComponentScanFit.TooOld => "too old",
            ComponentScanFit.TooNew => "too new",
            ComponentScanFit.DifferentMajorThanData => "different major",
            ComponentScanFit.NotRunnable => "did not run",
            _ => fit.ToString(),
        };
    }

    private static int List()
    {
        using var services = BuildServices();
        var any = false;
        foreach (var status in services.Service.ListInstalled())
        {
            any = true;
            var size = DirectorySize(status.Path);
            Console.WriteLine(
                $"{status.Id,-12} {status.Version,-10} {status.Origin,-8} {status.Path}" +
                (size is null ? string.Empty : $"  ({size / 1_000_000} MB)"));
            Console.WriteLine($"{"",12} {status.Message}");
        }

        if (!any)
        {
            Console.WriteLine("No components are installed in the managed store.");
        }

        return 0;
    }

    private static int Verify(string? id)
    {
        using var services = BuildServices();
        if (id is null)
        {
            var any = false;
            foreach (var status in services.Service.ListInstalled())
            {
                any = true;
                var healthy = services.Service.VerifyAsync(status.Id).GetAwaiter().GetResult();
                Console.WriteLine($"{status.Id} {status.Version}: {(healthy ? "healthy" : "FAILED")}");
            }

            if (!any)
            {
                Console.WriteLine("No components are installed in the managed store.");
                return 0;
            }
        }
        else
        {
            var verified = services.Service.VerifyAsync(id).GetAwaiter().GetResult();
            Console.WriteLine($"{id}: {(verified ? "healthy" : "FAILED or not installed")}");
            return verified ? 0 : 1;
        }

        return 0;
    }

    private static int Install()
    {
        using var services = BuildServices();
        var settings = LoadSettings();
        Console.WriteLine($"Reconciling components for the {settings.Settings.DatabaseMode.ToString().ToLowerInvariant()} database mode...");

        // The command itself is the consent: the user typed it. The
        // standing-consent gate applies only to downloads nobody asked
        // for (startup reconciliation, diagnose).
        var options = new ComponentReconcileOptions(DownloadExplicitlyRequested: true);
        var statuses = services.Service
            .ReconcileAsync(settings.Settings.DatabaseMode, CancellationToken.None, options)
            .GetAwaiter().GetResult();

        var failed = false;
        foreach (var status in statuses)
        {
            Console.WriteLine(
                $"{status.Id,-12} {(status.IsUsable ? $"{status.Version} via {status.Origin}" : "UNUSABLE")} - {status.Message}");
            failed |= !status.IsUsable;
        }

        return failed ? 1 : 0;
    }

    private static int Import(string[] args)
    {
        if (args.Length < 5)
        {
            Console.Error.WriteLine("Usage: EnJiin components import <id> <version> <archive-or-directory> <entry-point>");
            return 2;
        }

        using var services = BuildServices();
        var status = services.Service.ImportAsync(args[1], args[2], args[3], args[4], CancellationToken.None)
            .GetAwaiter().GetResult();

        Console.WriteLine(status.IsUsable
            ? $"Imported {status.Id} {status.Version} to {status.Path}."
            : $"The import failed: {status.Message}");
        return status.IsUsable ? 0 : 1;
    }

    private static int CollectGarbage()
    {
        using var services = BuildServices();
        var removed = services.Service.CollectGarbage();
        Console.WriteLine(removed == 0
            ? "Nothing to collect: no unreferenced old versions."
            : $"Removed {removed} old version(s).");
        return 0;
    }

    private static int Diagnose()
    {
        var policy = MachinePolicy.Load();
        var settings = LoadSettings();
        var anchor = StorageLocations.GetAnchorDirectory();
        var stateRoot = settings.StateRoot;
        var componentsRoot = settings.ComponentsRoot;
        var workspaceRoot = string.IsNullOrWhiteSpace(settings.Settings.WorkspaceRoot)
            ? Path.Combine(anchor, "workspace")
            : settings.Settings.WorkspaceRoot;

        Console.WriteLine($"EnJiin {ProductInfo.InformationalVersion} diagnostics");
        Console.WriteLine($"OS: {Environment.OSVersion.VersionString} ({System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier})");
        Console.WriteLine($"Policy file: {MachinePolicy.GetPolicyFilePath()}");
        Console.WriteLine($"Offline policy: {policy.Offline ?? false}");
        Console.WriteLine($"State root: {stateRoot}");
        Console.WriteLine($"Components root: {componentsRoot}");
        Console.WriteLine($"Workspace root: {workspaceRoot}");
        Console.WriteLine($"Database mode: {settings.Settings.DatabaseMode}");
        Console.WriteLine($"Update mode: {settings.Settings.UpdateMode ?? "prompt (default)"}");
        Console.WriteLine($"Update channel: {settings.Settings.UpdateChannel}");
        Console.WriteLine($"Catalog URL: {CatalogFeed.ResolveUrl(policy)}");
        Console.WriteLine();

        using var services = BuildServices();

        // The diagnostic command reports exactly what a startup would do
        // - including the standing-consent download rules - without asking
        // for anything itself, and shows the progress of any download it
        // performs, like a startup would.
        var progress = new Progress<ComponentDownloadProgress>(p =>
            Console.WriteLine($"  downloading {p.Id} {p.Version}: {p.BytesTransferred / 1_000_000.0:0.#} MB of {p.TotalBytes / 1_000_000.0:0.#} MB"));
        var statuses = services.Service.ReconcileAsync(
                settings.Settings.DatabaseMode,
                CancellationToken.None,
                new ComponentReconcileOptions(Progress: progress))
            .GetAwaiter().GetResult();
        foreach (var status in statuses)
        {
            Console.WriteLine(
                $"{status.Id,-12} {(status.IsUsable ? $"{status.Version} via {status.Origin}" : "UNUSABLE")} - {status.Message}");
        }

        Console.WriteLine();
        var updateState = new GameStudio.Infrastructure.Updates.UpdateStateStore(stateRoot).Load();
        Console.WriteLine($"Last update check: {updateState.LastCheckUtc?.ToString("yyyy-MM-dd HH:mm") ?? "never"}");
        if (updateState.ConsecutiveFailures > 0)
        {
            Console.WriteLine($"Consecutive failed checks: {updateState.ConsecutiveFailures} ({updateState.LastFailureReason})");
        }

        Console.WriteLine($"Last healthy version: {updateState.HealthyVersion ?? "none recorded"}");

        var logDirectory = Path.Combine(stateRoot, "logs");
        if (Directory.Exists(logDirectory))
        {
            var latest = Directory.GetFiles(logDirectory, "*.log").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (latest is not null)
            {
                Console.WriteLine($"Log file: {latest}");
            }
        }

        return 0;
    }

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'.");
        Console.Error.WriteLine("Usage: EnJiin <components|update|database|diagnose> [...]");
        return 2;
    }

    /// <summary>
    /// Handles <c>EnJiin database upgrade-plan</c> and
    /// <c>EnJiin database upgrade --confirm</c>: the explicit, verified,
    /// reversible flow that moves the managed cluster's data to a newer
    /// PostgreSQL major. <c>upgrade-plan</c> is a dry run; it prints the
    /// exact steps and changes nothing.
    /// </summary>
    /// <param name="args">The arguments after <c>database</c>.</param>
    /// <returns>The exit code.</returns>
    private static int? HandleDatabase(string[] args)
    {
        if (args.Length == 0 || args[0].ToLowerInvariant() is not ("upgrade-plan" or "upgrade"))
        {
            DatabaseUsage();
            return 2;
        }

        var execute = args[0].ToLowerInvariant() == "upgrade";
        var sourceDirectory = ParseOption(args, "--source-dir");
        var targetDirectory = ParseOption(args, "--target-dir");
        var confirmed = args.Contains("--confirm", StringComparer.OrdinalIgnoreCase);

        if (targetDirectory is null)
        {
            Console.Error.WriteLine("The upgrade needs --target-dir: the bin directory of the newer PostgreSQL.");
            DatabaseUsage();
            return 2;
        }

        var settings = LoadSettings();

        // The current major's binaries come from the same pinned
        // resolution the app uses; when they are gone (the situation the
        // upgrade fixes), the user names them with --source-dir.
        if (sourceDirectory is null)
        {
            using var services = BuildServices();
            sourceDirectory = services.Service.Locate(ComponentServiceBuilder.DatabaseComponentId)?.BinDirectory;
        }
        if (sourceDirectory is null)
        {
            Console.Error.WriteLine(
                $"No PostgreSQL of the cluster's major version is installed any more; pass --source-dir with the " +
                "bin directory of the major the data was created with.");
            return 1;
        }

        if (execute && !confirmed)
        {
            Console.Error.WriteLine("Refusing to run the upgrade without --confirm; printing the plan instead.");
            execute = false;
        }

        var flow = new GameStudio.Infrastructure.Database.ClusterUpgradeFlow(
            new GameStudio.Platform.Processes.SystemProcessRunner(),
            new GameStudio.Infrastructure.FileSecretStore(settings.StateRoot));

        try
        {
            var plan = flow.PlanAsync(
                    settings.StateRoot,
                    targetDirectory,
                    sourceDirectory,
                    TimeProvider.System,
                    CancellationToken.None)
                .GetAwaiter().GetResult();

            Console.WriteLine($"Moving the managed database from PostgreSQL {plan.SourceMajor} to {plan.TargetMajor}.");
            Console.WriteLine();
            foreach (var step in plan.Steps)
            {
                Console.WriteLine(step);
            }

            Console.WriteLine();
            Console.WriteLine("Commands:");
            foreach (var command in plan.Commands)
            {
                Console.WriteLine("  " + command);
            }

            if (!execute)
            {
                Console.WriteLine();
                Console.WriteLine("This is a dry run: nothing was changed. Run 'EnJiin database upgrade --confirm' to execute.");
                return 0;
            }

            Console.WriteLine();
            Console.WriteLine("Upgrading; this can take a while...");
            var (backup, oldData) = flow.ExecuteAsync(plan, CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine($"Done. The data now runs PostgreSQL {plan.TargetMajor}.");
            Console.WriteLine($"The backup is at '{backup}' and the replaced data at '{oldData}'; both stay until you delete them.");
            return 0;
        }
        catch (GameStudio.Application.ProvisioningException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Reads the value of a <c>--option value</c> pair.
    /// </summary>
    /// <param name="args">The full argument list.</param>
    /// <param name="name">The option name.</param>
    /// <returns>The value, or null when the option is absent.</returns>
    private static string? ParseOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static void DatabaseUsage()
    {
        Console.Error.WriteLine("Usage: EnJiin database <upgrade-plan|upgrade> --target-dir <bin directory> [--source-dir <bin directory>] [--confirm]");
        Console.Error.WriteLine("Options:");
        Console.Error.WriteLine("  --target-dir   The bin directory of the newer PostgreSQL the data moves to");
        Console.Error.WriteLine("  --source-dir   The bin directory of the major the data was created with; default: the resolved one");
        Console.Error.WriteLine("  --confirm      database upgrade: actually run it; without it the plan is printed only");
        Console.Error.WriteLine("Exit codes: 0 done, 1 failed, 2 usage");
    }

    private static int? HandleUpdate(string[] args)
    {
        if (args.Length == 0 || args[0].ToLowerInvariant() is not ("check" or "download" or "apply" or "status"))
        {
            UpdateUsage();
            return 2;
        }

        var subcommand = args[0].ToLowerInvariant();
        string? channel = null;
        var json = false;
        var noRestart = false;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--json")
            {
                json = true;
            }
            else if (args[i] == "--no-restart")
            {
                noRestart = true;
            }
            else if (args[i] == "--channel" && i + 1 < args.Length && ParseChannel(args[i + 1]) is { } named)
            {
                channel = named;
                i++;
            }
            else
            {
                if (args[i] == "--channel")
                {
                    Console.Error.WriteLine($"Unknown channel '{(i + 1 < args.Length ? args[i + 1] : string.Empty)}'. Expected stable, beta or nightly.");
                }

                UpdateUsage();
                return 2;
            }
        }

        // The commands and their arguments are validated before any
        // service is built, so usage errors never touch the machine.
        var policy = MachinePolicy.Load();
        var settings = LoadSettings();
        var effectiveChannel = channel ?? UpdateWatcher.EffectiveChannel(policy.UpdateChannel, settings.Settings.UpdateChannel);

        var updateService = new GameStudio.Infrastructure.Updates.VelopackUpdateService(
            effectiveChannel, policy.UpdateFeedUrl, policy.Offline == true);
        var stateStore = new GameStudio.Infrastructure.Updates.UpdateStateStore(settings.StateRoot);
        var coordinator = new UpdateCoordinator(updateService, stateStore);
        var update = new UpdateCli(
            updateService,
            coordinator,
            stateStore,
            policy.UpdateMode,
            settings.Settings.UpdateMode,
            policy.Offline == true,
            Console.Out);
        var options = new UpdateCliOptions(effectiveChannel, json, noRestart);

        return subcommand switch
        {
            "check" => update.Check(options, CancellationToken.None),
            "download" => update.Download(options, CancellationToken.None),
            "apply" => update.Apply(options, CancellationToken.None),
            _ => update.Status(options),
        };
    }

    /// <summary>
    /// Maps a user-provided channel name to the canonical one the
    /// update service switches on; null when the text is not a channel.
    /// </summary>
    /// <param name="text">The raw argument.</param>
    /// <returns>Stable, Beta or Nightly, or null.</returns>
    private static string? ParseChannel(string text)
    {
        return text.Trim().ToLowerInvariant() switch
        {
            "stable" => "Stable",
            "beta" => "Beta",
            "nightly" => "Nightly",
            _ => null,
        };
    }

    private static void UpdateUsage()
    {
        Console.Error.WriteLine("Usage: EnJiin update <check|download|apply|status> [options]");
        Console.Error.WriteLine("Options:");
        Console.Error.WriteLine("  --channel stable|beta|nightly   The channel to use (default: the configured one)");
        Console.Error.WriteLine("  --json                          Machine-readable output for scripts");
        Console.Error.WriteLine("  --no-restart                    update apply: stage the update for the next exit instead of restarting");
        Console.Error.WriteLine("Exit codes: 0 done, 1 failed, 2 usage, 3 update available (check), 4 not installed");
    }

    private static CliServices BuildServices()
    {
        var settings = LoadSettings();
        var policy = MachinePolicy.Load();

        // The same component service the startup pipeline builds: the
        // embedded manifest, the policy's catalog source and trust root,
        // the same path merging, the same standing consents and the same
        // cluster-major pin - so the CLI's view of the machine can never
        // disagree with the GUI's.
        var service = ComponentServiceBuilder.Build(settings.ComponentsRoot, settings.Settings, policy, settings.StateRoot);

        return new CliServices(service) { StateRoot = settings.StateRoot };
    }

    private static CliSettings LoadSettings()
    {
        var anchor = StorageLocations.GetAnchorDirectory();
        var policy = MachinePolicy.Load();

        // The same precedence the startup pipeline resolves: machine
        // policy, then the environment variables, then the OS default
        // (StorageRootResolver.Pick). A policy-pinned root must reach
        // every entry point - the GUI, the components commands and the
        // update state - or the CLI would read and write a different
        // state directory than an installed app on the same machine.
        var stateRoot = policy.StateRoot
            ?? Environment.GetEnvironmentVariable(StorageRootResolver.StateRootVariable)
            ?? Path.Combine(anchor, "state");
        var componentsRoot = policy.ComponentsRoot
            ?? Environment.GetEnvironmentVariable(StorageRootResolver.ComponentsRootVariable)
            ?? Path.Combine(anchor, "components");
        var settings = new JsonSettingsService(stateRoot).Load();
        return new CliSettings(
            settings,
            StateRoot: stateRoot,
            ComponentsRoot: componentsRoot);
    }

    private static long? DirectorySize(string? path)
    {
        if (path is null || !Directory.Exists(path))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private sealed record CliSettings(
        AppSettings Settings,
        string StateRoot,
        string ComponentsRoot);

    private sealed record CliServices(GameStudio.Infrastructure.Components.ComponentService Service) : IDisposable
    {
        public string StateRoot { get; init; } = string.Empty;

        public void Dispose()
        {
            // The service holds no unmanaged resources; the record exists
            // so future additions dispose deterministically.
        }
    }
}
