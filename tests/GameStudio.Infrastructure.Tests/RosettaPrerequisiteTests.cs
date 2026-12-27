using GameStudio.Infrastructure.Components;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The Rosetta 2 detection: the marker file the Rosetta installer
/// writes, probed through an injected delegate so the presence and
/// absence cases are testable on every operating system. The
/// production probe's operating-system gate (everything except an
/// arm64 Mac answers present by definition) is two guarded lines
/// covered by the real-PostgreSQL workflow on an arm64 macOS runner.
/// </summary>
public sealed class RosettaPrerequisiteTests
{
    [Fact]
    public void The_installer_marker_file_satisfies_the_prerequisite()
    {
        var prerequisite = new RosettaPrerequisite(fileExistsProbe: path => path == RosettaPrerequisite.MarkerFile);

        Assert.True(prerequisite.IsPresent(CancellationToken.None));
    }

    [Fact]
    public void A_missing_marker_file_fails_the_prerequisite()
    {
        var prerequisite = new RosettaPrerequisite(fileExistsProbe: _ => false);

        Assert.False(prerequisite.IsPresent(CancellationToken.None));
    }

    [Fact]
    public void The_probe_reads_the_installer_marker_path()
    {
        string? probed = null;
        var prerequisite = new RosettaPrerequisite(fileExistsProbe: path =>
        {
            probed = path;
            return false;
        });

        prerequisite.IsPresent(CancellationToken.None);

        Assert.Equal(RosettaPrerequisite.MarkerFile, probed);
    }

    [Fact]
    public void A_null_probe_is_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => new RosettaPrerequisite(fileExistsProbe: null!));
    }

    [Fact]
    public void The_install_command_is_named_for_the_user()
    {
        // The wizard's message quotes this string verbatim; it is
        // Apple's documented command.
        Assert.Equal("softwareupdate --install-rosetta --agree-to-license", RosettaPrerequisite.InstallCommand);
    }
}
