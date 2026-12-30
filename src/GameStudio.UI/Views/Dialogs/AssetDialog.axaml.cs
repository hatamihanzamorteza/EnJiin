using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>The New asset dialog window.</summary>
public sealed partial class AssetDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="AssetDialog"/> class.</summary>
    public AssetDialog()
    {
        // The generated InitializeComponent (never write it by hand -
        // see ADR 0018); the product icon matches the main window.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
    }
}
