namespace GameStudio.Application;

/// <summary>
/// One standing consent the user gave in the setup wizard: a component
/// may be downloaded again, without asking, as long as it stays on the
/// same major version and the download is not larger than the one
/// approved here. Recorded per component id in the settings file.
/// </summary>
/// <param name="Major">The major version that was consented to.</param>
/// <param name="MaxDownloadBytes">The size of the approved download in bytes; a larger download asks again.</param>
/// <param name="ConsentedUtc">When the consent was given, in ISO 8601.</param>
public sealed record ComponentConsent(int Major, long MaxDownloadBytes, string ConsentedUtc);

/// <summary>
/// The standing consents of this user plus the machine policy's forced
/// download behaviour, as one value the component service evaluates
/// before every download it was not explicitly asked for.
/// </summary>
/// <param name="Records">Consent records by component id; null when the user never consented to anything.</param>
/// <param name="PolicyMode">The machine policy's forced mode: "allow", "ask" or "deny"; null means the standing consents decide.</param>
public sealed record ComponentConsentContext(
    IReadOnlyDictionary<string, ComponentConsent>? Records,
    string? PolicyMode)
{
    /// <summary>Gets a context with no consents and no policy forcing.</summary>
    public static ComponentConsentContext None { get; } = new(null, null);
}

/// <summary>
/// What the consent evaluation decided for one would-be download.
/// </summary>
public enum ComponentDownloadDecision
{
    /// <summary>The download may run without asking again.</summary>
    Allow,

    /// <summary>The user must confirm: a new component, a different major version, a larger download, or a policy of "ask".</summary>
    AskUser,

    /// <summary>The machine policy forbids the download.</summary>
    Deny,
}

/// <summary>
/// The pure consent rule for component downloads that were not
/// explicitly requested (ADR: standing consent). An explicit request -
/// the wizard's ticked download box, <c>components install</c>, the
/// unattended first run - is consent by itself and always allowed. An
/// automatic startup download is allowed only when the user gave
/// standing consent for the same component, on the same major version,
/// for no more bytes than they approved, and the machine policy does not
/// force asking; anything else reopens the wizard's components step.
/// </summary>
public static class ComponentConsentPolicy
{
    /// <summary>
    /// Evaluates whether one download may run without asking.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="major">The major version that would be downloaded.</param>
    /// <param name="sizeBytes">The exact size of the download in bytes.</param>
    /// <param name="consent">The user's standing consents and the policy mode.</param>
    /// <param name="explicitlyRequested">True when the user asked for this download directly.</param>
    /// <returns>The decision, and a plain-language reason when it is not Allow.</returns>
    public static (ComponentDownloadDecision Decision, string Reason) Evaluate(
        string id,
        int major,
        long sizeBytes,
        ComponentConsentContext? consent,
        bool explicitlyRequested)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        if (explicitlyRequested)
        {
            return (ComponentDownloadDecision.Allow, string.Empty);
        }

        var mode = Normalize(consent?.PolicyMode);
        if (mode == "deny")
        {
            return (ComponentDownloadDecision.Deny,
                "The machine policy forbids component downloads. Use an existing installation, import the " +
                "component from a local bundle, or ask the administrator to change the policy.");
        }

        if (mode == "allow")
        {
            return (ComponentDownloadDecision.Allow, string.Empty);
        }

        if (mode == "ask")
        {
            // A policy of "ask" outranks any standing consent: the
            // administrator wants every download confirmed.
            return (ComponentDownloadDecision.AskUser,
                "The machine policy requires confirmation before component downloads. Confirm it in the setup " +
                "wizard (the download size is shown there), or ask the administrator to change the policy.");
        }

        var records = consent?.Records;
        if (records is null || !records.TryGetValue(id, out var record))
        {
            return (ComponentDownloadDecision.AskUser,
                $"'{id}' was never approved for automatic download. Confirm it in the setup wizard " +
                "(the download size is shown there), or point EnJiin at an existing installation.");
        }

        if (record.Major != major)
        {
            return (ComponentDownloadDecision.AskUser,
                $"'{id}' was approved for automatic download on major version {record.Major}, but {major} is " +
                "needed now. Confirm the new major version in the setup wizard, or move the data with the " +
                "database upgrade flow.");
        }

        if (sizeBytes > record.MaxDownloadBytes)
        {
            return (ComponentDownloadDecision.AskUser,
                $"'{id}' was approved for downloads up to {record.MaxDownloadBytes / 1_000_000.0:0.#} MB, but " +
                $"this download needs {sizeBytes / 1_000_000.0:0.#} MB. Confirm the larger download in the setup wizard.");
        }

        return (ComponentDownloadDecision.Allow, string.Empty);
    }

    private static string? Normalize(string? mode)
    {
        return string.IsNullOrWhiteSpace(mode) ? null : mode.Trim().ToLowerInvariant();
    }
}
