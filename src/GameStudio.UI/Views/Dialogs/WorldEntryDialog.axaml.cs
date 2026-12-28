using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>The New world entry dialog window.</summary>
public sealed partial class WorldEntryDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="WorldEntryDialog"/> class.</summary>
    public WorldEntryDialog()
    {
        // The generated InitializeComponent (never write it by hand -
        // see ADR 0018); the product icon matches the main window.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
    }
}
