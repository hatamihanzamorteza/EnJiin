using Avalonia.Controls;

namespace GameStudio.UI.Views;

/// <summary>The New project wizard dialog window.</summary>
public sealed partial class ProjectWizardDialog : Window
{
    /// <summary>Initializes a new instance of the <see cref="ProjectWizardDialog"/> class.</summary>
    public ProjectWizardDialog()
    {
        // The generated InitializeComponent (never write it by hand -
        // see ADR 0018); the product icon matches the main window.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
    }
}
