using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// One row of the components step. Every requirement always shows, in
/// this order: what was found (with a one-click "Use this" for each
/// installation), a way to point at a location yourself, a download
/// offer with the exact size and the folder it lands in, the offline
/// bundle import, and - advanced - a download from a specific address
/// with its SHA-256. No row ever dead-ends: whatever the state, at
/// least one option is available.
/// </summary>
public sealed partial class ComponentPlanRow : ObservableObject
{
    private readonly string _defaultDownloadFolder;

    /// <summary>Initializes the row with its plan.</summary>
    /// <param name="plan">The component plan this row shows.</param>
    /// <param name="defaultDownloadFolder">The folder downloads go into unless the user chooses another.</param>
    public ComponentPlanRow(ComponentPlan plan, string defaultDownloadFolder)
    {
        Plan = plan;
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultDownloadFolder);
        _defaultDownloadFolder = defaultDownloadFolder;
        _downloadFolder = defaultDownloadFolder;
    }

    /// <summary>Gets the plan this row shows.</summary>
    public ComponentPlan Plan { get; }

    /// <summary>Gets the component identifier.</summary>
    public string Id => Plan.Id;

    /// <summary>Gets the state badge text ("Found existing", "Will download", ...).</summary>
    public string StateText => Plan.State switch
    {
        ComponentPlanState.FoundExisting => "Found existing",
        ComponentPlanState.WillDownload => "Will download",
        ComponentPlanState.NotNeeded => "Not needed",
        _ => "Not available",
    };

    /// <summary>Gets the download size text, when a download is offered.</summary>
    public string SizeText => Plan.DownloadSizeBytes is { } bytes ? FormatSize(bytes) : string.Empty;

    /// <summary>Gets the plain-language explanation of the plan.</summary>
    public string Message => Plan.Message;

    /// <summary>Gets whether this row offers a download the user can consent to.</summary>
    public bool CanDownload => Plan.State == ComponentPlanState.WillDownload;

    /// <summary>Gets whether the row still needs a choice: download, existing installation or import.</summary>
    public bool RequiresChoice => Plan.State is ComponentPlanState.WillDownload or ComponentPlanState.NotAvailable;

    /// <summary>Gets the consent checkbox label, with the exact download size.</summary>
    public string DownloadLabel => CanDownload
        ? $"Download a managed copy ({SizeText})"
        : "Download a managed copy";

    /// <summary>
    /// Gets the automation name of the consent checkbox, carrying the
    /// dynamic offer so the packaged-GUI smoke test can assert the size
    /// from outside the process.
    /// </summary>
    public string DownloadAutomationName =>
        $"Download {Id} consent checkbox, {(CanDownload ? $"{SizeText} into the chosen folder" : "unavailable")}";

    /// <summary>
    /// Gets the locations the machine scan looked at, for the
    /// "Where I looked" list. Empty when the component was not scanned
    /// (found in the managed store, or not needed).
    /// </summary>
    public IReadOnlyList<ComponentScanProbe> Probes => Plan.Scan?.Probes ?? [];

    /// <summary>Gets whether there is a scan report to show.</summary>
    public bool HasScan => Plan.Scan is not null;

    /// <summary>
    /// Gets the header of the "Where I looked" expander: how many
    /// locations were searched, so the list is discoverable without
    /// opening it.
    /// </summary>
    public string ScanHeader => $"Where I looked ({Probes.Count} locations)";

    /// <summary>Gets every installation the scan found, with its fit.</summary>
    public IReadOnlyList<ComponentScanInstallation> FoundInstallations => Plan.Scan?.Installations ?? [];

    /// <summary>Gets one sentence about what the scan found.</summary>
    public string ScanSummary => Plan.Scan?.Summary ?? string.Empty;

    /// <summary>Gets or sets a value indicating whether the "Where I looked" list is expanded.</summary>
    [ObservableProperty]
    private bool _isScanExpanded;

    /// <summary>Gets or sets a value indicating whether the user consented to the download.</summary>
    [ObservableProperty]
    private bool _downloadConsented;

    /// <summary>
    /// Gets or sets the user-chosen directory of an existing installation,
    /// replacing a download. Validated live while it is typed.
    /// </summary>
    [ObservableProperty]
    private string? _userDirectory;

    /// <summary>Gets or sets the live verdict of the user-chosen directory ("Found 17.5.0 at ...", "Not usable: ...").</summary>
    [ObservableProperty]
    private string? _userDirectoryVerdict;

    /// <summary>
    /// Gets or sets a value indicating whether the typed directory
    /// holds a usable installation; set by the step together with the
    /// verdict, so the choice summary and validation agree.
    /// </summary>
    [ObservableProperty]
    private bool _userDirectoryUsable;

    /// <summary>Gets whether a typed directory was already probed and found usable.</summary>
    public bool UserDirectoryVerified => !string.IsNullOrWhiteSpace(UserDirectory) && UserDirectoryUsable;

    /// <summary>Gets or sets a value indicating whether the inline offline-import form is open.</summary>
    [ObservableProperty]
    private bool _isImporting;

    /// <summary>Gets or sets the offline bundle path of the import form.</summary>
    [ObservableProperty]
    private string _importPath = string.Empty;

    /// <summary>Gets or sets the component version of the import form.</summary>
    [ObservableProperty]
    private string _importVersion = string.Empty;

    /// <summary>Gets or sets the entry point inside the imported directory of the import form.</summary>
    [ObservableProperty]
    private string _importEntryPoint = string.Empty;

    /// <summary>Gets or sets the folder a download goes into; the default is the components folder.</summary>
    [ObservableProperty]
    private string _downloadFolder;

    /// <summary>
    /// Gets a value indicating whether the download folder differs from
    /// the default (the components folder the storage step chose).
    /// </summary>
    public bool DownloadFolderChanged =>
        !string.Equals(DownloadFolder?.Trim(), _defaultDownloadFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the note about the download folder: what was looked for and
    /// the free space, updated by the step.
    /// </summary>
    [ObservableProperty]
    private string? _downloadFolderNote;

    /// <summary>Gets or sets a value indicating whether the advanced import-from-address form is open.</summary>
    [ObservableProperty]
    private bool _isAdvancedOpen;

    /// <summary>Gets or sets the download address of the advanced form.</summary>
    [ObservableProperty]
    private string _advancedUrl = string.Empty;

    /// <summary>Gets or sets the expected SHA-256 of the advanced form.</summary>
    [ObservableProperty]
    private string _advancedSha256 = string.Empty;

    /// <summary>
    /// Gets or sets the component version of the advanced form; the
    /// plan's offered version is the default, because that is the
    /// version the download list would have installed.
    /// </summary>
    [ObservableProperty]
    private string _advancedVersion = string.Empty;

    /// <summary>Gets or sets the entry point inside the imported component of the advanced form.</summary>
    [ObservableProperty]
    private string _advancedEntryPoint = string.Empty;

    /// <summary>Gets the warning shown beside the advanced form.</summary>
    public string AdvancedWarning =>
        "Only use this when you were given an address and its SHA-256 by someone you trust. " +
        "The bytes are verified against that hash before anything is extracted.";

    /// <summary>
    /// Gets the human-readable choice summary shown under the row.
    /// </summary>
    public string ChoiceSummary
    {
        get
        {
            if (Plan.State == ComponentPlanState.FoundExisting)
            {
                return $"Using the installation found at {Plan.Path}.";
            }

            if (Plan.State == ComponentPlanState.NotNeeded)
            {
                return Plan.Message;
            }

            if (!string.IsNullOrWhiteSpace(UserDirectory))
            {
                return $"Will use the existing installation at {UserDirectory.Trim()}.";
            }

            if (DownloadConsented)
            {
                return $"Will download {Plan.Version} into {DownloadFolder} ({SizeText}).";
            }

            return Plan.State == ComponentPlanState.WillDownload
                ? "No choice yet: tick Download, pick a found installation, or point at a folder."
                : "No choice yet: pick a found installation, point at a folder, or import a file.";
        }
    }

    /// <summary>Gets whether the row is satisfied and provisioning may run.</summary>
    public bool IsSatisfied =>
        Plan.State is ComponentPlanState.FoundExisting or ComponentPlanState.NotNeeded
        || (!string.IsNullOrWhiteSpace(UserDirectory) || DownloadConsented);

    /// <summary>
    /// Applies a found installation as this row's choice (the
    /// "Use this" button): the installation's bin directory becomes the
    /// user-chosen directory and the verdict is the fit the scan
    /// already established.
    /// </summary>
    /// <param name="installation">The installation the user picked.</param>
    public void ApplyFound(ComponentScanInstallation installation)
    {
        ArgumentNullException.ThrowIfNull(installation);
        UserDirectory = System.IO.Path.GetDirectoryName(installation.ExecutablePath);
        UserDirectoryVerdict = $"Found {installation.Version} at {installation.ExecutablePath} (from the machine scan).";
        UserDirectoryUsable = installation.Fit == ComponentScanFit.Usable;
        DownloadConsented = false;
    }

    /// <summary>The "Use this" button of one found installation.</summary>
    /// <param name="installation">The installation to use.</param>
    [RelayCommand]
    private void UseFound(ComponentScanInstallation? installation)
    {
        if (installation is not null)
        {
            ApplyFound(installation);
        }
    }

    /// <summary>Resets the user's choice back to the plan default.</summary>
    public void ResetChoice()
    {
        DownloadConsented = false;
        UserDirectory = null;
        UserDirectoryVerdict = null;
        UserDirectoryUsable = false;
        IsImporting = false;
        ImportPath = string.Empty;
        ImportVersion = string.Empty;
        ImportEntryPoint = string.Empty;
        IsAdvancedOpen = false;
        AdvancedUrl = string.Empty;
        AdvancedSha256 = string.Empty;
        AdvancedVersion = string.Empty;
        AdvancedEntryPoint = string.Empty;
        DownloadFolder = _defaultDownloadFolder;
        DownloadFolderNote = null;
    }

    partial void OnDownloadConsentedChanged(bool value) => OnPropertyChanged(nameof(ChoiceSummary));

    partial void OnUserDirectoryChanged(string? value) => OnPropertyChanged(nameof(ChoiceSummary));

    partial void OnDownloadFolderChanged(string value) => OnPropertyChanged(nameof(ChoiceSummary));

    private static string FormatSize(long bytes)
    {
        return bytes >= 1_000_000
            ? $"{bytes / 1_000_000.0:0.#} MB"
            : $"{bytes / 1000.0:0.#} KB";
    }
}
