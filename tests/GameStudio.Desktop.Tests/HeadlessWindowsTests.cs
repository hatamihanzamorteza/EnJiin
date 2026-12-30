using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using GameStudio.Desktop.FirstRun;
using GameStudio.Desktop.Startup;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels.FirstRun;
using GameStudio.UI.Views;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(GameStudio.Desktop.Tests.HeadlessWindowsTests.HeadlessApp))]

namespace GameStudio.Desktop.Tests;

/// <summary>
/// One collection for every headless-UI test class. Each xUnit test
/// collection gets its own isolated headless application; when the
/// three nested classes of <see cref="HeadlessWindowsTests"/> ran as
/// parallel collections, their concurrent app initializations raced
/// inside Avalonia's render loop (a compositor built on one thread
/// while its dispatcher belonged to another) and the macOS runner lost
/// that race exactly once - a cleanup-time <c>InvalidOperationException</c>
/// in <c>DefaultRenderLoop.Add</c>. One collection means one session,
/// initialized once, used from one place at a time; the non-headless
/// test classes of this project keep running in parallel.
/// </summary>
[CollectionDefinition("headless-ui")]
public sealed class HeadlessUiCollection
{
}

/// <summary>
/// The real GUI proof at unit level (ADR 0018): every window and view of
/// the product constructs headlessly - the exact operation that crashed
/// the shipped nightly, where a hand-written InitializeComponent shadowed
/// the generated one and left the named-control fields null. The tests
/// construct the REAL XAML-compiled types with the REAL application
/// styles, so a broken XAML, a missing resource or a shadowed generated
/// method fails here, on every OS, before anything is packed.
/// </summary>
public static class HeadlessWindowsTests
{
    /// <summary>
    /// The headless application: the real desktop <see cref="App"/>, its
    /// Fluent theme and its view locator, driven by the headless
    /// platform and Skia instead of a real windowing system. Startup
    /// (<c>OnFrameworkInitializationCompleted</c>) never runs here -
    /// only initialization.
    /// </summary>
    public static class HeadlessApp
    {
        /// <summary>Builds the app the headless test session runs against.</summary>
        /// <returns>The configured app builder.</returns>
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions())
                .UseSkia();
    }

    [Collection("headless-ui")]
    public sealed class ConstructionTests
    {
        [AvaloniaFact]
        public void Every_window_constructs_without_throwing()
        {
            var failures = new List<string>();
            foreach (var (name, factory) in WindowFactories())
            {
                try
                {
                    _ = factory();
                }
                catch (Exception exception)
                {
                    failures.Add($"{name}: {exception.GetType().Name}: {exception.Message}");
                }
            }

            Assert.True(
                failures.Count == 0,
                "Windows that failed to construct (this is the shipped-nightly crash, reproduced in the lab):"
                + Environment.NewLine + string.Join(Environment.NewLine, failures));
        }

        [AvaloniaFact]
        public void Every_user_control_constructs_without_throwing()
        {
            var failures = new List<string>();
            foreach (var (name, factory) in UserControlFactories())
            {
                try
                {
                    _ = factory();
                }
                catch (Exception exception)
                {
                    failures.Add($"{name}: {exception.GetType().Name}: {exception.Message}");
                }
            }

            Assert.True(
                failures.Count == 0,
                "Views that failed to construct:"
                + Environment.NewLine + string.Join(Environment.NewLine, failures));
        }

        [AvaloniaFact]
        public void Every_window_has_the_product_icon()
        {
            var withoutIcon = new List<string>();
            foreach (var (name, factory) in WindowFactories())
            {
                if (factory() is not Window { Icon: not null })
                {
                    withoutIcon.Add(name);
                }
            }

            Assert.True(
                withoutIcon.Count == 0,
                "Windows without the product icon: " + string.Join(", ", withoutIcon));
        }
    }

    [Collection("headless-ui")]
    public sealed class NamedControlTests
    {
        [AvaloniaFact]
        public void The_splash_resolves_its_named_controls()
        {
            var splash = new StartupSplashWindow();

            // The named-control fields are assigned by the GENERATED
            // InitializeComponent; null here means someone shadowed it
            // again (ADR 0018). The fields are internal and reachable
            // through InternalsVisibleTo.
            Assert.NotNull(splash.VersionText);
            Assert.NotNull(splash.StepText);
            Assert.Contains("Version", splash.VersionText.Text, StringComparison.Ordinal);
        }

        [AvaloniaFact]
        public void The_failure_window_resolves_its_named_controls()
        {
            var window = new StartupFailureWindow(
                "Startup",
                "The message",
                "The diagnostics",
                logDirectory: null);

            Assert.NotNull(window.StepText);
            Assert.NotNull(window.MessageText);
            Assert.NotNull(window.DiagnosticsText);
            Assert.Equal("Stopped at: Startup", window.StepText.Text);
        }

        [AvaloniaFact]
        public void The_wizard_window_shows_the_set_up_title()
        {
            var stateRoot = NewWizardStateRoot();
            try
            {
                var wizard = new FirstRunWizardWindow(BuildWizardViewModel(stateRoot));

                Assert.Equal("Set up EnJiin", wizard.Title);
                Assert.NotNull(wizard.Icon);
            }
            finally
            {
                TryDelete(stateRoot);
            }
        }
    }

    [Collection("headless-ui")]
    public sealed class RenderTests
    {
        [AvaloniaFact]
        public void The_splash_renders_to_a_non_blank_image()
        {
            var splash = new StartupSplashWindow();
            splash.Show();

            var distinctColors = RenderAndCountDistinctColors(splash, 520, 220);

            Assert.True(
                distinctColors > 2,
                $"The splash rendered as a blank image ({distinctColors} distinct colors); "
                + "the startup pipeline could never have shown what the user was meant to see.");
        }

        [AvaloniaFact]
        public void The_failure_window_renders_to_a_non_blank_image()
        {
            var window = new StartupFailureWindow(
                "Startup",
                "EnJiin cannot start",
                "Product: EnJiin 0.2.1",
                logDirectory: null);
            window.Show();

            var distinctColors = RenderAndCountDistinctColors(window, 680, 520);

            Assert.True(distinctColors > 2, $"The failure window rendered blank ({distinctColors} colors).");
        }

        [AvaloniaFact]
        public void The_first_run_wizard_renders_to_a_non_blank_image()
        {
            var stateRoot = NewWizardStateRoot();
            try
            {
                var wizard = new FirstRunWizardWindow(BuildWizardViewModel(stateRoot));
                wizard.Show();

                var distinctColors = RenderAndCountDistinctColors(wizard, 760, 660);

                Assert.True(
                    distinctColors > 2,
                    $"The first-run wizard rendered blank ({distinctColors} colors); "
                    + "a clean install would have shown nothing.");
            }
            finally
            {
                TryDelete(stateRoot);
            }
        }
    }

    /// <summary>
    /// Every window of the product, the way tests build it: windows with
    /// parameterless constructors are discovered by reflection across
    /// the desktop and UI assemblies; the wizard needs its view model,
    /// so it is built explicitly, exactly like <c>App</c> builds it in
    /// production. A new window without either is silently uncovered,
    /// so the discovery failing is the desired behavior: every new
    /// window joins this proof automatically.
    /// </summary>
    private static IEnumerable<(string Name, Func<object> Factory)> WindowFactories()
    {
        foreach (var (type, factory) in DiscoverConstructible(typeof(Window)))
        {
            yield return (type.FullName ?? type.Name, factory);
        }

        yield return (
            typeof(FirstRunWizardWindow).FullName!,
            () => new FirstRunWizardWindow(BuildWizardViewModel(NewWizardStateRoot())));
    }

    private static IEnumerable<(string Name, Func<object> Factory)> UserControlFactories()
    {
        foreach (var (type, factory) in DiscoverConstructible(typeof(UserControl)))
        {
            yield return (type.FullName ?? type.Name, factory);
        }
    }

    private static IEnumerable<(Type Type, Func<object> Factory)> DiscoverConstructible(Type baseType)
    {
        var assemblies = new[]
        {
            typeof(App).Assembly,
            typeof(DashboardView).Assembly,
        };

        return assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.IsClass
                && !type.IsAbstract
                && !type.ContainsGenericParameters
                && baseType.IsAssignableFrom(type)
                && type.GetConstructor(Type.EmptyTypes) is not null)
            .Select(type => (type, Factory: (Func<object>)(() => Activator.CreateInstance(type)!)));
    }

    private static string NewWizardStateRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "enjiin-tests",
            "wizard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    internal static FirstRunWizardViewModel BuildWizardViewModel(string stateRoot)
    {
        var context = new StartupContext
        {
            Storage = new ResolvedStorage(
                Path.Combine(stateRoot, "anchor"),
                stateRoot,
                Path.Combine(stateRoot, "components"),
                Path.Combine(stateRoot, "workspace"),
                StorageSource.Default,
                StorageSource.Default,
                StorageSource.Default),
        };

        return FirstRunWizardBuilder.Build(
            FirstRunEntryKind.FirstRun,
            context,
            new NullPicker(),
            new NpgsqlExternalDatabaseTester(),
            new StartupFirstRunProvisioner(context),
            stateRoot => new JsonSettingsService(stateRoot),
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            AppContext.BaseDirectory);
    }

    private sealed class NullPicker : IFolderPicker
    {
        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);

        public Task<string?> PickFileAsync(string title) => Task.FromResult<string?>(null);
    }

    /// <summary>
    /// Renders the window to a bitmap and counts the distinct colors:
    /// anything the user was supposed to see (text, borders, controls)
    /// produces more than one; a window that renders blank produces
    /// exactly one.
    /// </summary>
    private static int RenderAndCountDistinctColors(Window window, int width, int height)
    {
        var size = new PixelSize(width, height);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(window);

        var stride = size.Width * 4;
        var pixels = new byte[stride * size.Height];
        var pinned = System.Runtime.InteropServices.GCHandle.Alloc(
            pixels,
            System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(
                new PixelRect(0, 0, size.Width, size.Height),
                pinned.AddrOfPinnedObject(),
                pixels.Length,
                stride);
        }
        finally
        {
            pinned.Free();
        }

        var colors = new HashSet<uint>();
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            colors.Add(BitConverter.ToUInt32(pixels, offset));
        }

        return colors.Count;
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // A locked file outlives the test run.
        }
    }
}
