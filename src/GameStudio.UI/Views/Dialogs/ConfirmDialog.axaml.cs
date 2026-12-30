using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>The confirmation dialog window.</summary>
public sealed partial class ConfirmDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="ConfirmDialog"/> class.</summary>
    public ConfirmDialog()
    {
        // The generated InitializeComponent (never write it by hand -
        // see ADR 0018); the product icon matches the main window.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
    }
}
