using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The regression guard for the startup crash (ADR 0018): a hand-written
/// <c>InitializeComponent</c> in an .axaml.cs file silently shadows the
/// XAML compiler's generated one - the named-control fields stay null
/// and the first window dies on access. The crash shipped as a nightly
/// because nothing failed a construct-the-window test; this guard makes
/// the pattern impossible to reintroduce, in every project that hosts
/// XAML, regardless of whether a window joins the headless proof.
/// </summary>
public sealed class XamlCodegenGuardTests
{
    [Fact]
    public void No_source_file_declares_InitializeComponent_by_hand()
    {
        // XAML code-behind lives under src/; the test suite itself may
        // name the pattern it guards against.
        var offenders = Directory.EnumerateFiles(
                Path.Combine(RepoRoot(), "src"),
                "*.cs",
                SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                Path.Combine("obj"),
                StringComparison.OrdinalIgnoreCase)
                && !path.Contains(
                    Path.Combine("bin"),
                    StringComparison.OrdinalIgnoreCase))
            .Where(path => ContainsHandWrittenInitializeComponent(path))
            .Select(Path.GetFullPath)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These files declare InitializeComponent by hand; the XAML"
            + " compiler generates it, a hand-written one shadows it and"
            + " the named-control fields stay null (the startup crash of"
            + " ADR 0018). Remove the hand-written method:"
            + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    private static bool ContainsHandWrittenInitializeComponent(string path)
    {
        using var reader = File.OpenText(path);
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("//", StringComparison.Ordinal)
                || trimmed.StartsWith("*", StringComparison.Ordinal))
            {
                continue;
            }

            if (trimmed.Contains("void InitializeComponent", StringComparison.Ordinal)
                && trimmed.Contains("(", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "EnJiin.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
}
