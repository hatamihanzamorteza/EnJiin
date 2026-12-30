using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// Runs the tail of the startup pipeline - component reconciliation,
/// the database, the migrations - with the choices the first-run
/// wizard confirmed, on the same startup context the host owns. The
/// wizard's cancel button flows into every step through the context's
/// cancellation token, and on success the context carries the
/// connection string, the component statuses and the managed
/// provisioner straight into the host.
/// </summary>
public sealed class StartupFirstRunProvisioner : IFirstRunProvisioner
{
    private readonly StartupContext _context;
    private readonly GameStudio.Platform.Policy.MachinePolicy? _policyOverride;

    /// <summary>
    /// Initializes the provisioner with the context it mutates and the
    /// policy override for <c>--offline</c> runs.
    /// </summary>
    /// <param name="context">The host's startup context; the confirmed choices are applied to it.</param>
    /// <param name="policyOverride">Replaces the loaded machine policy, for the --offline run modifier.</param>
    public StartupFirstRunProvisioner(
        StartupContext context,
        GameStudio.Platform.Policy.MachinePolicy? policyOverride = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _policyOverride = policyOverride;
    }

    /// <inheritdoc />
    public async Task<FirstRunOutcome> ProvisionAsync(
        FirstRunChoices choices,
        IProgress<string> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(progress);

        // Apply the confirmed choices; every following step resolves
        // from these. The token is re-armed per run so a retry after a
        // cancelled attempt starts clean.
        _context.Storage = choices.Storage;
        _context.Settings = choices.Settings;
        _context.CancellationToken = cancellationToken;

        var pipeline = new StartupPipeline(
        [
            // Downloads the user pointed at their own folder are
            // installed there first, so the reconciliation that follows
            // resolves them like any user-chosen installation. Rows
            // that kept the default folder download through the
            // reconcile step below.
            new ChosenFolderDownloadStep(choices.Downloads),

            // The wizard's ticked download boxes - or the command line's
            // --accept-defaults - are the explicit consent to every
            // download provisioning needs; nothing asks again.
            new ReconcileComponentsStep(
                _policyOverride,
                new ComponentReconcileOptions(DownloadExplicitlyRequested: true)),
            new StartDatabaseStep(),
            new MigrateDatabaseStep(),
        ]);

        var result = await pipeline.RunAsync(
            _context,
            (_, name) => progress.Report(name)).ConfigureAwait(false);

        if (result.Succeeded)
        {
            return FirstRunOutcome.Success(
                _context.DatabaseConnectionString ?? string.Empty,
                _context.ComponentStatuses ?? []);
        }

        return FirstRunOutcome.Failure(
            result.FailedStep ?? "Provisioning",
            result.Failure?.FailureMessage ?? "Provisioning failed.",
            result.Diagnostics);
    }
}
