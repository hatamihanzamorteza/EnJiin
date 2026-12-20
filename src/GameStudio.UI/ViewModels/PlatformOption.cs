using CommunityToolkit.Mvvm.ComponentModel;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One selectable checkbox of the technical wizard step: a target platform
/// with its selection state.
/// </summary>
public sealed partial class PlatformOption : ObservableObject
{
    /// <summary>Initializes a new instance of the <see cref="PlatformOption"/> class.</summary>
    /// <param name="platform">The platform value.</param>
    /// <param name="displayName">The display name of the platform.</param>
    /// <param name="isSelected">The initial selection state.</param>
    public PlatformOption(GameStudio.Domain.Platform platform, string displayName, bool isSelected)
    {
        Platform = platform;
        DisplayName = displayName;
        _isSelected = isSelected;
    }

    /// <summary>Gets the platform value.</summary>
    public GameStudio.Domain.Platform Platform { get; }

    /// <summary>Gets the display name of the platform.</summary>
    public string DisplayName { get; }

    /// <summary>Gets or sets a value indicating whether the platform is selected.</summary>
    [ObservableProperty]
    private bool _isSelected;
}
