using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>The message dialog window.</summary>
public sealed partial class MessageDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="MessageDialog"/> class.</summary>
    public MessageDialog()
    {
        // The generated InitializeComponent (never write it by hand -
        // see ADR 0018); the product icon matches the main window.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
    }
}
