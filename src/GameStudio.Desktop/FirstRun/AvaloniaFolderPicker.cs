using Avalonia.Controls;
using Avalonia.Platform.Storage;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// The production folder and file picker: the operating system's own
/// dialogs through Avalonia's storage provider, opened by the wizard
/// window. The owner is resolved lazily because the window is created
/// after the view models that use the picker.
/// </summary>
public sealed class AvaloniaFolderPicker : IFolderPicker
{
    private readonly Func<Window?> _owner;

    /// <summary>
    /// Initializes the picker with the owner resolver.
    /// </summary>
    /// <param name="owner">Resolves the window the dialogs belong to; may return null while the window is not created yet.</param>
    public AvaloniaFolderPicker(Func<Window?> owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
    }

    /// <inheritdoc />
    public async Task<string?> PickFolderAsync(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var owner = _owner();
        if (owner is null)
        {
            return null;
        }

        var folders = await owner.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
            }).ConfigureAwait(true);

        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    /// <inheritdoc />
    public async Task<string?> PickFileAsync(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var owner = _owner();
        if (owner is null)
        {
            return null;
        }

        var files = await owner.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Component bundle (.zip)")
                    {
                        Patterns = ["*.zip"],
                    },
                ],
            }).ConfigureAwait(true);

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }
}
