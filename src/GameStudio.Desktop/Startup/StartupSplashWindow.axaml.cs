using Avalonia.Controls;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// The minimal splash shown while the startup pipeline runs: the product
/// version and the current step. It appears before any window exists, so
/// the user always sees the app is working rather than a dead taskbar
/// icon.
/// </summary>
public sealed partial class StartupSplashWindow : Window
{
    /// <summary>Initializes the splash window.</summary>
    public StartupSplashWindow()
    {
        InitializeComponent();
        VersionText.Text = $"Version {ProductInfo.InformationalVersion}";
        StepText.Text = "Starting...";
    }

    /// <summary>Updates the step display.</summary>
    /// <param name="stepName">The name of the step now running.</param>
    public void SetStep(string stepName)
    {
        StepText.Text = stepName + "...";
    }

    private void InitializeComponent()
    {
        Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(this);
    }
}
