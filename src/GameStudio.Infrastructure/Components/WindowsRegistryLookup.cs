using GameStudio.Components.Resolution;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// The Windows registry lookup for component discovery. The EDB
/// PostgreSQL installer records every installation under
/// <c>HKEY_LOCAL_MACHINE\SOFTWARE\PostgreSQL\Installations\postgresql-x64-&lt;major&gt;</c>
/// with values <c>Base Directory</c> (the install root, for example
/// <c>C:\Program Files\PostgreSQL\17</c>) and <c>Version</c>; other
/// operating systems have no registry and no implementation. The
/// component library only sees the <see cref="IRegistryLookup"/> port, so
/// discovery remains testable through fakes and stays free of the
/// registry package.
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
        try
        {
            using var baseKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(baseKeyPath);
            if (baseKey is null)
            {
                return [];
            }

            foreach (var subKeyName in baseKey.GetSubKeyNames())
            {
                using var subKey = baseKey.OpenSubKey(subKeyName);
                if (subKey?.GetValue("Base Directory") is not string root || string.IsNullOrWhiteSpace(root))
                {
                    continue;
                }

                var versionText = subKey.GetValue("Version") as string;
                installations.Add(new RegistryInstallation(root, versionText, $@"HKLM\{baseKeyPath}\{subKeyName}"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // A registry that cannot be read is treated as no
            // installations: path candidates and the PATH still work.
            return [];
        }

        return installations;
    }
}
