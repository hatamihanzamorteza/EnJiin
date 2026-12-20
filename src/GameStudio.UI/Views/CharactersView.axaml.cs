using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>Shows the characters page.</summary>
public sealed partial class CharactersView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="CharactersView"/> class.</summary>
    public CharactersView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => UiPage.LoadViewModel(this);
    }
}
