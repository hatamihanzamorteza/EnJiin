using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GameStudio.UI.ViewModels.FirstRun;

namespace GameStudio.UI.Views.FirstRun;

/// <summary>
/// The wizard's chrome: the step header, the recovery banner with the
/// redacted diagnostics of the run that opened it, the current step's
/// content and the navigation buttons. All logic lives in the view
/// model; the code-behind only touches the clipboard and the file
/// manager, which are view concerns.
/// </summary>
public sealed partial class FirstRunWizardView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="FirstRunWizardView"/> class.</summary>
    public FirstRunWizardView()
    {
        InitializeComponent();
        AttachedToVisualTree += OnAttachedToVisualTree;
    }

    /// <summary>Gets the diagnostics copied to the clipboard, if any.</summary>
    public string? CopiedDiagnostics { get; private set; }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        // Keyboard users and screen readers start on the step content,
        // not on the window chrome.
        FindFirstInput(this)?.Focus();
    }

    private static InputElement? FindFirstInput(Control parent)
    {
        if (parent is TextBox or ComboBox or CheckBox or RadioButton)
        {
            return parent;
        }

        foreach (var child in parent.GetVisualChildren().OfType<Control>())
        {
            var found = FindFirstInput(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private async void OnCopyDiagnostics(object? sender, RoutedEventArgs e)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null || DataContext is not FirstRunWizardViewModel viewModel)
        {
            return;
        }

        var text = viewModel.RecoveryDiagnostics;
        CopiedDiagnostics = text;
        await clipboard.SetTextAsync(text).ConfigureAwait(true);
    }

    private void OnOpenLogs(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not FirstRunWizardViewModel viewModel
            || string.IsNullOrEmpty(viewModel.LogDirectory)
            || !Directory.Exists(viewModel.LogDirectory))
        {
            return;
        }

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = viewModel.LogDirectory,
                    UseShellExecute = true,
                },
            };
            process.Start();
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            // Opening the folder is best-effort; the path is in the
            // diagnostics text either way.
        }
    }
}
