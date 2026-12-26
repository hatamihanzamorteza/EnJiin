using GameStudio.Components.Model;
using Xunit;

namespace GameStudio.Components.Tests;

public class ComponentVersionTests
{
    [Theory]
    [InlineData("17.5.1", 17, 5, 1, null)]
    [InlineData("18.0.0-rc.1", 18, 0, 0, "rc.1")]
    [InlineData("0.0.1", 0, 0, 1, null)]
    [InlineData("1.2.3-beta.2+build.5", 1, 2, 3, "beta.2")]
    public void Parse_accepts_wellformed_versions(
        string text, int major, int minor, int patch, string? prerelease)
    {
        var version = ComponentVersion.Parse(text);

        Assert.Equal(major, version.Major);
        Assert.Equal(minor, version.Minor);
        Assert.Equal(patch, version.Patch);
        Assert.Equal(prerelease, version.Prerelease);
    }

    [Theory]
    [InlineData("17.5")]
    [InlineData("17.5.1.2")]
    [InlineData("17.5.x")]
    [InlineData("017.5.1")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3+")]
    [InlineData("  ")]
    public void Parse_rejects_malformed_versions(string text)
    {
        Assert.False(ComponentVersion.TryParse(text, out _));
    }

    [Fact]
    public void Compare_orders_pre_releases_below_their_release()
    {
        var release = ComponentVersion.Parse("17.5.0");
        var beta = ComponentVersion.Parse("17.5.0-beta.1");
        var alpha = ComponentVersion.Parse("17.5.0-alpha.9");

        Assert.True(release.CompareTo(beta) > 0);
        Assert.True(beta.CompareTo(alpha) > 0);
        Assert.True(alpha.CompareTo(release) < 0);
    }

    [Fact]
    public void Compare_orders_prerelease_identifiers_numerically()
    {
        var nine = ComponentVersion.Parse("1.0.0-rc.9");
        var ten = ComponentVersion.Parse("1.0.0-rc.10");

        Assert.True(nine.CompareTo(ten) < 0);
    }

    [Fact]
    public void Compare_orders_major_minor_patch_then_prerelease()
    {
        var ordered = new[]
        {
            ComponentVersion.Parse("0.9.9"),
            ComponentVersion.Parse("1.0.0-alpha"),
            ComponentVersion.Parse("1.0.0-alpha.1"),
            ComponentVersion.Parse("1.0.0-beta"),
            ComponentVersion.Parse("1.0.0"),
            ComponentVersion.Parse("1.0.1"),
            ComponentVersion.Parse("1.1.0"),
            ComponentVersion.Parse("2.0.0"),
        };

        for (var i = 1; i < ordered.Length; i++)
        {
            Assert.True(ordered[i - 1].CompareTo(ordered[i]) < 0,
                $"{ordered[i - 1]} should sort before {ordered[i]}");
        }
    }
}

public class ComponentIdTests
{
    [Theory]
    [InlineData("postgresql")]
    [InlineData("dotnet-runtime")]
    [InlineData("tool2")]
    public void Parse_accepts_valid_ids(string value)
    {
        Assert.Equal(value, ComponentId.Parse(value).Value);
    }

    [Theory]
    [InlineData("PostgreSQL")]
    [InlineData("postgre sql")]
    [InlineData("-postgres")]
    [InlineData("postgres-")]
    [InlineData("postgres--extra")]
    [InlineData("")]
    public void Parse_rejects_invalid_ids(string value)
    {
        Assert.Throws<ArgumentException>(() => ComponentId.Parse(value));
    }
}

public class VersionRangeTests
{
    [Fact]
    public void Exact_range_matches_only_that_version()
    {
        var range = VersionRange.Parse("17.5.0");

        Assert.True(range.IsSatisfiedBy(ComponentVersion.Parse("17.5.0")));
        Assert.False(range.IsSatisfiedBy(ComponentVersion.Parse("17.5.1")));
        Assert.False(range.IsSatisfiedBy(ComponentVersion.Parse("17.4.9")));
    }

    [Fact]
    public void Half_open_range_matches_min_inclusive_max_exclusive()
    {
        var range = VersionRange.Parse(">=16.4 <18");

        Assert.False(range.IsSatisfiedBy(ComponentVersion.Parse("16.3.9")));
        Assert.True(range.IsSatisfiedBy(ComponentVersion.Parse("16.4.0")));
        Assert.True(range.IsSatisfiedBy(ComponentVersion.Parse("17.9.7")));
        Assert.False(range.IsSatisfiedBy(ComponentVersion.Parse("18.0.0")));
    }

    [Fact]
    public void Minimum_only_range_accepts_everything_above()
    {
        var range = VersionRange.Parse(">=3.1.2");

        Assert.False(range.IsSatisfiedBy(ComponentVersion.Parse("3.1.1")));
        Assert.True(range.IsSatisfiedBy(ComponentVersion.Parse("3.1.2")));
        Assert.True(range.IsSatisfiedBy(ComponentVersion.Parse("99.0.0")));
    }

    [Theory]
    [InlineData(">=16.4 >=17")]
    [InlineData("17.5.0 18.0.0")]
    [InlineData(">=")]
    [InlineData("17.5.0 <18")]
    [InlineData("")]
    public void Parse_rejects_malformed_ranges(string text)
    {
        Assert.Throws<ArgumentException>(() => VersionRange.Parse(text));
    }

    [Fact]
    public void SelectBest_picks_the_highest_in_range()
    {
        var range = VersionRange.Parse(">=1.0.0 <3.0.0");
        var candidates = new[]
        {
            ComponentVersion.Parse("1.5.0"),
            ComponentVersion.Parse("2.9.0"),
            ComponentVersion.Parse("3.0.0"),
            ComponentVersion.Parse("0.9.0"),
        };

        var best = range.SelectBest(candidates);

        Assert.Equal(ComponentVersion.Parse("2.9.0"), best);
    }

    [Fact]
    public void SelectBest_returns_null_when_nothing_matches()
    {
        var range = VersionRange.Parse(">=5.0.0");
        var candidates = new[] { ComponentVersion.Parse("1.0.0") };

        Assert.Null(range.SelectBest(candidates));
    }
}
