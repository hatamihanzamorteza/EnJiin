using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the documentation tree builder: folder grouping and the ordering
/// of nodes.
/// </summary>
public sealed class DocumentationTreeBuilderTests
{
    [Fact]
    public void Build_GroupsEntriesIntoFolders()
    {
        Guid projectId = Guid.NewGuid();
        DocumentationEntryDto[] entries =
        [
            TestDtos.MakeDocumentationEntry(projectId, "README.md", DocumentationArea.Project),
            TestDtos.MakeDocumentationEntry(projectId, "project.json", DocumentationArea.Project),
            TestDtos.MakeDocumentationEntry(projectId, "ProjectDocumentation/game/architecture.md"),
            TestDtos.MakeDocumentationEntry(projectId, "ProjectDocumentation/game/gameplay_rules.md"),
            TestDtos.MakeDocumentationEntry(projectId, "ProjectDocumentation/characters/aria/identity.md", DocumentationArea.Characters),
        ];

        IReadOnlyList<DocumentationNode> nodes = DocumentationTreeBuilder.Build(entries);

        // Root level: the single folder first, then the files alphabetically.
        DocumentationNode documentation = Assert.Single(nodes, node => node.IsFolder);
        Assert.Equal("ProjectDocumentation", documentation.Name);
        Assert.Null(documentation.Entry);
        Assert.True(documentation.IsExpanded);

        Assert.Equal(
            new[] { "README.md", "project.json" },
            nodes.Where(node => !node.IsFolder).Select(node => node.Name).ToArray());

        // Folders below ProjectDocumentation, alphabetically.
        Assert.Equal(
            new[] { "characters", "game" },
            documentation.Children.Select(node => node.Name).ToArray());
        Assert.All(documentation.Children, node => Assert.True(node.IsFolder));

        // Files inside the game folder.
        DocumentationNode game = documentation.Children.Single(node => node.Name == "game");
        Assert.Equal(
            new[] { "architecture.md", "gameplay_rules.md" },
            game.Children.Select(node => node.Name).ToArray());
        Assert.All(game.Children, node => Assert.False(node.IsFolder));

        DocumentationNode architecture = game.Children[0];
        Assert.Equal("ProjectDocumentation/game/architecture.md", architecture.RelativePath);
        Assert.NotNull(architecture.Entry);
        Assert.Equal("ProjectDocumentation/game/architecture.md", architecture.Entry.RelativePath);

        // Nested character folder with its file.
        DocumentationNode characters = documentation.Children.Single(node => node.Name == "characters");
        DocumentationNode aria = Assert.Single(characters.Children);
        Assert.Equal("aria", aria.Name);
        Assert.True(aria.IsFolder);
        DocumentationNode identity = Assert.Single(aria.Children);
        Assert.Equal("identity.md", identity.Name);
        Assert.False(identity.IsFolder);
        Assert.NotNull(identity.Entry);
    }

    [Fact]
    public void Build_SortsFilesWithinFolders()
    {
        Guid projectId = Guid.NewGuid();
        DocumentationEntryDto[] entries =
        [
            TestDtos.MakeDocumentationEntry(projectId, "docs/zulu.md"),
            TestDtos.MakeDocumentationEntry(projectId, "docs/mid.md"),
            TestDtos.MakeDocumentationEntry(projectId, "readme.md"),
            TestDtos.MakeDocumentationEntry(projectId, "docs/alpha.md"),
            TestDtos.MakeDocumentationEntry(projectId, "docs/sub/nested.md"),
        ];

        IReadOnlyList<DocumentationNode> nodes = DocumentationTreeBuilder.Build(entries);

        // Folders before files at the root level, both ordered alphabetically.
        Assert.Equal(
            new[] { "docs", "readme.md" },
            nodes.Select(node => node.Name).ToArray());

        DocumentationNode docs = nodes[0];
        Assert.True(docs.IsFolder);

        // Inside a folder: the nested folder first, then the files sorted.
        Assert.Equal(
            new[] { "sub", "alpha.md", "mid.md", "zulu.md" },
            docs.Children.Select(node => node.Name).ToArray());
        Assert.True(docs.Children[0].IsFolder);
        Assert.All(docs.Children.Skip(1), node => Assert.False(node.IsFolder));
    }
}
