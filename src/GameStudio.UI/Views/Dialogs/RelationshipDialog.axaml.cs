using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>The New relationship dialog window.</summary>
public sealed partial class RelationshipDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="RelationshipDialog"/> class.</summary>
    public RelationshipDialog()
    {
        // The generated InitializeComponent (never write it by hand -
        // see ADR 0018); the product icon matches the main window.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
    }
}
