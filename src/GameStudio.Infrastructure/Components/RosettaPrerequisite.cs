namespace GameStudio.Infrastructure.Components;

/// <summary>
/// Detects Rosetta 2 on Apple Silicon macOS: the only PostgreSQL
/// binaries anyone publishes for macOS are x64, so an arm64 machine
/// runs the managed service component through Rosetta. Detection
/// checks the runtime marker file the Rosetta installer itself writes;
/// every machine that is not an arm64 Mac has nothing to check. The
/// wizard's message names Apple's one documented install command.
/// </summary>
public sealed class RosettaPrerequisite : IComponentPrerequisite
{
    /// <summary>Apple's documented command that installs Rosetta 2.</summary>
    public const string InstallCommand = "softwareupdate --install-rosetta --agree-to-license";

    /// <summary>The marker file the Rosetta installer writes; its presence is the standard install check.</summary>
    public const string MarkerFile = "/Library/Apple/usr/share/rosetta/rosetta";

    private readonly Func<string, bool> _fileExistsProbe;

    /// <summary>
    /// Initializes the prerequisite with the production probe, which
    /// answers true everywhere except an arm64 Mac.
    /// </summary>
    public RosettaPrerequisite()
        : this(ProbeMarkerFile)
    {
    }

    /// <summary>
    /// Initializes the prerequisite with an injectable probe, for tests.
    /// </summary>
    /// <param name="fileExistsProbe">Checks whether a file exists at an absolute path.</param>
    internal RosettaPrerequisite(Func<string, bool> fileExistsProbe)
    {
        _fileExistsProbe = fileExistsProbe ?? throw new ArgumentNullException(nameof(fileExistsProbe));
    }

    /// <inheritdoc />
    public bool IsPresent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return _fileExistsProbe(MarkerFile);
    }

    private static bool ProbeMarkerFile(string path)
    {
        if (!OperatingSystem.IsMacOS()
            || System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier != "osx-arm64")
        {
            // Intel Macs run the x64 binaries natively; Windows and
            // Linux machines never fall back across architectures, so
            // nothing is missing there.
            return true;
        }

        return File.Exists(path);
    }
}
