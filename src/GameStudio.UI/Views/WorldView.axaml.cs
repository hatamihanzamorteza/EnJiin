using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>Shows the world bible page.</summary>
public sealed partial class WorldView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="WorldView"/> class.</summary>
    public WorldView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => UiPage.LoadViewModel(this);
    }
}
