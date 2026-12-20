using GameStudio.UI.Services;

namespace GameStudio.UI.Tests;

/// <summary>
/// Theme service fake: applies nothing, records the applied modes.
/// </summary>
internal sealed class FakeThemeService : IThemeService
{
    /// <summary>Gets the mode applied last; System by default.</summary>
    public string Current { get; private set; } = IThemeService.SystemMode;

    /// <summary>Gets the applied modes in order, for assertions.</summary>
    public List<string> AppliedModes { get; } = [];

    /// <inheritdoc />
    public void Apply(string mode)
    {
        Current = mode;
        AppliedModes.Add(mode);
    }
}
