using System.Text;
using GameStudio.Application;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Desktop.Startup;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The contract between what this build embeds and what every supported
/// operating system needs, checked against the real embedded manifest
/// and the real embedded baseline catalog - never fakes (ADR 0020).
/// These tests run on all three CI operating systems, so each platform
/// proves the document a user on that machine will run against, and the
/// sentence "no detection rule exists for this operating system" can
/// never be true for a supported one.
/// </summary>
public sealed class BaselineCatalogContractTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    public BaselineCatalogContractTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void Every_supported_operating_system_has_a_detection_rule_and_probes()
    {
        var manifest = LoadManifest();

        Assert.NotEmpty(manifest.Requirements);
        foreach (var requirement in manifest.Requirements)
        {
            var detect = requirement.Detect;
            Assert.NotNull(detect);
            foreach (var os in new[] { "windows", "linux", "osx" })
            {
                var rule = detect!.GetValueOrDefault(os);
                Assert.True(rule is not null,
                    $"'{requirement.Id}' has no detect rule for {os}: the wizard would claim the operating system has no rule.");
                Assert.False(string.IsNullOrWhiteSpace(rule!.ExecutableName),
                    $"'{requirement.Id}' names no executable to search for on {os}.");
                Assert.NotEmpty(rule.PathCandidates);
                Assert.NotEmpty(rule.VersionArguments);
                Assert.False(string.IsNullOrWhiteSpace(rule.VersionPattern),
                    $"'{requirement.Id}' cannot learn an installation's version on {os}: no version pattern.");
            }
        }
    }

    [Fact]
    public void The_embedded_baseline_catalog_parses_and_carries_complete_artefacts()
    {
        var baseline = BaselineCatalogResource.Read();
        Assert.NotNull(baseline);
        var catalog = ComponentCatalog.Parse(Encoding.UTF8.GetString(baseline.Document));

        Assert.NotEmpty(catalog.Entries);
        foreach (var entry in catalog.Entries)
        {
            var artefacts = entry.Versions.SelectMany(version => version.Artefacts);
            Assert.NotEmpty(artefacts);
            foreach (var artefact in artefacts)
            {
                Assert.False(string.IsNullOrWhiteSpace(artefact.Url), $"{entry.Id}: an artefact has no URL.");
                Assert.Equal(64, artefact.Sha256.Length);
                Assert.True(artefact.Size > 0, $"{entry.Id}: an artefact has no size.");
                Assert.False(string.IsNullOrWhiteSpace(artefact.EntryPoint), $"{entry.Id}: an artefact has no entry point.");
            }
        }
    }

    [Fact]
    public void The_embedded_baseline_signature_verifies_or_the_build_is_the_development_fallback()
    {
        var baseline = BaselineCatalogResource.Read();
        Assert.NotNull(baseline);

        if (baseline.Signature is { Length: > 0 })
        {
            // The pipeline embeds a signed catalog: the signature must
            // verify against the shipped public key, or every download
            // offer in this build is a lie.
            var verifier = new Ed25519CatalogVerifier(ProductInfo.CatalogPublicKey);
            Assert.True(
                verifier.Verify(baseline.Document, baseline.Signature),
                "the embedded baseline catalog signature does not verify against the shipped public key");
            return;
        }

        // No signature: the development baseline. A release build never
        // trusts it - only Debug builds and machine policy do - so this
        // assertion documents exactly which builds can run unsigned.
#if DEBUG
        Assert.True(GameStudio.Infrastructure.Components.ComponentService.IsUnsignedBaselineAllowed(MachinePolicy.Load()));
#else
        Assert.False(GameStudio.Infrastructure.Components.ComponentService.IsUnsignedBaselineAllowed(MachinePolicy.Load()));
#endif
    }

    [Fact]
    public void Every_platform_with_a_vendor_archive_resolves_one_and_linux_resolves_a_rule_anyway()
    {
        var manifest = LoadManifest();
        var baseline = BaselineCatalogResource.Read();
        Assert.NotNull(baseline);
        var catalog = ComponentCatalog.Parse(Encoding.UTF8.GetString(baseline.Document));

        var requirement = manifest.Requirements[0];
        var entry = catalog.Find(requirement.Id);
        Assert.NotNull(entry);

        // Windows x64 and ARM64 (the x64 artefact runs under emulation)
        // and macOS x64 and arm64 (the x64 artefact runs under Rosetta)
        // must all resolve an artefact.
        foreach (var runtime in new[] { "win-x64", "win-arm64", "osx-x64", "osx-arm64" })
        {
            var selection = ComponentResolver.SelectForAcquisition(requirement, entry!, runtimeIdentifier: runtime);
            Assert.True(selection is not null,
                $"the embedded baseline offers no artefact a '{runtime}' machine can install");
        }

        // Linux has no legitimate plain vendor archive, so the catalog
        // deliberately names none - the requirement must still have a
        // rule there (the scan and the other options keep working).
        Assert.Null(ComponentResolver.SelectForAcquisition(requirement, entry!, runtimeIdentifier: "linux-x64"));
        Assert.NotNull(ComponentResolver.GetDetectRule(requirement));
        Assert.Contains("linux", requirement.Detect!.Keys);
    }

    [Fact]
    public async Task The_default_configuration_offers_a_download_when_the_feed_is_unreachable()
    {
        // The real embedded manifest, the real baseline, the default
        // feed configuration (whatever it answers today - 404, a timeout
        // or a valid document - must all lead to a usable plan), on the
        // machine this test runs on. On Windows and macOS this build
        // must offer the download: the CI pipelines restore the signed
        // catalog into catalog/generated before building, so a Release
        // build that cannot offer a download is a broken pipeline, not a
        // broken network (ADR 0020). A local Release build without the
        // generated catalog embeds only the unsigned development
        // baseline and fails here - correctly, because that build
        // genuinely cannot offer one.
        var service = ComponentServiceBuilder.Build(
            Path.Combine(_root, "components"),
            GameStudio.UI.Services.AppSettings.Default,
            MachinePolicy.Load() with { ComponentPaths = null, PinnedComponents = null },
            Path.Combine(_root, "state"));

        var plans = await service.PlanAsync(DatabaseMode.Managed, CancellationToken.None);
        var postgres = Assert.Single(plans, plan => plan.Id == "postgresql");

        var runtime = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
        var hasVendorArchive = runtime.Contains("win-", StringComparison.Ordinal)
            || runtime.Contains("osx-", StringComparison.Ordinal);

        if (hasVendorArchive)
        {
            // The machine's truth: a machine without a usable PostgreSQL
            // is offered the download with its exact size; a machine
            // that has one (the Windows CI runner image ships a
            // PostgreSQL 17) gets it reused - both prove the default
            // configuration works with the feed unreachable. The macOS
            // runner has no PostgreSQL, so it always proves the download
            // branch.
            if (postgres.State == ComponentPlanState.WillDownload)
            {
                Assert.NotNull(postgres.DownloadSizeBytes);
                Assert.True(postgres.DownloadSizeBytes > 0, "the offered download carries no size.");
            }
            else
            {
                Assert.Equal(ComponentPlanState.FoundExisting, postgres.State);
                Assert.False(string.IsNullOrWhiteSpace(postgres.Version), "a found component carries its version.");
                Assert.False(string.IsNullOrWhiteSpace(postgres.Path), "a found component carries its location.");
            }
        }
        else
        {
            // Linux: no vendor archive exists, so the row must say so and
            // name the alternatives instead of dead-ending - whichever
            // branch produced it (no artefact for this platform, or a
            // build without any download list).
            Assert.NotEqual(ComponentPlanState.WillDownload, postgres.State);
            Assert.Contains("import", postgres.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static RequirementsManifest LoadManifest()
    {
        var assembly = typeof(ReconcileComponentsStep).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith("components.manifest.json", StringComparison.Ordinal));
        Assert.NotNull(resourceName);
        using var stream = assembly.GetManifestResourceStream(resourceName!)!;
        using var reader = new StreamReader(stream);
        return RequirementsManifest.Parse(reader.ReadToEnd());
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
