using GameStudio.Application;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;

namespace GameStudio.UI.Tests;

/// <summary>
/// The fakes behind the settings tests: every port of the settings
/// sections, plus a component service fake that records the storage
/// actions.
/// </summary>
internal sealed class FakeSettingsHarness
{
    public FakeSettingsHarness(string root, AppSettings settings, FakeComponentService components)
    {
        Settings = new InMemorySettingsService(settings);
        Secrets = new InMemorySecretStore();
        Theme = new FakeThemeService();
        Components = components;
        Picker = new RecordingFolderPicker(root);
        Dialogs = new AutoConfirmingDialogs();
    }

    public InMemorySettingsService Settings { get; }

    public InMemorySecretStore Secrets { get; }

    public FakeThemeService Theme { get; }

    public FakeComponentService Components { get; }

    public RecordingFolderPicker Picker { get; }

    public AutoConfirmingDialogs Dialogs { get; }

    public DatabaseStatusSnapshot Database { get; set; } = null!;

    public AboutInfo About { get; set; } = null!;

    public string Diagnostics { get; set; } = string.Empty;

    public string? LogDirectory { get; set; }

    public UpdateAvailability? Availability { get; set; }

    public string? ClipboardText { get; private set; }

    public string? OpenedDirectory { get; private set; }

    public bool StorageLoaded { get; private set; }

    public bool UpdatesLoaded { get; private set; }

    public bool DatabaseLoaded { get; private set; }

    public bool AboutLoaded { get; private set; }

    /// <summary>
    /// Gets or sets the file operations the Relocate flow performs; the
    /// default works on the real disk, tests can inject failures.
    /// </summary>
    public IComponentFileOperations Files { get; set; } = new RealComponentFileOperations();

    /// <summary>
    /// Builds the settings page wired to this harness's fakes.
    /// </summary>
    /// <returns>The settings view model.</returns>
    public SettingsViewModel BuildPage()
    {
        var storage = new ComponentStorageViewModel(
            () => Components, Settings, Picker, Dialogs, new DelegatingFileOperations(() => Files));
        var updates = new UpdatesSettingsViewModel(Settings, new FakeUpdateSettings(this));
        var database = new DatabaseSettingsViewModel(
            Settings, Secrets, new FakeDatabaseStatus(this), new FakeHost(this));
        var about = new AboutViewModel(new FakeAbout(this), new FakeHost(this));
        var diagnostics = new DiagnosticsViewModel(new FakeDiagnostics(this), new FakeHost(this));

        return new SettingsViewModel(Settings, Theme, storage, updates, database, about, diagnostics);
    }

    internal void RecordClipboard(string text) => ClipboardText = text;

    internal void RecordOpenedDirectory(string path) => OpenedDirectory = path;

    private sealed class FakeDatabaseStatus(FakeSettingsHarness harness) : IDatabaseStatusProvider
    {
        public DatabaseStatusSnapshot GetStatus()
        {
            return harness.Database;
        }
    }

    private sealed class FakeAbout(FakeSettingsHarness harness) : IAboutInfoProvider
    {
        public AboutInfo Load()
        {
            return harness.About;
        }
    }

    private sealed class FakeDiagnostics(FakeSettingsHarness harness) : IDiagnosticsProvider
    {
        public string? LogDirectory => harness.LogDirectory;

        public string BuildRedactedDiagnostics()
        {
            return harness.Diagnostics;
        }
    }

    private sealed class FakeUpdateSettings(FakeSettingsHarness harness) : IUpdateSettingsService
    {
        public DateTimeOffset? LastCheckUtc => DateTimeOffset.UtcNow;

        public Task<UpdateAvailability> CheckNowAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(harness.Availability
                ?? UpdateAvailability.Skipped("never configured in this test"));
        }
    }

    private sealed class FakeHost(FakeSettingsHarness harness) : IHostIntegration
    {
        public void OpenDirectory(string path)
        {
            harness.RecordOpenedDirectory(path);
        }

        public void OpenLink(string url)
        {
        }

        public void CopyToClipboard(string text)
        {
            harness.RecordClipboard(text);
        }
    }
}

/// <summary>
/// A folder picker that returns a fixed folder and lets tests intercept
/// the physical copy the Relocate flow performs.
/// </summary>
internal sealed class RecordingFolderPicker : IFolderPicker
{
    private readonly string _defaultRoot;

    public RecordingFolderPicker(string defaultRoot)
    {
        _defaultRoot = defaultRoot;
    }

    /// <summary>Gets or sets the folder the picker returns next.</summary>
    public string? NextFolder { get; set; }

    /// <summary>
    /// Gets or sets the copy action; the default performs a real file
    /// copy, so tests can make the copy fail deliberately.
    /// </summary>
    public Action<string, string> CopyAction { get; set; } = DefaultCopy;

    public List<string> Titles { get; } = [];

    public Task<string?> PickFolderAsync(string title)
    {
        Titles.Add(title);
        return Task.FromResult(NextFolder is null ? null : NextFolder);
    }

    public Task<string?> PickFileAsync(string title)
    {
        Titles.Add(title);
        return Task.FromResult<string?>(null);
    }

    private static void DefaultCopy(string source, string destination)
    {
        CopyTree(source, destination);
    }

    internal static void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyTree(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
    }
}

/// <summary>
/// A dialog service that confirms every question, so the settings tests
/// drive the flows without a window.
/// </summary>
internal sealed class AutoConfirmingDialogs : IDialogService
{
    public List<string> Messages { get; } = [];

    void IDialogService.SetOwnerResolver(Func<Avalonia.Controls.Window> ownerResolver)
    {
    }

    Task<bool> IDialogService.ConfirmAsync(string title, string message)
    {
        Messages.Add(message);
        return Task.FromResult(true);
    }

    Task IDialogService.ShowMessageAsync(string title, string message)
    {
        return Task.CompletedTask;
    }

    Task<bool> IDialogService.ShowDialogAsync<TDialogWindow, TDialogViewModel>(TDialogViewModel viewModel)
    {
        return Task.FromResult(true);
    }
}

/// <summary>
/// The plain file operations over the real disk, for the settings
/// tests; the production page uses the same implementation shape.
/// </summary>
internal sealed class RealComponentFileOperations : IComponentFileOperations
{
    public bool DirectoryExists(string path)
    {
        return Directory.Exists(path);
    }

    public long? DirectorySize(string path)
    {
        if (!Directory.Exists(path))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyTree(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
    }

    public (int Files, long Bytes) CountTree(string path)
    {
        var files = 0;
        long bytes = 0;
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            files++;
            bytes += new FileInfo(file).Length;
        }

        return (files, bytes);
    }

    public void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}

/// <summary>
/// A file port that forwards to whatever the harness currently holds,
/// so tests can swap the implementation after the page is built.
/// </summary>
internal sealed class DelegatingFileOperations(Func<IComponentFileOperations> resolve) : IComponentFileOperations
{
    public bool DirectoryExists(string path) => resolve().DirectoryExists(path);

    public long? DirectorySize(string path) => resolve().DirectorySize(path);

    public void CopyTree(string source, string destination) => resolve().CopyTree(source, destination);

    public (int Files, long Bytes) CountTree(string path) => resolve().CountTree(path);

    public void DeleteDirectory(string path) => resolve().DeleteDirectory(path);
}
