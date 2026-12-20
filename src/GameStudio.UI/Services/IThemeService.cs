namespace GameStudio.UI.Services;

/// <summary>
/// Applies the light, dark or system theme variant to the running
/// application.
/// </summary>
public interface IThemeService
{
    /// <summary>The system-following theme mode.</summary>
    public const string SystemMode = "System";

    /// <summary>The light theme mode.</summary>
    public const string LightMode = "Light";

    /// <summary>The dark theme mode.</summary>
    public const string DarkMode = "Dark";

    /// <summary>Gets the theme mode that was applied last.</summary>
    string Current { get; }

    /// <summary>Applies the specified theme mode.</summary>
    /// <param name="mode">One of <see cref="SystemMode"/>, <see cref="LightMode"/> or <see cref="DarkMode"/>.</param>
    void Apply(string mode);
}
