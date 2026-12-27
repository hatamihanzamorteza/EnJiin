using GameStudio.Infrastructure.Components;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// The wizard's prerequisite check backed by the Windows Visual C++
/// Redistributable detection: the EDB PostgreSQL binaries are built
/// with the MSVC v143 toolset and need the x64 runtime. The message
/// names the official Microsoft download, so a clean machine can fix
/// itself without guessing.
/// </summary>
public sealed class WindowsComponentPrerequisiteChecker : IComponentPrerequisiteChecker
{
    private readonly WindowsVcRuntimePrerequisite _vcRuntime = new();

    /// <inheritdoc />
    public bool IsSatisfied(CancellationToken cancellationToken)
    {
        // The prerequisite only exists on Windows; elsewhere downloaded
        // components run by definition.
        return !OperatingSystem.IsWindows() || _vcRuntime.IsPresent(cancellationToken);
    }

    /// <inheritdoc />
    public string MissingMessage =>
        "This machine is missing the Microsoft Visual C++ Redistributable for x64, which the PostgreSQL " +
        "component needs to run. Download it from " + WindowsVcRuntimePrerequisite.DownloadLink +
        " (the official Microsoft download), run it, then click Check again. Nothing can be downloaded " +
        "and used until then; pointing EnJiin at an existing PostgreSQL installation also works.";
}
