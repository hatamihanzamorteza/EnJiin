using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>Shows the production assets page.</summary>
public sealed partial class AssetsView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="AssetsView"/> class.</summary>
    public AssetsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => UiPage.LoadViewModel(this);
    }
}
