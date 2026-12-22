using GameStudio.Components.Resolution;
using Xunit;

namespace GameStudio.Components.Tests;

/// <summary>
/// The path-candidate expander: environment variables in their three
/// spellings, version-folder wildcards, registry candidates, and the
/// silent drop of candidates whose variables are unset.
/// </summary>
public class PathCandidateExpanderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-expander-tests", Guid.NewGuid().ToString("N"));

    private string MakeDirectory(params string[] segments)
    {
        var path = Path.Combine(new[] { _root }.Concat(segments).ToArray());
        Directory.CreateDirectory(path);
        return path;
    }

    [Theory]
    [InlineData("%ENJIIN_TEST_PG%")]
    [InlineData("${ENJIIN_TEST_PG}")]
    [InlineData("$ENJIIN_TEST_PG")]
    public void Environment_variables_expand_in_all_three_spellings(string spelling)
    {
        var target = MakeDirectory("target");
        var original = Environment.GetEnvironmentVariable("ENJIIN_TEST_PG");
        Environment.SetEnvironmentVariable("ENJIIN_TEST_PG", target);
        try
        {
            var expander = new PathCandidateExpander();
            var expanded = expander.Expand(spelling);
            Assert.Contains(target, expanded);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ENJIIN_TEST_PG", original);
        }
    }

    [Fact]
    public void An_unset_variable_drops_the_candidate_silently()
    {
        var expander = new PathCandidateExpander();
        var expanded = expander.Expand("%ENJIIN_DEFINITELY_UNSET_8271%");
        Assert.Empty(expanded);
    }

    [Fact]
    public void Wildcards_match_existing_directories_only()
    {
        var matched = MakeDirectory("postgres", "17", "bin");
        var pattern = Path.Combine(_root, "postgres", "*", "bin");

        var expanded = new PathCandidateExpander().Expand(pattern);

        Assert.Equal([matched], expanded);
    }

    [Fact]
    public void A_wildcard_without_matches_expands_to_nothing()
    {
        MakeDirectory("postgres");
        var pattern = Path.Combine(_root, "postgres", "*", "bin");

        var expanded = new PathCandidateExpander().Expand(pattern);

        Assert.Empty(expanded);
    }

    [Fact]
    public void A_plain_existing_directory_expands_to_itself()
    {
        var target = MakeDirectory("plain");

        var expanded = new PathCandidateExpander().Expand(target);

        Assert.Equal([target], expanded);
    }

    [Fact]
    public void Registry_candidates_ask_the_injected_lookup()
    {
        var installRoot = MakeDirectory("from-registry");
        var lookup = new FakeRegistryLookup(new RegistryInstallation(installRoot, "17.4", "HKLM\\SOFTWARE\\PostgreSQL\\Installations\\postgresql-x64-17"));

        var expanded = new PathCandidateExpander(lookup).Expand("registry:postgresql");

        Assert.Equal([installRoot], expanded);
    }

    [Fact]
    public void Registry_candidates_without_a_lookup_expand_to_nothing()
    {
        var expanded = new PathCandidateExpander().Expand("registry:postgresql");
        Assert.Empty(expanded);
    }

    [Fact]
    public void Home_relative_paths_expand_from_the_user_profile()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home) || !Directory.Exists(home))
        {
            // CI runners always have a home directory; this guard is for
            // pathological environments only.
            return;
        }

        var expanded = new PathCandidateExpander().Expand("~/");

        Assert.Contains(home, expanded);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Temp leftovers are acceptable in a test run.
        }
    }
}
