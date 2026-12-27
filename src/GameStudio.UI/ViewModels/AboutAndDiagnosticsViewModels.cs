using CommunityToolkit.Mvvm.Input;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The about page: the product version, the source revision it was
/// built from, the licence, and the compliance documents shipped
/// inside the installation (the CycloneDX SBOM and the third-party
/// notices), each openable in place.
/// </summary>
public sealed partial class AboutViewModel : ViewModelBase
{
    private readonly IAboutInfoProvider _about;
    private readonly IHostIntegration _host;

    /// <summary>
    /// Initializes the about page.
    /// </summary>
    /// <param name="about">Reads the build's facts.</param>
    /// <param name="host">Opens files and links.</param>
    public AboutViewModel(IAboutInfoProvider about, IHostIntegration host)
    {
        _about = about ?? throw new ArgumentNullException(nameof(about));
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "About";

    /// <summary>Gets or sets the product version text.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string _versionText = string.Empty;

    /// <summary>Gets or sets the source revision text.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string _commitText = string.Empty;

    /// <summary>Gets or sets the licence text.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string _licenceText = string.Empty;

    /// <summary>Gets or sets the path of the shipped licence file.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string? _licencePath;

    /// <summary>Gets or sets the path of the shipped notices file.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string? _noticesPath;

    /// <summary>Gets or sets the path of the shipped SBOM file.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private string? _sbomPath;

    /// <summary>Gets a value indicating whether the licence file shipped with this build.</summary>
    public bool HasLicence => LicencePath is not null;

    /// <summary>Gets a value indicating whether the notices file shipped with this build.</summary>
    public bool HasNotices => NoticesPath is not null;

    /// <summary>Gets a value indicating whether the SBOM file shipped with this build.</summary>
    public bool HasSbom => SbomPath is not null;

    /// <inheritdoc />
    public override Task LoadAsync(CancellationToken cancellationToken)
    {
        var info = _about.Load();
        VersionText = $"EnJiin {info.Version}";
        CommitText = info.Commit is { } commit ? $"Built from {commit}" : "Development build";
        LicenceText = info.Licence;
        LicencePath = info.LicencePath;
        NoticesPath = info.NoticesPath;
        SbomPath = info.SbomPath;
        return Task.CompletedTask;
    }

    /// <summary>Opens the shipped licence file.</summary>
    /// <returns>A command that opens the file.</returns>
    [RelayCommand]
    private void OpenLicence()
    {
        if (LicencePath is { } path)
        {
            _host.OpenDirectory(Path.GetDirectoryName(path)!);
        }
    }

    /// <summary>Opens the shipped notices file.</summary>
    /// <returns>A command that opens the file.</returns>
    [RelayCommand]
    private void OpenNotices()
    {
        if (NoticesPath is { } path)
        {
            _host.OpenDirectory(Path.GetDirectoryName(path)!);
        }
    }

    /// <summary>Opens the shipped SBOM file.</summary>
    /// <returns>A command that opens the file.</returns>
    [RelayCommand]
    private void OpenSbom()
    {
        if (SbomPath is { } path)
        {
            _host.OpenDirectory(Path.GetDirectoryName(path)!);
        }
    }

    partial void OnLicencePathChanged(string? value)
    {
        OnPropertyChanged(nameof(HasLicence));
    }

    partial void OnNoticesPathChanged(string? value)
    {
        OnPropertyChanged(nameof(HasNotices));
    }

    partial void OnSbomPathChanged(string? value)
    {
        OnPropertyChanged(nameof(HasSbom));
    }
}

/// <summary>
/// The diagnostics page: opening the log folder and copying the redacted
/// diagnostics text - the same text the failure window shows, with
/// secrets and personal paths redacted.
/// </summary>
public sealed partial class DiagnosticsViewModel : ViewModelBase
{
    private readonly IDiagnosticsProvider _diagnostics;
    private readonly IHostIntegration _host;

    /// <summary>
    /// Initializes the diagnostics page.
    /// </summary>
    /// <param name="diagnostics">Builds the redacted text and names the logs.</param>
    /// <param name="host">Opens folders and copies text.</param>
    public DiagnosticsViewModel(IDiagnosticsProvider diagnostics, IHostIntegration host)
    {
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Diagnostics";


    /// <summary>Gets a value indicating whether the log folder is known and exists.</summary>
    public bool CanOpenLogs => _diagnostics.LogDirectory is { } directory && Directory.Exists(directory);

    /// <inheritdoc />
    public override Task LoadAsync(CancellationToken cancellationToken)
    {
        StatusMessage = string.Empty;
        OnPropertyChanged(nameof(CanOpenLogs));
        return Task.CompletedTask;
    }

    /// <summary>Opens the log folder in the system file browser.</summary>
    /// <returns>A command that opens the folder.</returns>
    [RelayCommand]
    private void OpenLogs()
    {
        if (_diagnostics.LogDirectory is { } directory && Directory.Exists(directory))
        {
            _host.OpenDirectory(directory);
            StatusMessage = string.Empty;
        }
        else
        {
            StatusMessage = "No log folder exists on this machine yet.";
        }
    }

    /// <summary>Copies the redacted diagnostics to the clipboard.</summary>
    /// <returns>A command that copies the text.</returns>
    [RelayCommand]
    private void CopyDiagnostics()
    {
        var text = _diagnostics.BuildRedactedDiagnostics();
        _host.CopyToClipboard(text);
        StatusMessage = $"{text.Split('\n').Length} lines of redacted diagnostics copied to the clipboard.";
    }
}
