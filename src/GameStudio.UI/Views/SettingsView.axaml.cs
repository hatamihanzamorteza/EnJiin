using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>Shows the settings page.</summary>
public sealed partial class SettingsView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="SettingsView"/> class.</summary>
    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => UiPage.LoadViewModel(this);
    }
}
