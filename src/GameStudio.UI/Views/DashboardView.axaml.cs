using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>Shows the dashboard page.</summary>
public sealed partial class DashboardView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="DashboardView"/> class.</summary>
    public DashboardView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => UiPage.LoadViewModel(this);
    }
}
