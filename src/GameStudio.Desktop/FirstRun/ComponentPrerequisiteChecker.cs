using GameStudio.Infrastructure.Components;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// The wizard's prerequisite check for downloaded components: the
/// Visual C++ Redistributable on Windows (the EDB PostgreSQL binaries
/// are built with the MSVC v143 toolset and need the x64 runtime) and
/// Rosetta 2 on Apple Silicon macOS (the only macOS PostgreSQL
/// binaries anyone publishes are x64, so an arm64 Mac runs them under
/// Rosetta). Each message names the official way to satisfy it, so a
/// clean machine can fix itself without guessing.
/// </summary>
public sealed class ComponentPrerequisiteChecker : IComponentPrerequisiteChecker
{
    private readonly WindowsVcRuntimePrerequisite _vcRuntime = new();
    private readonly RosettaPrerequisite _rosetta = new();

    /// <inheritdoc />
    public bool IsSatisfied(CancellationToken cancellationToken)
    {
        // Only one operating system's prerequisite can apply to the
        // machine running this code; everywhere else downloaded
        // components run by definition.
        if (OperatingSystem.IsWindows())
        {
            return _vcRuntime.IsPresent(cancellationToken);
        }

        return _rosetta.IsPresent(cancellationToken);
    }

    /// <inheritdoc />
    public string MissingMessage =>
        OperatingSystem.IsMacOS()
            ? "This Mac is missing Rosetta 2, which the PostgreSQL component needs because its binaries are x64. " +
              "Open Terminal and run '" + RosettaPrerequisite.InstallCommand + "' (Apple's documented command), " +
              "then click Check again. Nothing can be downloaded and used until then; pointing EnJiin at an " +
              "existing PostgreSQL installation also works."
            : "This machine is missing the Microsoft Visual C++ Redistributable for x64, which the PostgreSQL " +
              "component needs to run. Download it from " + WindowsVcRuntimePrerequisite.DownloadLink +
              " (the official Microsoft download), run it, then click Check again. Nothing can be downloaded " +
              "and used until then; pointing EnJiin at an existing PostgreSQL installation also works.";
}
