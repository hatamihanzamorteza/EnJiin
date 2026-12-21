namespace GameStudio.Platform.Storage;

/// <summary>
/// The OS-standard per-user locations EnJiin anchors its storage to. The
/// anchor folder name is deliberately different from the folder the
/// installer owns, so installing, updating and uninstalling the
/// application never touches user data.
/// </summary>
public static partial class StorageLocations
{
    /// <summary>
    /// The folder name used under the OS per-user local data root. The
    /// installer puts application files in a folder named after the product
    /// (for example <c>%LocalAppData%\EnJiin</c>); user state lives in
    /// <c>%LocalAppData%\EnJiinData</c> instead, which no installer step
    /// owns or deletes.
    /// </summary>
    public const string AnchorFolderName = "EnJiinData";

    /// <summary>
    /// Gets the OS-standard per-user local data directory (the non-roaming
    /// location). Windows: <c>%LOCALAPPDATA%</c>; macOS:
    /// <c>~/Library/Application Support</c>; Linux: the XDG data home,
    /// <c>~/.local/share</c> by default.
    /// </summary>
    /// <returns>The absolute path of the per-user local data directory.</returns>
    public static string GetUserDataRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            var localAppData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (!string.IsNullOrWhiteSpace(localAppData))
            {
                return localAppData;
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            var applicationSupport = Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (!string.IsNullOrWhiteSpace(applicationSupport))
            {
                return applicationSupport;
            }
        }

        // Linux (and every fallback): the XDG data home, falling back to
        // ~/.local/share when XDG_DATA_HOME is not set.
        var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdgDataHome))
        {
            return xdgDataHome;
        }

        var home = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(home))
        {
            throw new InvalidOperationException(
                "No per-user data location could be determined. " +
                "Set the ENJIIN_STATE_ROOT environment variable to an explicit path.");
        }

        return Path.Combine(home, ".local", "share");
    }

    /// <summary>
    /// Gets the default anchor directory: the per-user local data root plus
    /// the anchor folder name. The <c>bootstrap.json</c> pointer file lives
    /// here, so this location is fixed even when the user relocates the
    /// state, component or workspace roots.
    /// </summary>
    /// <returns>The absolute path of the anchor directory.</returns>
    public static string GetAnchorDirectory()
    {
        return Path.Combine(GetUserDataRoot(), AnchorFolderName);
    }

    /// <summary>
    /// Gets the default directory for the user's game project workspaces:
    /// the OS documents folder plus the product name. The user can change
    /// it in the first-run wizard and in Settings.
    /// </summary>
    /// <returns>The absolute path of the default workspace directory.</returns>
    public static string GetDefaultWorkspaceRoot()
    {
        var documents = Environment.GetFolderPath(
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(documents))
        {
            documents = GetUserDataRoot();
        }

        return Path.Combine(documents, "EnJiin");
    }
}
