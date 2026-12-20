using Avalonia;
using Avalonia.Styling;

namespace GameStudio.UI.Services;

/// <summary>
/// Applies theme modes to <see cref="Application.RequestedThemeVariant"/>.
/// Safe to use when no Avalonia application is running, such as in unit
/// tests: the current mode is tracked, the application is only touched when
/// it exists.
/// </summary>
public sealed class ThemeService : IThemeService
{
    /// <inheritdoc />
    public string Current { get; private set; } = IThemeService.SystemMode;

    /// <inheritdoc />
    public void Apply(string mode)
    {
        var variant = mode switch
        {
            IThemeService.SystemMode => ThemeVariant.Default,
            IThemeService.LightMode => ThemeVariant.Light,
            IThemeService.DarkMode => ThemeVariant.Dark,
            _ => throw new ArgumentException($"Unknown theme mode '{mode}'. Use System, Light or Dark.", nameof(mode)),
        };

        Current = mode;

        if (Avalonia.Application.Current is { } application)
        {
            application.RequestedThemeVariant = variant;
        }
    }
}
