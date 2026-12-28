using Xunit;

namespace GameStudio.Application.Tests;

/// <summary>
/// The standing-consent rule for component downloads that nobody asked
/// for: the same component, the same major version and no more bytes
/// than the user approved may download automatically; a new component,
/// a different major, a larger download, or a machine policy of "ask"
/// reopens the wizard's components step; "deny" forbids the download; an
/// explicit request is consent by itself.
/// </summary>
public sealed class ComponentConsentPolicyTests
{
    private static readonly IReadOnlyDictionary<string, ComponentConsent> Records =
        new Dictionary<string, ComponentConsent>(StringComparer.Ordinal)
        {
            ["postgresql"] = new(17, 500_000_000, "2026-12-01T10:00:00Z"),
        };

    [Fact]
    public void An_explicit_request_is_consent_by_itself()
    {
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 400_000_000, new ComponentConsentContext(null, null), explicitlyRequested: true);

        Assert.Equal(ComponentDownloadDecision.Allow, decision);
        Assert.Equal(string.Empty, reason);
    }

    [Fact]
    public void Standing_consent_covers_the_same_major_and_a_smaller_download()
    {
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 500_000_000, new ComponentConsentContext(Records, null), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.Allow, decision);
        Assert.Equal(string.Empty, reason);
    }

    [Fact]
    public void A_component_never_consent_to_asks_again()
    {
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            "redis", 7, 10_000, new ComponentConsentContext(Records, null), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.AskUser, decision);
        Assert.Contains("never approved", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_different_major_asks_again()
    {
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            "postgresql", 18, 400_000_000, new ComponentConsentContext(Records, null), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.AskUser, decision);
        Assert.Contains("major version 17", reason, StringComparison.Ordinal);
        Assert.Contains("18 is needed now", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_larger_download_asks_again()
    {
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 500_000_001, new ComponentConsentContext(Records, null), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.AskUser, decision);
        Assert.Contains("500 MB", reason, StringComparison.Ordinal);
        Assert.Contains("Confirm the larger download", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void No_consent_at_all_asks_again()
    {
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 400_000_000, new ComponentConsentContext(null, null), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.AskUser, decision);
        Assert.Contains("never approved", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_policy_of_ask_always_asks()
    {
        var (decision, _) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 100, new ComponentConsentContext(Records, "ask"), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.AskUser, decision);
    }

    [Fact]
    public void A_policy_of_ask_does_not_block_an_explicit_request()
    {
        var (decision, _) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 100, new ComponentConsentContext(Records, "ask"), explicitlyRequested: true);

        Assert.Equal(ComponentDownloadDecision.Allow, decision);
    }

    [Fact]
    public void A_policy_of_deny_forbids_even_a_standing_consent()
    {
        var (decision, reason) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 100, new ComponentConsentContext(Records, "deny"), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.Deny, decision);
        Assert.Contains("policy forbids component downloads", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_policy_of_allow_downloads_without_asking()
    {
        var (decision, _) = ComponentConsentPolicy.Evaluate(
            "postgresql", 18, 900_000_000, new ComponentConsentContext(null, "allow"), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.Allow, decision);
    }

    [Fact]
    public void The_policy_mode_is_case_insensitive()
    {
        var (decision, _) = ComponentConsentPolicy.Evaluate(
            "postgresql", 17, 100, new ComponentConsentContext(null, " Ask "), explicitlyRequested: false);

        Assert.Equal(ComponentDownloadDecision.AskUser, decision);
    }
}
