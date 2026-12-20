using CommunityToolkit.Mvvm.ComponentModel;
using GameStudio.Application;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One node of the documentation file tree. Folders have no
/// <see cref="Entry"/> and no <see cref="RelativePath"/>; files carry the
/// registry entry they were built from.
/// </summary>
public sealed partial class DocumentationNode : ObservableObject
{
    internal DocumentationNode(string name, string? relativePath, bool isFolder, IReadOnlyList<DocumentationNode> children, DocumentationEntryDto? entry, bool isExpanded)
    {
        Name = name;
        RelativePath = relativePath;
        IsFolder = isFolder;
        Children = children;
        Entry = entry;
        _isExpanded = isExpanded;
    }

    /// <summary>Gets the display name of the node: folder name or file name.</summary>
    public string Name { get; }

    /// <summary>Gets the workspace-relative path of the file, or null for a folder.</summary>
    public string? RelativePath { get; }

    /// <summary>Gets a value indicating whether this node is a folder.</summary>
    public bool IsFolder { get; }

    /// <summary>Gets the child nodes, ordered folders first then files, both alphabetically.</summary>
    public IReadOnlyList<DocumentationNode> Children { get; }

    /// <summary>Gets the registry entry of the file, or null for a folder.</summary>
    public DocumentationEntryDto? Entry { get; }

    /// <summary>Gets or sets a value indicating whether the folder is expanded in the tree.</summary>
    [ObservableProperty]
    private bool _isExpanded;
}
