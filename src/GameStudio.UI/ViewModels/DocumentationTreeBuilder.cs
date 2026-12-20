using GameStudio.Application;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// Builds the documentation file tree from registry entries. Paths are split
/// on forward slashes; every level lists folders first (alphabetically), then
/// files (alphabetically). Root-level folders start expanded.
/// </summary>
public static class DocumentationTreeBuilder
{
    /// <summary>Builds the tree of the specified documentation entries.</summary>
    /// <param name="entries">The registered documentation files.</param>
    /// <returns>The root-level nodes of the tree.</returns>
    public static IReadOnlyList<DocumentationNode> Build(IReadOnlyList<DocumentationEntryDto> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var root = new Segment();
        foreach (var entry in entries)
        {
            var segments = entry.RelativePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (segments.Length == 0)
            {
                continue;
            }

            var level = root;
            for (var i = 0; i < segments.Length; i++)
            {
                if (!level.Children.TryGetValue(segments[i], out var segment))
                {
                    segment = new Segment();
                    level.Children[segments[i]] = segment;
                }

                if (i == segments.Length - 1)
                {
                    segment.Entry = entry;
                }
                else
                {
                    level = segment;
                }
            }
        }

        return Materialize(root, isRoot: true);
    }

    private static IReadOnlyList<DocumentationNode> Materialize(Segment level, bool isRoot)
    {
        var nodes = new List<DocumentationNode>();

        foreach (var pair in level.Children.Where(p => p.Value.Children.Count > 0).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var children = Materialize(pair.Value, isRoot: false);
            var relativePath = pair.Value.Entry?.RelativePath;
            nodes.Add(new DocumentationNode(pair.Key, relativePath, isFolder: true, children, pair.Value.Entry, isExpanded: isRoot));
        }

        foreach (var pair in level.Children.Where(p => p.Value.Children.Count == 0 && p.Value.Entry is not null).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            nodes.Add(new DocumentationNode(pair.Key, pair.Value.Entry!.RelativePath, isFolder: false, [], pair.Value.Entry, isExpanded: false));
        }

        return nodes;
    }

    private sealed class Segment
    {
        public Dictionary<string, Segment> Children { get; } = new(StringComparer.Ordinal);

        public DocumentationEntryDto? Entry { get; set; }
    }
}
