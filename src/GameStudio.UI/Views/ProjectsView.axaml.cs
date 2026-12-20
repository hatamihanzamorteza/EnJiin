using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>Shows the projects page.</summary>
public sealed partial class ProjectsView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="ProjectsView"/> class.</summary>
    public ProjectsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => UiPage.LoadViewModel(this);
    }
}
