using GameStudio.Infrastructure.Components;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The Windows Visual C++ Redistributable detection: the registry key
/// the redistributable writes, the load probe of the runtime DLLs the
/// EDB PostgreSQL binaries import, and their combination. The real
/// check runs on Windows machines; the probes are injected so every
/// combination is testable everywhere.
/// </summary>
public sealed class WindowsVcRuntimePrerequisiteTests
{
    [Fact]
    public void A_present_registry_key_satisfies_the_prerequisite()
    {
        var prerequisite = new WindowsVcRuntimePrerequisite(
            registryValueReader: path => path.EndsWith(@"\Installed", StringComparison.Ordinal) ? 1 : null,
            libraryLoadProbe: _ => false);

        Assert.True(prerequisite.IsPresent(CancellationToken.None));
    }

    [Fact]
    public void Loadable_runtime_dlls_satisfy_the_prerequisite_without_the_registry()
    {
        var prerequisite = new WindowsVcRuntimePrerequisite(
            registryValueReader: _ => null,
            libraryLoadProbe: name => name is "vcruntime140.dll" or "vcruntime140_1.dll");

        Assert.True(prerequisite.IsPresent(CancellationToken.None));
    }

    [Fact]
    public void Missing_both_probes_fails_the_prerequisite()
    {
        var prerequisite = new WindowsVcRuntimePrerequisite(
            registryValueReader: _ => null,
            libraryLoadProbe: _ => false);

        Assert.False(prerequisite.IsPresent(CancellationToken.None));
    }

    [Fact]
    public void Half_loaded_dlls_do_not_satisfy_the_prerequisite()
    {
        // Both imported DLLs must load; one alone cannot run the server.
        var prerequisite = new WindowsVcRuntimePrerequisite(
            registryValueReader: _ => null,
            libraryLoadProbe: name => name == "vcruntime140.dll");

        Assert.False(prerequisite.IsPresent(CancellationToken.None));
    }

    [Fact]
    public void A_string_registry_value_alone_does_not_satisfy_the_prerequisite()
    {
        // A registry value of the wrong type means the key is not the
        // redistributable's; the load probe decides.
        var prerequisite = new WindowsVcRuntimePrerequisite(
            registryValueReader: _ => "some unrelated value",
            libraryLoadProbe: _ => false);

        Assert.False(prerequisite.IsPresent(CancellationToken.None));
    }

    [Fact]
    public void The_download_link_is_the_official_microsoft_one()
    {
        // The actionable wizard message depends on this exact link.
        Assert.Equal("https://aka.ms/vs/17/release/vc_redist.x64.exe", WindowsVcRuntimePrerequisite.DownloadLink);
    }
}
