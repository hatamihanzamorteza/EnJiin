using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>The New character dialog window.</summary>
public sealed partial class NewCharacterDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="NewCharacterDialog"/> class.</summary>
    public NewCharacterDialog()
    {
        // The generated InitializeComponent (never write it by hand -
        // see ADR 0018); the product icon matches the main window.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
    }
}
