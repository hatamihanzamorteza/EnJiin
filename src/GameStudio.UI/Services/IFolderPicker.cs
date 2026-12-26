namespace GameStudio.UI.Services;

/// <summary>
/// Picks a folder (or, for offline component bundles, a file) with the
/// operating system picker. A port so wizard view models stay testable:
/// the desktop host supplies the StorageProvider implementation, tests
/// a fake.
/// </summary>
public interface IFolderPicker
{
    /// <summary>
    /// Shows the folder picker.
    /// </summary>
    /// <param name="title">The picker title.</param>
    /// <returns>The chosen directory, or null when the dialog was cancelled.</returns>
    Task<string?> PickFolderAsync(string title);

    /// <summary>
    /// Shows the file picker for an offline component bundle.
    /// </summary>
    /// <param name="title">The picker title.</param>
    /// <returns>The chosen file path, or null when the dialog was cancelled.</returns>
    Task<string?> PickFileAsync(string title);
}
