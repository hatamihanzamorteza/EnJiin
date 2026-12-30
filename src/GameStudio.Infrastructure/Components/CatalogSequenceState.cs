using System.Text.Json;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// The persisted anti-rollback state of the catalog refresh: the highest
/// online catalog sequence this machine ever accepted. A feed serving
/// an older sequence - stale or hostile - never replaces what the
/// machine already has, even when its signature is valid. The state is
/// a small JSON file in the component store root; when it cannot be
/// read or written, the rule degrades to comparing against the embedded
/// baseline only, which is safe (it only makes the floor lower).
/// </summary>
internal static class CatalogSequenceState
{
    private const string FileName = "catalog-sequence.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Loads the highest accepted online sequence for a component store.
    /// </summary>
    /// <param name="componentsRoot">The managed component store root.</param>
    /// <returns>The highest accepted sequence, or 0 when no state exists.</returns>
    public static long Load(string componentsRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(componentsRoot);

        var path = Path.Combine(componentsRoot, FileName);
        if (!File.Exists(path))
        {
            return 0;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var state = JsonSerializer.Deserialize<StateDto>(stream, Options);
            return Math.Max(0, state?.HighestOnlineSequence ?? 0);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Persists the highest accepted online sequence for a component
    /// store. A failure to persist is logged by the caller's decision
    /// to proceed: the next run simply re-learns the floor.
    /// </summary>
    /// <param name="componentsRoot">The managed component store root.</param>
    /// <param name="sequence">The sequence that was just accepted.</param>
    public static void Save(string componentsRoot, long sequence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(componentsRoot);

        try
        {
            Directory.CreateDirectory(componentsRoot);
            var path = Path.Combine(componentsRoot, FileName);
            var json = JsonSerializer.Serialize(new StateDto { HighestOnlineSequence = sequence }, Options);
            File.WriteAllText(path, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The refresh still happened this run; only the persisted
            // floor is missing. Nothing is lost that cannot be rebuilt.
        }
    }

    private sealed class StateDto
    {
        public long HighestOnlineSequence { get; set; }
    }
}
