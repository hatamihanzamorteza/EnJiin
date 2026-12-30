using System.Runtime.Versioning;
using GameStudio.Components.Resolution;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// The Windows registry lookup for component discovery. The EDB
/// PostgreSQL installer records every installation under
/// <c>HKEY_LOCAL_MACHINE\SOFTWARE\PostgreSQL\Installations\postgresql-x64-&lt;major&gt;</c>
/// with values <c>Base Directory</c> (the install root, for example
/// <c>C:\Program Files\PostgreSQL\17</c>) and <c>Version</c>. Both
/// registry hives that can hold installations are read - the machine's
/// (HKLM) and the current user's (HKCU, used by per-user installs) -
/// each through its 64-bit and 32-bit views, because a 32-bit installer
/// records under the WOW6432Node view. Duplicates across views are
/// collapsed. Other operating systems have no registry and no
/// implementation. The component library only sees the
/// <see cref="IRegistryLookup"/> port, so discovery remains testable
/// through fakes and stays free of the registry package.
/// </summary>
public sealed class WindowsRegistryLookup : IRegistryLookup
{
    /// <summary>Gets the component registry keys this lookup understands.</summary>
    public static IReadOnlyDictionary<string, string> ComponentKeys { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["postgresql"] = @"SOFTWARE\PostgreSQL\Installations",
    };

    /// <inheritdoc />
    public IReadOnlyList<RegistryInstallation> FindInstallations(string componentKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(componentKey);

        if (!OperatingSystem.IsWindows())
        {
            return [];
        }

        if (!ComponentKeys.TryGetValue(componentKey, out var baseKeyPath))
        {
            return [];
        }

        var installations = new List<RegistryInstallation>();
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // HKLM through both views first (the common machine-wide
        // install), then HKCU through both views (per-user installs).
        foreach (var (hiveName, hive) in new[]
        {
            ("HKLM", Microsoft.Win32.RegistryHive.LocalMachine),
            ("HKCU", Microsoft.Win32.RegistryHive.CurrentUser),
        })
        {
            foreach (var view in new[]
            {
                Microsoft.Win32.RegistryView.Registry64,
                Microsoft.Win32.RegistryView.Registry32,
            })
            {
                CollectHive(hiveName, hive, view, baseKeyPath, installations, seenRoots);
            }
        }

        return installations;
    }

    [SupportedOSPlatform("windows")]
    private static void CollectHive(
        string hiveName,
        Microsoft.Win32.RegistryHive hive,
        Microsoft.Win32.RegistryView view,
        string baseKeyPath,
        List<RegistryInstallation> installations,
        HashSet<string> seenRoots)
    {
        try
        {
            using var hiveKey = Microsoft.Win32.RegistryKey.OpenBaseKey(hive, view);
            using var baseKey = hiveKey.OpenSubKey(baseKeyPath);
            if (baseKey is null)
            {
                return;
            }

            foreach (var subKeyName in baseKey.GetSubKeyNames())
            {
                using var subKey = baseKey.OpenSubKey(subKeyName);
                if (subKey?.GetValue("Base Directory") is not string root || string.IsNullOrWhiteSpace(root))
                {
                    continue;
                }

                // The same installation is often visible through both
                // the 64-bit and the 32-bit view; it is one installation.
                if (!seenRoots.Add(root))
                {
                    continue;
                }

                var versionText = subKey.GetValue("Version") as string;
                installations.Add(new RegistryInstallation(root, versionText, $@"{hiveName}\{baseKeyPath}\{subKeyName}"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // A registry that cannot be read is treated as no
            // installations: path candidates and the PATH still work.
        }
    }
}
