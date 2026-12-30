using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels.FirstRun;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// Assembles the first-run wizard from a startup context: the storage
/// the pipeline resolved, the component service bound to the confirmed
/// components root (the same construction rules the pipeline step
/// uses), the secret-backed connection-string prefill and the
/// provisioner that reruns the tail of the pipeline. One builder means
/// the wizard, the recovery flow and the pipeline can never disagree
/// about how components are resolved.
/// </summary>
public static class FirstRunWizardBuilder
{
    /// <summary>
    /// Builds the wizard view model.
    /// </summary>
    /// <param name="entry">How the wizard is opened: a real first run, or the recovery flow after a startup failure.</param>
    /// <param name="context">The startup context with storage and settings resolved.</param>
    /// <param name="picker">The folder and file picker owned by the wizard window.</param>
    /// <param name="tester">Tests an external connection string.</param>
    /// <param name="provisioner">Runs the tail of the pipeline with the confirmed choices.</param>
    /// <param name="settingsFactory">Creates the settings service for a state root.</param>
    /// <param name="secretStoreFactory">Creates the secret store for a state root.</param>
    /// <param name="appBaseDirectory">The application's own folder, which storage must not live in.</param>
    /// <param name="failure">The failure that opened the wizard, in recovery mode.</param>
    /// <returns>The wizard view model, ready for the window.</returns>
    public static FirstRunWizardViewModel Build(
        FirstRunEntryKind entry,
        StartupContext context,
        IFolderPicker picker,
        IExternalDatabaseTester tester,
        IFirstRunProvisioner provisioner,
        Func<string, ISettingsService> settingsFactory,
        Func<string, ISecretStore> secretStoreFactory,
        string appBaseDirectory,
        (string FailedStep, string Message, string Diagnostics)? failure = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(tester);
        ArgumentNullException.ThrowIfNull(provisioner);
        ArgumentNullException.ThrowIfNull(settingsFactory);
        ArgumentNullException.ThrowIfNull(secretStoreFactory);
        ArgumentException.ThrowIfNullOrWhiteSpace(appBaseDirectory);

        var storage = context.Storage ?? throw new ArgumentException(
            "The startup context has no resolved storage; the wizard cannot open.", nameof(context));
        var settings = context.Settings ?? AppSettings.Default;
        var policy = GameStudio.Platform.Policy.MachinePolicy.Load();

        var wizard = new FirstRunWizardViewModel(
            entry,
            settings,
            storage,
            settingsFactory,
            secretStoreFactory,
            new WelcomeStepViewModel(),
            new StorageStepViewModel(storage, picker, new StorageLocationValidator(), appBaseDirectory),
            new ComponentsStepViewModel(
                componentsRoot => ComponentServiceBuilder.Build(componentsRoot, settings, policy, storage.StateRoot),
                picker,
                storage.ComponentsRoot,
                new ComponentPrerequisiteChecker(),
                new StorageSpaceInfo()),
            new DatabaseStepViewModel(tester, LoadExistingSecret),
            new ProvisioningStepViewModel(provisioner))
        {
            LogDirectory = context.FileLog is null
                ? null
                : Path.GetDirectoryName(context.FileLog.CurrentFilePath),
        };

        if (failure is { } stopped)
        {
            wizard.ShowRecoveryFailure(stopped.FailedStep, stopped.Message, stopped.Diagnostics);
        }

        return wizard;

        async Task<string?> LoadExistingSecret()
        {
            var secretStore = secretStoreFactory(storage.StateRoot);
            return await secretStore.LoadAsync(SecretKeys.ExternalDatabase).ConfigureAwait(false);
        }
    }
}
