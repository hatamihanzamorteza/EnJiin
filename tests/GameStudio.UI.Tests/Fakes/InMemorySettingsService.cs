using GameStudio.UI.Services;

namespace GameStudio.UI.Tests;

/// <summary>
/// Settings service fake that keeps the settings in memory and records the
/// last saved snapshot.
/// </summary>
internal sealed class InMemorySettingsService : ISettingsService
{
    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="InMemorySettingsService"/> class.
    /// </summary>
    /// <param name="initial">The settings returned before anything is saved.</param>
    public InMemorySettingsService(AppSettings initial)
    {
        Current = initial;
    }

    /// <summary>Gets or sets the settings returned by <see cref="Load"/>.</summary>
    public AppSettings Current { get; set; }

    /// <summary>Gets the settings of the last <see cref="Save"/> call, or null.</summary>
    public AppSettings? Saved { get; private set; }

    /// <inheritdoc />
    public AppSettings Load()
    {
        return Current;
    }

    /// <inheritdoc />
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Current = settings;
        Saved = settings;
    }

    /// <inheritdoc />
    public bool Exists()
    {
        return _exists;
    }

    private bool _exists = true;
}
