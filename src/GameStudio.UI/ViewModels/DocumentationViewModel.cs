using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GameStudio.Application;
using GameStudio.UI.Services;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// The documentation page: the file tree of the generated workspace of the
/// selected project with a read-only content preview.
/// </summary>
public sealed partial class DocumentationViewModel : ProjectAwareViewModelBase
{
    private readonly IDocumentationService _documentationService;

    /// <summary>Initializes a new instance of the <see cref="DocumentationViewModel"/> class.</summary>
    /// <param name="activeProjectService">The active project service.</param>
    /// <param name="projectManagementService">The project management service.</param>
    /// <param name="documentationService">The documentation service.</param>
    public DocumentationViewModel(
        IActiveProjectService activeProjectService,
        IProjectManagementService projectManagementService,
        IDocumentationService documentationService)
        : base(activeProjectService, projectManagementService)
    {
        _documentationService = documentationService;
    }

    /// <summary>Gets the page header.</summary>
    public override string Title => "Documentation";

    /// <summary>Gets the root nodes of the documentation file tree.</summary>
    public ObservableCollection<DocumentationNode> Tree { get; } = [];

    /// <summary>Gets or sets the selected tree node.</summary>
    [ObservableProperty]
    private DocumentationNode? _selectedNode;

    /// <summary>Gets or sets the preview content of the selected file.</summary>
    [ObservableProperty]
    private string _content = string.Empty;

    /// <summary>Gets or sets the header of the preview: relative path and generation time.</summary>
    [ObservableProperty]
    private string _fileHeader = string.Empty;

    /// <summary>Gets or sets the number of registered documentation files.</summary>
    [ObservableProperty]
    private int _fileCount;

    /// <inheritdoc />
    protected override async Task LoadProjectDataAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            Tree.Clear();
            Content = string.Empty;
            FileHeader = string.Empty;
            SelectedNode = null;
            FileCount = 0;

            if (SelectedProject is not null)
            {
                var files = await _documentationService.ListFilesAsync(SelectedProject.Id, cancellationToken);
                FileCount = files.Count;
                foreach (var node in DocumentationTreeBuilder.Build(files))
                {
                    Tree.Add(node);
                }
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc />
    protected override void ClearProjectData()
    {
        Tree.Clear();
        Content = string.Empty;
        FileHeader = string.Empty;
        SelectedNode = null;
        FileCount = 0;
    }

    /// <summary>Regenerates the project structure files, then reloads the tree.</summary>
    /// <returns>A command that regenerates the documentation.</returns>
    [RelayCommand]
    private async Task RegenerateAsync()
    {
        if (SelectedProject is null)
        {
            StatusMessage = "Select a project before regenerating the documentation.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _documentationService.RegenerateProjectStructureAsync(SelectedProject.Id, CancellationToken.None);
            if (result.IsSuccess)
            {
                StatusMessage = $"Regenerated {result.Value.Count} documentation files.";
                await LoadProjectDataAsync(CancellationToken.None);
            }
            else
            {
                Fail(result);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSelectedNodeChanged(DocumentationNode? value)
    {
        if (value?.Entry is { } entry && SelectedProject is not null)
        {
            FileHeader = $"{entry.RelativePath} · generated {entry.GeneratedUtc.ToLocalTime():yyyy-MM-dd HH:mm}";
            Content = string.Empty;
            ViewModelTasks.RunAndSurface(this, () => LoadFileContentAsync(CancellationToken.None));
        }
        else
        {
            FileHeader = string.Empty;
            Content = string.Empty;
        }
    }

    private async Task LoadFileContentAsync(CancellationToken cancellationToken)
    {
        if (SelectedNode?.Entry is not { } entry || SelectedProject is null)
        {
            return;
        }

        var result = await _documentationService.ReadFileAsync(SelectedProject.Id, entry.RelativePath, cancellationToken);
        if (result.IsSuccess)
        {
            Content = result.Value;
        }
        else
        {
            Content = string.Empty;
            Fail(result);
        }
    }
}
