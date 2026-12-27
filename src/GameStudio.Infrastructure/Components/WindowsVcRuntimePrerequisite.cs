using System.Runtime.InteropServices;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// Whether an operating-system prerequisite of a component is present.
/// Implemented by the Windows Visual C++ Redistributable check; other
/// prerequisites follow the same shape when they appear.
/// </summary>
public interface IComponentPrerequisite
{
    /// <summary>
    /// Checks the prerequisite, best effort.
    /// </summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when the prerequisite is present.</returns>
    bool IsPresent(CancellationToken cancellationToken);
}

/// <summary>
/// Detects the Microsoft Visual C++ Redistributable for x64 that the
/// EDB PostgreSQL binaries for Windows need: they are built with the
/// MSVC v143 toolset, and on a clean machine without the runtime the
/// server fails to start with a missing-DLL error. Detection reads the
/// registry key the redistributable itself writes, and falls back to
/// probing whether the runtime DLLs load - which also catches
/// per-application copies. The official download is at
/// https://aka.ms/vs/17/release/vc_redist.x64.exe.
/// </summary>
public sealed class WindowsVcRuntimePrerequisite : IComponentPrerequisite
{
    /// <summary>The official Microsoft download page for the x64 redistributable.</summary>
    public const string DownloadLink = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

    private const string RuntimeKey = @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64";
    private const string WowRuntimeKey = @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x64";

    private readonly Func<string, object?> _registryValueReader;
    private readonly Func<string, bool> _libraryLoadProbe;

    /// <summary>
    /// Initializes the prerequisite with the production registry and
    /// load probes.
    /// </summary>
    public WindowsVcRuntimePrerequisite()
        : this(ReadRegistryValue, TryLoadLibrary)
    {
    }

    /// <summary>
    /// Initializes the prerequisite with injectable probes, for tests.
    /// </summary>
    /// <param name="registryValueReader">Reads one registry value by full key path and value name.</param>
    /// <param name="libraryLoadProbe">Tries to load a native library by name.</param>
    internal WindowsVcRuntimePrerequisite(
        Func<string, object?> registryValueReader,
        Func<string, bool> libraryLoadProbe)
    {
        _registryValueReader = registryValueReader ?? throw new ArgumentNullException(nameof(registryValueReader));
        _libraryLoadProbe = libraryLoadProbe ?? throw new ArgumentNullException(nameof(libraryLoadProbe));
    }

    /// <inheritdoc />
    public bool IsPresent(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_registryValueReader(@"HKLM\" + RuntimeKey + @"\Installed") is int or long or byte)
        {
            return true;
        }

        if (_registryValueReader(@"HKLM\" + WowRuntimeKey + @"\Installed") is int or long or byte)
        {
            return true;
        }

        // Load probe: the DLLs the EDB binaries import. A machine can
        // have the runtime without the registry key (copied DLLs), and
        // the registry can claim more than the DLLs that survive.
        return _libraryLoadProbe("vcruntime140.dll") && _libraryLoadProbe("vcruntime140_1.dll");
    }

    private static object? ReadRegistryValue(string fullPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            // The path arrives as HKLM\SOFTWARE\...\Runtimes\x64\Installed;
            // everything before the last separator is the key.
            var separator = fullPath.LastIndexOf('\\');
            var keyPath = fullPath[..separator];
            var valueName = fullPath[(separator + 1)..];
            if (!keyPath.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(keyPath[5..]);
            return key?.GetValue(valueName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // An unreadable registry counts as no runtime; the load probe
            // decides.
            return null;
        }
    }

    private static bool TryLoadLibrary(string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        var handle = NativeMethods.LoadLibrary(name);
        if (handle == nint.Zero)
        {
            return false;
        }

        NativeMethods.FreeLibrary(handle);
        return true;
    }

    private static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("kernel32", EntryPoint = "LoadLibraryW", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        internal static extern nint LoadLibrary(string fileName);

        [System.Runtime.InteropServices.DllImport("kernel32", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        internal static extern bool FreeLibrary(nint handle);
    }
}
