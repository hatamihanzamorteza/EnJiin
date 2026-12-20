using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace GameStudio.Desktop;

/// <summary>
/// Hosts the EnJiin shell (GameStudio.UI.Views.MainWindowView) and owns the
/// dialogs shown through the UI dialog service.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
