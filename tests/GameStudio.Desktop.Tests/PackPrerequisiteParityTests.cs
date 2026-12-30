using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The guard against prerequisite drift between the release channels
/// (ADR 0019): the shipped nightly once lacked the Visual C++
/// Redistributable the release channel bundled, so the same product
/// started on one channel and failed on the other. The rule this test
/// enforces: no workflow or script names a framework list, and every
/// framework-dependent pack call passes the same -Prerequisites switch
/// whose list lives exactly once, in the shared pack script.
/// </summary>
public sealed class PackPrerequisiteParityTests
{
    [Fact]
    public void No_repository_script_still_calls_the_old_pack_interface()
    {
        // The proof scripts (the e2e update proof) pack with the same
        // pack script the channels use, so the guard must cover them:
        // the first version of this rule only scanned the workflows,
        // and the e2e kept the removed -Framework parameter until its
        // next dispatch failed - found when the packaged-GUI smoke
        // was wired into the e2e workflow.
        var repository = FindRepositoryRoot();
        var scripts = Path.Combine(repository, "scripts");
        var scanned = 0;

        foreach (var file in Directory.EnumerateFiles(scripts, "*.*", SearchOption.AllDirectories))
        {
            var extension = Path.GetExtension(file);
            if (extension is not (".ps1" or ".sh" or ".py" or ".md"))
            {
                continue;
            }

            scanned++;
            Assert.DoesNotContain(
                "-Framework",
                File.ReadAllText(file),
                StringComparison.Ordinal);
        }

        Assert.True(scanned >= 20, $"the scan must cover the scripts, found {scanned}");
    }

    [Fact]
    public void The_pack_script_defines_the_prerequisite_list_exactly_once()
    {
        var script = ReadRepositoryFile(Path.Combine("scripts", "release", "pack-windows.ps1"));

        Assert.Contains(
            "$PrerequisiteFrameworks = \"net10.0-x64-runtime,vcredist143-x64\"",
            script,
            StringComparison.Ordinal);
        Assert.DoesNotContain("-Framework", script, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".github/workflows/nightly.yml")]
    [InlineData(".github/workflows/release.yml")]
    [InlineData(".github/workflows/ci.yml")]
    public void No_workflow_names_a_framework_list(string workflowPath)
    {
        var workflow = ReadRepositoryFile(workflowPath);

        Assert.False(
            workflow.Contains("-Framework", StringComparison.Ordinal),
            $" {workflow} still names a -Framework list; the canonical prerequisite list lives in scripts/release/pack-windows.ps1 (ADR 0019).");
    }

    [Theory]
    [InlineData(".github/workflows/nightly.yml")]
    [InlineData(".github/workflows/release.yml")]
    public void Every_framework_dependent_pack_call_uses_the_prerequisites_switch(string workflowPath)
    {
        var workflow = ReadRepositoryFile(workflowPath);

        // Every pack-windows.ps1 invocation in the workflow must pass
        // -Prerequisites exactly when it packs the framework-dependent
        // build (publish/win-x64, the non -sc/-arm64 pack directory).
        var invocations = SplitIntoPackInvocations(workflow).ToList();
        Assert.NotEmpty(invocations);

        foreach (var invocation in invocations)
        {
            var isFrameworkDependent = invocation
                .Split('\n')
                .Select(line => line.Trim())
                .Any(line => line.StartsWith("-PackDir ", StringComparison.Ordinal)
                    && line.EndsWith("publish/win-x64", StringComparison.Ordinal));
            var passesPrerequisites = invocation.Contains(
                "-Prerequisites",
                StringComparison.Ordinal);

            Assert.True(
                isFrameworkDependent == passesPrerequisites,
                "A pack-windows.ps1 call in " + workflowPath
                + " mixes the variant and the prerequisite switch:"
                + Environment.NewLine + invocation
                + Environment.NewLine + "Framework-dependent (publish/win-x64): -Prerequisites. Self-contained (win-x64-sc, win-arm64): no switch. (ADR 0019, ADR 0008)");
        }
    }

    [Fact]
    public void The_ci_smoke_job_packs_like_the_channels_it_proves()
    {
        var workflow = ReadRepositoryFile(Path.Combine(".github", "workflows", "ci.yml"));

        // The packaged-GUI smoke job must exercise the same
        // framework-dependent shape the nightly channel ships, so the
        // proof cannot silently diverge from the product.
        foreach (var invocation in SplitIntoPackInvocations(workflow))
        {
            if (invocation.Contains("-Channel \"win-smoke\"", StringComparison.Ordinal))
            {
                Assert.Contains("-Prerequisites", invocation, StringComparison.Ordinal);
                Assert.Contains("-PackDir publish/win-x64", invocation, StringComparison.Ordinal);
                return;
            }
        }

        Assert.Fail("The ci.yml packaged-GUI smoke job has no win-smoke pack call.");
    }

    private static IEnumerable<string> SplitIntoPackInvocations(string workflow)
    {
        // Workflow steps fold their run commands; a pack invocation runs
        // from the "pack-windows.ps1" line through the following
        // parameter lines (-PackDir, -Channel, ...). A leading dash
        // followed by a letter marks a parameter; a leading dash and a
        // space marks a YAML list item instead.
        var lines = workflow.Replace("\r\n", "\n").Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (!lines[index].Contains("pack-windows.ps1", StringComparison.Ordinal))
            {
                continue;
            }

            var block = new List<string> { lines[index] };
            var scan = index + 1;
            while (scan < lines.Length && IsParameterLine(lines[scan]) && block.Count <= 12)
            {
                block.Add(lines[scan]);
                scan++;
            }

            yield return string.Join("\n", block);
            index = scan;
        }
    }

    private static bool IsParameterLine(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.Length > 1
            && trimmed[0] == '-'
            && char.IsLetter(trimmed[1]);
    }

    private static string FindRepositoryRoot()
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

    private static string ReadRepositoryFile(string relativePath)
    {
        var path = Path.Combine(FindRepositoryRoot(), relativePath);
        Assert.True(File.Exists(path), $"The expected repository file is missing: {relativePath}");
        return File.ReadAllText(path);
    }
}
