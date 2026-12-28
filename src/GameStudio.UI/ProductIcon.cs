using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace GameStudio.UI;

/// <summary>
/// The window icon shared by every EnJiin window - the product's and the
/// dialogs' - loaded once from the assembly's embedded resources so it
/// works from any working directory: installed, published or under
/// test. A missing or unreadable icon is cosmetic: the helper returns
/// null and the window keeps the platform default, so it can never
/// break startup.
/// </summary>
public static class ProductIcon
{
    private static readonly WindowIcon? Default = LoadDefault();

    /// <summary>
    /// Gets the shared window icon, or null when the resource is missing
    /// or unreadable.
    /// </summary>
    /// <returns>The icon for <see cref="Window.Icon"/>, or null.</returns>
    public static WindowIcon? TryGetDefault() => Default;

    private static WindowIcon? LoadDefault()
    {
        try
        {
            var uri = new Uri(
                "avares://GameStudio.UI/assets/enjiin-icon-256.png",
                UriKind.Absolute);
            using var stream = Avalonia.Platform.AssetLoader.Open(uri);
            return new WindowIcon(stream);
        }
        catch (Exception)
        {
            // Cosmetic only; the platform default icon stays.
            return null;
        }
    }
}
