using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using GameStudio.UI;
using GameStudio.UI.ViewModels.FirstRun;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// The thin window shell of the first-run wizard: it hosts the
/// wizard's chrome view (resolved from the view model by the host's
/// ViewLocator) and translates its lifetime into the host's
/// completion task. All logic lives in the view model and the chrome
/// view; the shell is deliberately plain C# - there is nothing in it
/// worth templating.
/// </summary>
public sealed class FirstRunWizardWindow : Window
{
    private readonly FirstRunWizardViewModel _viewModel;

    /// <summary>
    /// Initializes the window with its view model.
    /// </summary>
    /// <param name="viewModel">The wizard view model.</param>
    public FirstRunWizardWindow(FirstRunWizardViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        _viewModel = viewModel;

        Title = viewModel.Title;
        Width = 760;
        Height = 660;
        MinWidth = 620;
        MinHeight = 520;
        CanResize = true;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = ProductIcon.TryGetDefault();

        Content = new ContentControl { Content = viewModel };
        AutomationProperties.SetName((Avalonia.StyledElement)Content, "First run wizard");

        // The title names the current step, so the taskbar (and any
        // assistive tool) tells where in the setup the user is.
        viewModel.PropertyChanged += OnViewModelPropertyChanged;

        viewModel.CloseRequested += OnCloseRequested;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    /// <summary>
    /// Keyboard navigation for the whole wizard: Alt+Right and Alt+Left
    /// run the same commands as the buttons, so the flow is usable
    /// without a mouse. A key pressed before any control is focused
    /// starts its route at the window, and one pressed inside a control
    /// bubbles up to it - so handling it here covers both.
    /// </summary>
    /// <param name="e">The key event.</param>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Handled || e.KeyModifiers != KeyModifiers.Alt)
        {
            return;
        }

        if (e.Key == Key.Right && _viewModel.NextCommand.CanExecute(null))
        {
            _viewModel.NextCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Left && _viewModel.BackCommand.CanExecute(null))
        {
            _viewModel.BackCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FirstRunWizardViewModel.CurrentStep))
        {
            Title = $"{_viewModel.Title} - {_viewModel.CurrentStep.StepTitle}";
        }
    }

    private void OnCloseRequested(object? sender, bool completed)
    {
        Close();
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        // A close during provisioning cancels the work first; the
        // component store keeps only complete downloads, so stopping
        // mid-way leaves nothing half-installed.
        _viewModel.CancelProvisioningCommand.Execute(null);
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        // Covers the title-bar close, the Escape key and the exit
        // button: the host awaits the completion task, which must
        // settle even when the window is closed without a decision.
        _viewModel.WindowClosed();
    }
}
