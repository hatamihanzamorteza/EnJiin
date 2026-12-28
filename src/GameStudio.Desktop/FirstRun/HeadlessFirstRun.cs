using GameStudio.Desktop.Startup;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels.FirstRun;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// The unattended first run behind <c>--first-run --accept-defaults</c>:
/// the command line is the explicit consent, so the wizard's own view
/// models are driven with the defaults - no window, no input - and the
/// process exits when provisioning finishes. Scripts and CI use it to
/// provision a machine without a desktop session; the same persistence
/// and the same pipeline steps run as in the interactive wizard.
/// </summary>
public static class HeadlessFirstRun
{
    /// <summary>
    /// Runs the unattended first run with the production steps.
    /// </summary>
    /// <param name="offline">Whether <c>--offline</c> was passed: no network access is attempted.</param>
    /// <returns>0 when the machine is provisioned or already was; 1 when the setup failed.</returns>
    public static Task<int> RunAsync(bool offline)
    {
        var runner = new HeadlessFirstRunRunner(
            BuildProductionPipeline,
            (context, provisioner) => FirstRunWizardBuilder.Build(
                FirstRunEntryKind.FirstRun,
                context,
                new NullFolderPicker(),
                new NpgsqlExternalDatabaseTester(),
                provisioner,
                stateRoot => new JsonSettingsService(stateRoot),
                stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
                AppContext.BaseDirectory));
        return runner.RunAsync(offline);
    }

    /// <summary>
    /// Builds the first segment of the startup pipeline: the single
    /// instance slot, the storage roots, the file log and the settings.
    /// </summary>
    /// <param name="singleInstance">The step that owns the single-instance slot for the run.</param>
    /// <returns>The pipeline of the segment.</returns>
    internal static StartupPipeline BuildProductionPipeline(SingleInstanceStep singleInstance)
    {
        return new StartupPipeline(
        [
            singleInstance,
            new ResolveStorageStep(),
            new FileLoggingStep(),
            new LoadSettingsStep(acceptDefaultsSilently: true),
        ]);
    }

    private sealed class NullFolderPicker : IFolderPicker
    {
        /// <inheritdoc />
        public Task<string?> PickFolderAsync(string title)
        {
            return Task.FromResult<string?>(null);
        }

        /// <inheritdoc />
        public Task<string?> PickFileAsync(string title)
        {
            return Task.FromResult<string?>(null);
        }
    }
}
