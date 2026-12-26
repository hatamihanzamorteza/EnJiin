using System.ComponentModel;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// The recovery panel of the startup failure window: the choices a user
/// can make when EnJiin cannot start, and the persistence of those
/// choices. This replaces the dead end where the app told users to "open
/// Settings" that no longer existed because the process was exiting: the
/// failure window itself offers the database mode, the external
/// connection string and a PostgreSQL directory, saves them, and the
/// startup pipeline reruns with the new configuration. The full first-run
/// wizard (storage locations, component overview, provisioning progress)
/// layers on top of this in the UI phase.
/// </summary>
public sealed class StartupRecoveryViewModel : INotifyPropertyChanged
{
    private static readonly IReadOnlyDictionary<string, string> EmptyPaths =
        new Dictionary<string, string>();

    private readonly AppSettings _current;
    private readonly ISettingsService _settingsService;
    private readonly ISecretStore _secretStore;

    private bool _useManagedDatabase;
    private bool _useExternalDatabase;
    private string _externalConnectionString = string.Empty;
    private string _postgresDirectory = string.Empty;

    /// <summary>
    /// Initializes the view model from the settings the failed startup
    /// run used.
    /// </summary>
    /// <param name="current">The settings the pipeline loaded when it failed.</param>
    /// <param name="settingsService">Persists the new choices.</param>
    /// <param name="secretStore">Stores the external connection string.</param>
    public StartupRecoveryViewModel(
        AppSettings current,
        ISettingsService settingsService,
        ISecretStore secretStore)
    {
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));

        _useManagedDatabase = current.DatabaseMode != DatabaseMode.External;
        _useExternalDatabase = current.DatabaseMode == DatabaseMode.External;

        var existing = current.ComponentPaths?.GetValueOrDefault("postgresql");
        if (!string.IsNullOrWhiteSpace(existing))
        {
            _postgresDirectory = existing;
        }
    }

    /// <summary>Occurs when the user asked to retry startup with the saved choices.</summary>
    public event EventHandler? RetryRequested;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gets or sets a value indicating whether the managed local database
    /// should be used (PostgreSQL component required).
    /// </summary>
    public bool UseManagedDatabase
    {
        get => _useManagedDatabase;
        set
        {
            if (SetField(ref _useManagedDatabase, value) && value)
            {
                UseExternalDatabase = false;
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether an external PostgreSQL
    /// server should be used (zero components required).
    /// </summary>
    public bool UseExternalDatabase
    {
        get => _useExternalDatabase;
        set
        {
            if (SetField(ref _useExternalDatabase, value) && value)
            {
                UseManagedDatabase = false;
            }
        }
    }

    /// <summary>
    /// Gets or sets the external connection string. Empty means "keep
    /// whatever secret is already stored".
    /// </summary>
    public string ExternalConnectionString
    {
        get => _externalConnectionString;
        set => SetField(ref _externalConnectionString, value);
    }

    /// <summary>
    /// Gets or sets a user-chosen PostgreSQL directory for the managed
    /// database (the folder containing its bin directory, or on PATH
    /// setups the bin folder itself). Empty means "keep discovery".
    /// </summary>
    public string PostgresDirectory
    {
        get => _postgresDirectory;
        set => SetField(ref _postgresDirectory, value);
    }

    /// <summary>
    /// Saves the choices: the mode and component path to the settings
    /// file, the connection string to the secret store (never plain-text
    /// settings).
    /// </summary>
    /// <returns>A task that completes when the choices are persisted.</returns>
    public async Task SaveAsync()
    {
        var mode = _useExternalDatabase ? DatabaseMode.External : DatabaseMode.Managed;

        IReadOnlyDictionary<string, string>? componentPaths = _current.ComponentPaths;
        var directory = _postgresDirectory.Trim();
        if (directory.Length > 0)
        {
            var withPostgres = new Dictionary<string, string>(_current.ComponentPaths ?? EmptyPaths)
            {
                ["postgresql"] = directory,
            };
            componentPaths = withPostgres;
        }
        else if (_current.ComponentPaths?.ContainsKey("postgresql") == true)
        {
            var withoutPostgres = new Dictionary<string, string>(_current.ComponentPaths);
            withoutPostgres.Remove("postgresql");
            componentPaths = withoutPostgres.Count > 0 ? withoutPostgres : null;
        }

        _settingsService.Save(_current with
        {
            DatabaseMode = mode,
            ComponentPaths = componentPaths,
        });

        var connectionString = ExternalConnectionString.Trim();
        if (mode == DatabaseMode.External && connectionString.Length > 0)
        {
            await _secretStore.SaveAsync(SecretKeys.ExternalDatabase, connectionString).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Persists the choices and asks the host to rerun the startup
    /// pipeline.
    /// </summary>
    /// <returns>A task that completes when the choices are saved; the retry request is raised afterwards.</returns>
    public async Task SaveAndRetryAsync()
    {
        await SaveAsync().ConfigureAwait(false);
        RetryRequested?.Invoke(this, EventArgs.Empty);
    }

    private bool SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
