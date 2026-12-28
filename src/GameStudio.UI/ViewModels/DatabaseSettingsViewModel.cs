using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The database page of the settings: the mode, the managed cluster's
/// status (its major version and data directory), where its backups
/// land, and opening that folder. The facts are read through a port so
/// no I/O lives here; the mode and the external connection string
/// persist through the settings service and the secret store, exactly
/// as the first-run wizard does.
/// </summary>
public sealed partial class DatabaseSettingsViewModel : ViewModelBase
{
    private readonly ISettingsService _settingsService;
    private readonly ISecretStore _secretStore;
    private readonly IDatabaseStatusProvider _status;
    private readonly IHostIntegration _host;

    /// <summary>
    /// Initializes the database page.
    /// </summary>
    /// <param name="settingsService">Persists the mode.</param>
    /// <param name="secretStore">Stores the external connection string.</param>
    /// <param name="status">Reads the managed cluster's facts.</param>
    /// <param name="host">Opens the backup directory.</param>
    public DatabaseSettingsViewModel(
        ISettingsService settingsService,
        ISecretStore secretStore,
        IDatabaseStatusProvider status,
        IHostIntegration host)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Database";

    /// <summary>Gets the selectable database modes.</summary>
    public IReadOnlyList<string> DatabaseModes { get; } =
    [
        DatabaseModeNames.Managed,
        DatabaseModeNames.External,
    ];

    /// <summary>Gets or sets the selected database mode.</summary>
    [ObservableProperty]
    private string _databaseMode = DatabaseModeNames.Managed;

    /// <summary>Gets or sets the external connection string; blank keeps the stored one.</summary>
    [ObservableProperty]
    private string _externalConnectionString = string.Empty;

    /// <summary>Gets or sets the status text describing the managed cluster.</summary>
    [ObservableProperty]
    private string _clusterStatusText = string.Empty;

    /// <summary>Gets or sets the directory receiving the database backups.</summary>
    [ObservableProperty]
    private string _backupDirectory = string.Empty;


    /// <summary>Gets a value indicating whether the external connection settings apply.</summary>
    public bool IsExternalDatabase => DatabaseMode == DatabaseModeNames.External;

    /// <inheritdoc />
    public override async Task LoadAsync(CancellationToken cancellationToken)
    {
        var settings = _settingsService.Load();
        DatabaseMode = settings.DatabaseMode == GameStudio.Application.DatabaseMode.External
            ? DatabaseModeNames.External
            : DatabaseModeNames.Managed;
        ExternalConnectionString =
            await _secretStore.LoadAsync(settings.ExternalDatabaseSecretKey).ConfigureAwait(true)
            ?? string.Empty;

        var snapshot = _status.GetStatus();
        ClusterStatusText = snapshot.ClusterMajor is { } major
            ? $"Managed PostgreSQL {major} cluster at {snapshot.DataDirectory}."
            : "No managed database cluster has been created yet; it is created on the first start.";
        BackupDirectory = snapshot.BackupDirectory;
    }

    /// <summary>Persists the mode and the external connection string.</summary>
    /// <returns>A command that saves the settings.</returns>
    [RelayCommand]
    private async Task SaveAsync()
    {
        var mode = DatabaseMode == DatabaseModeNames.External
            ? GameStudio.Application.DatabaseMode.External
            : GameStudio.Application.DatabaseMode.Managed;
        var settings = _settingsService.Load();
        _settingsService.Save(settings with { DatabaseMode = mode });

        var connection = ExternalConnectionString.Trim();
        if (mode == GameStudio.Application.DatabaseMode.External && connection.Length > 0)
        {
            await _secretStore.SaveAsync(settings.ExternalDatabaseSecretKey, connection).ConfigureAwait(true);
        }

        StatusMessage = "Database settings saved. The new mode applies on the next start of EnJiin.";
    }

    /// <summary>Opens the backups directory in the system file browser.</summary>
    /// <returns>A command that opens the folder.</returns>
    [RelayCommand]
    private void OpenBackups()
    {
        if (Directory.Exists(BackupDirectory))
        {
            _host.OpenDirectory(BackupDirectory);
        }
        else
        {
            StatusMessage = "No backups exist yet; one is written before every migration and upgrade.";
        }
    }

    partial void OnDatabaseModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsExternalDatabase));
    }

    /// <summary>Display names of the database modes.</summary>
    public static class DatabaseModeNames
    {
        /// <summary>The private local instance.</summary>
        public const string Managed = "Managed (local)";

        /// <summary>An existing server supplied by the user.</summary>
        public const string External = "External server";
    }
}
