using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>Shows the documentation workspace page.</summary>
public sealed partial class DocumentationView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="DocumentationView"/> class.</summary>
    public DocumentationView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => UiPage.LoadViewModel(this);
    }
}
