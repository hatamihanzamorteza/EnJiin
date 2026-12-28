using System.Security.Cryptography;
using System.Text;
using GameStudio.Application;
using GameStudio.Components.Acquisition;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Tests.Fakes;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The consent gate inside reconciliation: a download nobody asked for
/// runs only under standing consent - same component, same major, no
/// more bytes than approved - and anything else reports the component
/// unusable with a message that asks for the confirmation, carrying the
/// exact size so the wizard can show it.
/// </summary>
public sealed class ComponentConsentIntegrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-consent-tests", Guid.NewGuid().ToString("N"));

    private static ComponentRequirement PostgresRequirement()
    {
        return new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=17.0 <18"),
            Required: true,
            Description: "The project database.",
            Condition: ComponentCondition.ManagedDatabase);
    }

    /// <summary>A catalog that serves one version of one component from a local HTTP server.</summary>
    private (ComponentService Service, LocalHttpServer Server, long Size) NewService(
        ComponentConsentContext? consent,
        string version = "17.5.0",
        int size = 2048)
    {
        var document = new byte[size];
        Random.Shared.NextBytes(document);
        var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "{{version}}",
              "artefacts": [{
                "runtimeId": "{{System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}}",
                "url": "{{server.DocumentUrl}}",
                "sha256": "{{hash}}",
                "size": {{document.Length}},
                "archiveType": "raw",
                "entryPoint": "postgres-bin"
              }]
            }]
          }]
        }
        """;
        var catalogBytes = Encoding.UTF8.GetBytes(catalogJson);

        var service = new ComponentService(
            RequirementsManifest.Create(PostgresRequirement()),
            _ => Task.FromResult<CatalogDocument?>(new CatalogDocument(catalogBytes, catalogBytes)),
            new AlwaysPassingVerifier(),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            new FakeProcessRunner(),
            consent: consent,
            options: new AcquisitionOptions(AttemptsPerUrl: 1, RetryDelay: TimeSpan.FromMilliseconds(1)));

        return (service, server, document.Length);
    }

    [Fact]
    public async Task Standing_consent_downloads_without_asking_and_reports_progress()
    {
        var consent = new ComponentConsentContext(
            new Dictionary<string, ComponentConsent>(StringComparer.Ordinal)
            {
                ["postgresql"] = new(17, 10_000_000, "2026-12-01T10:00:00Z"),
            },
            PolicyMode: null);

        var (service, server, size) = NewService(consent);
        using (server)
        {
            var progress = new ProgressCollector();
            var statuses = await service.ReconcileAsync(
                DatabaseMode.Managed,
                CancellationToken.None,
                new ComponentReconcileOptions(Progress: progress));

            var status = Assert.Single(statuses);
            Assert.True(status.IsUsable, status.Message);
            Assert.Equal("17.5.0", status.Version);

            // The automatic download is visible: progress was reported
            // while the bytes flowed.
            Assert.NotEmpty(progress.Reports);
            Assert.All(progress.Reports, report =>
            {
                Assert.Equal("postgresql", report.Id);
                Assert.Equal("17.5.0", report.Version);
                Assert.Equal(size, report.TotalBytes);
            });
        }
    }

    [Fact]
    public async Task Without_consent_the_download_is_refused_with_a_plain_message()
    {
        var (service, server, size) = NewService(ComponentConsentContext.None);
        using (server)
        {
            var statuses = await service.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);

            var status = Assert.Single(statuses);
            Assert.False(status.IsUsable);
            Assert.Contains("never approved for automatic download", status.Message, StringComparison.Ordinal);
            Assert.Contains("setup wizard", status.Message, StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(_root, "components", "postgresql")),
                "nothing may be downloaded without consent");
        }
    }

    [Fact]
    public async Task A_larger_download_than_consent_to_asks_again()
    {
        var consent = new ComponentConsentContext(
            new Dictionary<string, ComponentConsent>(StringComparer.Ordinal)
            {
                ["postgresql"] = new(17, 100, "2026-12-01T10:00:00Z"),
            },
            PolicyMode: null);

        var (service, server, size) = NewService(consent);
        using (server)
        {
            var statuses = await service.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);

            var status = Assert.Single(statuses);
            Assert.False(status.IsUsable);
            Assert.Contains("larger download", status.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_consent_for_another_major_does_not_cover_this_one()
    {
        var consent = new ComponentConsentContext(
            new Dictionary<string, ComponentConsent>(StringComparer.Ordinal)
            {
                ["postgresql"] = new(16, 10_000_000, "2026-12-01T10:00:00Z"),
            },
            PolicyMode: null);

        var (service, server, size) = NewService(consent);
        using (server)
        {
            var statuses = await service.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);

            var status = Assert.Single(statuses);
            Assert.False(status.IsUsable);
            Assert.Contains("major version 16", status.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_policy_of_deny_blocks_the_download_even_with_standing_consent()
    {
        var consent = new ComponentConsentContext(
            new Dictionary<string, ComponentConsent>(StringComparer.Ordinal)
            {
                ["postgresql"] = new(17, 10_000_000, "2026-12-01T10:00:00Z"),
            },
            PolicyMode: "deny");

        var (service, server, size) = NewService(consent);
        using (server)
        {
            var statuses = await service.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);

            var status = Assert.Single(statuses);
            Assert.False(status.IsUsable);
            Assert.Contains("policy forbids component downloads", status.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_major_pin_applies_to_the_automatic_download_too()
    {
        // The cluster belongs to major 17; the catalog offers 17.5 and
        // 18.7. The automatic download must stay on 17 - the standing
        // consent is for 17 and the pin forbids 18 anyway.
        var consent = new ComponentConsentContext(
            new Dictionary<string, ComponentConsent>(StringComparer.Ordinal)
            {
                ["postgresql"] = new(17, 10_000_000, "2026-12-01T10:00:00Z"),
            },
            PolicyMode: null);

        var (service, server, size) = NewService(consent);
        using (server)
        {
            // Rebuild with the pin and a catalog offering both majors.
            var document = new byte[2048];
            Random.Shared.NextBytes(document);
            var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();
            var catalogJson = $$"""
            {
              "schemaVersion": 1,
              "components": [{
                "id": "postgresql",
                "kind": "service",
                "versions": [{
                  "version": "18.7.0",
                  "artefacts": [{
                    "runtimeId": "{{System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}}",
                    "url": "{{server.DocumentUrl}}",
                    "sha256": "{{hash}}",
                    "size": {{document.Length}},
                    "archiveType": "raw",
                    "entryPoint": "postgres-bin"
                  }]
                }]
              }]
            }
            """;
            var catalogBytes = Encoding.UTF8.GetBytes(catalogJson);
            var pinned = new ComponentService(
                RequirementsManifest.Create(PostgresRequirement()),
                _ => Task.FromResult<CatalogDocument?>(new CatalogDocument(catalogBytes, catalogBytes)),
                new AlwaysPassingVerifier(),
                Path.Combine(_root, "components"),
                MachinePolicy.None,
                new FakeProcessRunner(),
                requiredMajors: new Dictionary<string, int>(StringComparer.Ordinal) { ["postgresql"] = 17 },
                consent: consent,
                options: new AcquisitionOptions(AttemptsPerUrl: 1, RetryDelay: TimeSpan.FromMilliseconds(1)));

            var statuses = await pinned.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);

            var status = Assert.Single(statuses);
            Assert.False(status.IsUsable);
            Assert.Contains("major version 17", status.Message, StringComparison.Ordinal);
        }
    }

    private sealed class ProgressCollector : IProgress<ComponentDownloadProgress>
    {
        public List<ComponentDownloadProgress> Reports { get; } = [];

        public void Report(ComponentDownloadProgress value)
        {
            Reports.Add(value);
        }
    }

    /// <summary>A verifier that accepts every document, for the local test catalog.</summary>
    private sealed class AlwaysPassingVerifier : ICatalogVerifier
    {
        public bool Verify(ReadOnlySpan<byte> document, ReadOnlySpan<byte> signature)
        {
            return true;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Temp leftovers are acceptable in a test run.
        }
    }
}
