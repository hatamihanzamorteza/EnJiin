using GameStudio.Desktop.Startup;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels.FirstRun;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// The engine of the unattended first run: it runs the first startup
/// segment, then drives the wizard's own view models - the defaults
/// validated and applied, the command line's consent given to every
/// offered download, the choices persisted and the tail of the
/// pipeline executed - and reports the exit code. The steps and the
/// wizard are injected so tests can drive fakes; every branch writes
/// one plain line to the output.
/// </summary>
public sealed class HeadlessFirstRunRunner(
    Func<SingleInstanceStep, StartupPipeline> pipelineFactory,
    Func<StartupContext, StartupFirstRunProvisioner, FirstRunWizardViewModel> wizardFactory,
    TextWriter? stdout = null,
    TextWriter? stderr = null)
{
    private readonly TextWriter _stdout = stdout ?? Console.Out;
    private readonly TextWriter _stderr = stderr ?? Console.Error;

    /// <summary>
    /// Runs the unattended first run.
    /// </summary>
    /// <param name="offline">Whether <c>--offline</c> was passed: no network access is attempted.</param>
    /// <returns>0 when the machine is provisioned or already was; 1 when the setup failed.</returns>
    public async Task<int> RunAsync(bool offline)
    {
        var context = new StartupContext();
        var singleInstance = new SingleInstanceStep();
        try
        {
            var first = await pipelineFactory(singleInstance).RunAsync(context).ConfigureAwait(false);
            if (!first.Succeeded)
            {
                await _stderr.WriteLineAsync(
                    first.Failure?.FailureMessage ?? "The unattended setup failed before it could start.").ConfigureAwait(false);
                return 1;
            }

            if (!context.IsFirstRun)
            {
                await _stdout.WriteLineAsync("EnJiin is already set up on this machine; nothing to do.").ConfigureAwait(false);
                return 0;
            }

            var policyOverride = offline
                ? GameStudio.Platform.Policy.MachinePolicy.Load() with { Offline = true }
                : null;
            var wizard = wizardFactory(context, new StartupFirstRunProvisioner(context, policyOverride));

            // Welcome -> storage -> components: the defaults are
            // validated and applied (directories created, bootstrap
            // pointer written).
            if (await MoveAsync(wizard).ConfigureAwait(false) is { } welcomeFailed)
            {
                return welcomeFailed;
            }

            if (await MoveAsync(wizard).ConfigureAwait(false) is { } storageFailed)
            {
                return storageFailed;
            }

            await wizard.Components.EnteredCompletion.ConfigureAwait(false);

            // The command line consents to every download the catalog
            // offers; anything not downloadable is a failure that only
            // the interactive wizard can resolve.
            foreach (var row in wizard.Components.Rows.Where(row => row.CanDownload))
            {
                row.DownloadConsented = true;
            }

            // Components -> database -> provisioning: the choices are
            // persisted and the tail of the startup pipeline runs.
            if (await MoveAsync(wizard).ConfigureAwait(false) is { } componentsFailed)
            {
                return componentsFailed;
            }

            if (await MoveAsync(wizard).ConfigureAwait(false) is { } databaseFailed)
            {
                return databaseFailed;
            }

            await wizard.Provisioning.CurrentRun.ConfigureAwait(false);

            if (!wizard.Provisioning.IsCompleted)
            {
                await _stderr.WriteLineAsync(
                    $"The unattended setup stopped at '{wizard.Provisioning.FailedStep}': {wizard.Provisioning.FailureMessage}").ConfigureAwait(false);
                await _stderr.WriteLineAsync(
                    "Run EnJiin without --accept-defaults to open the setup wizard and choose manually.").ConfigureAwait(false);
                return 1;
            }

            await _stdout.WriteLineAsync("EnJiin is set up with the default locations.").ConfigureAwait(false);
            return 0;
        }
        finally
        {
            try
            {
                context.DatabaseProvisioner?.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception)
            {
                // The exit path never blocks on a refusing cluster; the
                // next start recovers it through pg_ctl.
            }

            context.FileLog?.Dispose();
            singleInstance.Guard?.Dispose();
        }
    }

    /// <summary>
    /// Moves the wizard forward one step, reporting why it did not.
    /// </summary>
    /// <param name="wizard">The wizard being driven.</param>
    /// <returns>1 and the reason when the step blocked; null when it moved.</returns>
    private async Task<int?> MoveAsync(FirstRunWizardViewModel wizard)
    {
        var before = wizard.CurrentIndex;
        await wizard.NextCommand.ExecuteAsync(null).ConfigureAwait(false);

        if (wizard.CurrentIndex > before)
        {
            return null;
        }

        var reason = string.IsNullOrWhiteSpace(wizard.StatusMessage)
            ? wizard.CurrentStep.Validate()
            : wizard.StatusMessage;
        await _stderr.WriteLineAsync(
            "The unattended setup stopped at '" + wizard.CurrentStep.StepTitle + "': " + reason).ConfigureAwait(false);
        await _stderr.WriteLineAsync(
            "Run EnJiin without --accept-defaults to open the setup wizard and choose manually.").ConfigureAwait(false);
        return 1;
    }
}
