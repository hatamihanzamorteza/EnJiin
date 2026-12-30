using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameStudio.Desktop.FirstRun;
using GameStudio.UI.ViewModels.FirstRun;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The wizard's keyboard navigation (Alt+Right / Alt+Left): the same
/// commands the buttons run, provable without a mouse. This is also how
/// the packaged-GUI smoke drives the installed app on a virtual
/// display, so the gesture failing would fail both this test and the
/// smoke - the headless proof catches it on every OS first.
/// </summary>
[Collection("headless-ui")]
public sealed class WizardKeyboardNavigationTests
{
    [AvaloniaFact]
    public void Alt_Right_advances_and_Alt_Left_goes_back()
    {
        var stateRoot = Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var viewModel = HeadlessWindowsTests.BuildWizardViewModel(stateRoot);
            var wizard = new FirstRunWizardWindow(viewModel);
            wizard.Show();
            try
            {
                wizard.Focus();

                Assert.Equal(0, viewModel.CurrentIndex);

                // A key pressed while the window itself is focused starts
                // its route at the window.
                SendKey(wizard, Key.Right, KeyModifiers.Alt);
                WaitUntil(() => viewModel.CurrentIndex == 1, "the wizard did not advance to the storage step");
                Assert.Equal("Set up EnJiin - Storage locations", wizard.Title);

                // A key pressed while a control inside the wizard is focused
                // bubbles up to the window bindings.
                var exitButton = FindButton(wizard);
                Assert.NotNull(exitButton);
                exitButton.Focus();
                SendKey(wizard, Key.Right, KeyModifiers.Alt);
                WaitUntil(
                    () => viewModel.CurrentIndex == 2,
                    $"the wizard did not advance to the components step (index {viewModel.CurrentIndex}, status: '{viewModel.StatusMessage}')");
                Assert.Equal("Set up EnJiin - Components", wizard.Title);

                SendKey(wizard, Key.Left, KeyModifiers.Alt);
                WaitUntil(() => viewModel.CurrentIndex == 1, "the wizard did not go back to the storage step");
            }
            finally
            {
                wizard.Close();
            }
        }
        finally
        {
            TryDelete(stateRoot);
        }
    }

    private static void SendKey(Window window, Key key, KeyModifiers modifiers)
    {
        window.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers,
        });
    }

    private static Button? FindButton(Visual visual)
    {
        if (visual is Button button)
        {
            return button;
        }

        foreach (var child in visual.GetVisualChildren())
        {
            var found = FindButton(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static void WaitUntil(Func<bool> condition, string failure)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }

        Assert.True(condition(), failure);
    }

    private static void TryDelete(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // The test never created it.
        }
    }
}
