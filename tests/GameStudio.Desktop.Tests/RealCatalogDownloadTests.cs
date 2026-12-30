using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The real download proof: the application's own downloader fetches
/// the real vendor archive the embedded baseline catalog names, into a
/// folder the user chose, verifies its SHA-256 against the catalog,
/// unpacks it there and health-checks the result - with the online
/// catalog unreachable, exactly the machine state the owner's bug was
/// reported on. The real-postgres workflow runs this on a Windows
/// runner and then provisions a real cluster from the downloaded
/// binaries (initdb, start, migrate, stop), proving the whole chain a
/// user's first run depends on.
/// </summary>
public sealed class RealCatalogDownloadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    public RealCatalogDownloadTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task The_real_vendor_archive_downloads_into_a_user_chosen_folder_with_the_feed_blocked()
    {
        if (Environment.GetEnvironmentVariable("ENJIIN_TEST_REAL_CATALOG_DOWNLOAD") != "1")
        {
            Assert.Skip(
                "Downloads the real vendor archive (hundreds of megabytes): the real-postgres workflow sets ENJIIN_TEST_REAL_CATALOG_DOWNLOAD=1.");
        }

        // The online catalog is pointed at an address nothing answers:
        // the embedded baseline alone must carry the download offer
        // (this is the releases/latest 404 the shipped nightly hit).
        var policy = MachinePolicy.Load() with
        {
            ComponentCatalogUrl = "http://127.0.0.1:9/component-catalog.json",
            ComponentPaths = null,
            PinnedComponents = null,
        };
        var service = ComponentServiceBuilder.Build(
            Path.Combine(_root, "components"),
            GameStudio.UI.Services.AppSettings.Default,
            policy,
            Path.Combine(_root, "state"));

        // The plan on this machine may be a download offer (a machine
        // without a usable PostgreSQL) or a found installation (the
        // Windows CI runner image ships one); the download machinery
        // below works identically either way.
        var plans = await service.PlanAsync(DatabaseMode.Managed, CancellationToken.None);
        Assert.Contains(plans, plan => plan.Id == "postgresql");

        var chosenFolder = Environment.GetEnvironmentVariable("ENJIIN_TEST_REAL_DOWNLOAD_TARGET")
            ?? Path.Combine(_root, "my-postgres");
        var status = await service.DownloadToAsync("postgresql", chosenFolder, CancellationToken.None);
        Assert.True(status.IsUsable, status.Message);
        Assert.Equal(chosenFolder, status.Path);

        // The archive unpacked into exactly the chosen folder, and the
        // entry point the catalog names is there - the health check
        // above already ran it.
        var entryPoint = Path.Combine(chosenFolder, "pgsql", "bin");
        Assert.True(Directory.Exists(entryPoint), $"no pgsql/bin under {chosenFolder}");

        // A second download into the same folder is a no-op that stays
        // usable (the entry point already exists there).
        var again = await service.DownloadToAsync("postgresql", chosenFolder, CancellationToken.None);
        Assert.True(again.IsUsable, again.Message);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // The test never created it.
        }
    }
}
