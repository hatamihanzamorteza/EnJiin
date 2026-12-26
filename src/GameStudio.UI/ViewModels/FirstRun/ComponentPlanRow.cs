using CommunityToolkit.Mvvm.ComponentModel;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels.FirstRun;

/// <summary>
/// One row of the components step: the plan of what this component
/// needs, the consent checkbox for a download, the user-chosen
/// existing installation and the inline offline-import form.
/// </summary>
public sealed partial class ComponentPlanRow : ObservableObject
{
    /// <summary>Initializes the row with its plan.</summary>
    /// <param name="plan">The component plan this row shows.</param>
    public ComponentPlanRow(ComponentPlan plan)
    {
        Plan = plan;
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

    /// <summary>Gets or sets a value indicating whether the user consented to the download.</summary>
    [ObservableProperty]
    private bool _downloadConsented;

    /// <summary>Gets or sets the user-chosen directory of an existing installation, replacing a download.</summary>
    [ObservableProperty]
    private string? _userDirectory;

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
                return $"Using the existing installation at {UserDirectory}.";
            }

            if (DownloadConsented)
            {
                return $"Will download {Plan.Version} into the managed components store ({SizeText}).";
            }

            return Plan.State == ComponentPlanState.WillDownload
                ? "No choice yet: tick Download, or point at an existing installation."
                : "No choice yet: point at an existing installation, or import a bundle.";
        }
    }

    /// <summary>Gets whether the row is satisfied and provisioning may run.</summary>
    public bool IsSatisfied =>
        Plan.State is ComponentPlanState.FoundExisting or ComponentPlanState.NotNeeded
        || (!string.IsNullOrWhiteSpace(UserDirectory) || DownloadConsented);

    /// <summary>Resets the user's choice back to the plan default.</summary>
    public void ResetChoice()
    {
        DownloadConsented = false;
        UserDirectory = null;
        IsImporting = false;
        ImportPath = string.Empty;
        ImportVersion = string.Empty;
        ImportEntryPoint = string.Empty;
    }

    partial void OnDownloadConsentedChanged(bool value) => OnPropertyChanged(nameof(ChoiceSummary));

    partial void OnUserDirectoryChanged(string? value) => OnPropertyChanged(nameof(ChoiceSummary));

    private static string FormatSize(long bytes)
    {
        return bytes >= 1_000_000
            ? $"{bytes / 1_000_000.0:0.#} MB"
            : $"{bytes / 1000.0:0.#} KB";
    }
}
