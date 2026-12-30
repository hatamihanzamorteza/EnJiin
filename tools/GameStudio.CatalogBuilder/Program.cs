using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using GameStudio.Components.Acquisition;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;

namespace GameStudio.CatalogBuilder;

/// <summary>
/// Builds the component catalog document. Pipeline:
///
///   dotnet run --project tools/GameStudio.CatalogBuilder -- \
///       --sources catalog-sources.json \
///       --manifest src/GameStudio.Desktop/components.manifest.json \
///       --output component-catalog.json \
///       --cache .catalog-cache \
///       [--mirror-base https://github.com/.../releases/download/component-catalog] \
///       [--sequence 1767000000] [--expires-in-days 90] [--development]
///
/// For every artefact in the sources file the builder downloads the
/// archive (into the cache, so repeated local runs do not re-download
/// hundreds of megabytes), computes the exact SHA-256 and size, and
/// verifies the declared entry point exists inside the archive - an
/// entry point that does not match the archive layout fails the build,
/// because the application's acquirer would reject the install after
/// downloading it. Detect rules and health checks are copied verbatim
/// from the shipped requirements manifest, so the catalog can never
/// disagree with the app about how a component is found.
///
/// The document carries a sequence number (default: the current unix
/// time in seconds - monotonic across pipelines), generation and
/// expiry timestamps, and a development flag for the unsigned local
/// baseline. With --mirror-base the builder also lists a mirror URL for
/// every artefact at a deterministic name under that base, so the
/// publishing workflow can upload the verified archive there and a
/// vendor URL that disappears never breaks a download. CI signs the
/// output with GameStudio.CatalogSigner and publishes it.
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
    };

    /// <summary>The tool entry point.</summary>
    /// <param name="args">Command line arguments.</param>
    /// <returns>0 on success, 1 on any failure.</returns>
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var options = Options.Parse(args);
            var sources = SourcesFile.Load(options.SourcesPath);
            using var manifest = LoadManifest(options.ManifestPath);

            var built = new List<Dictionary<string, object?>>();
            foreach (var source in sources.Sources)
            {
                built.Add(await BuildComponentAsync(source, manifest, options).ConfigureAwait(false));
            }

            var generated = DateTimeOffset.UtcNow;
            var document = new Dictionary<string, object?>
            {
                ["schemaVersion"] = 2,
                ["sequence"] = options.Sequence ?? generated.ToUnixTimeSeconds(),
                ["generatedUtc"] = generated.ToString("O"),
                ["expiresUtc"] = options.ExpiresInDays is { } days
                    ? generated.AddDays(days).ToString("O")
                    : null,
                ["development"] = options.Development,
                ["components"] = built,
            };
            var json = JsonSerializer.Serialize(document, WriteOptions);

            var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(options.OutputPath));
            if (!string.IsNullOrEmpty(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            // Self-check: the emitted document must parse with the same
            // validator the application uses, so a structurally broken
            // catalog can never reach the signer.
            ComponentCatalog.Parse(json);

            await File.WriteAllTextAsync(options.OutputPath, json).ConfigureAwait(false);
            Console.WriteLine($"Wrote {options.OutputPath}: {built.Count} component(s), sequence {document["sequence"]}.");
            return 0;
        }
        catch (BuilderException ex)
        {
            Console.Error.WriteLine("ERROR: " + ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("UNEXPECTED: " + ex);
            return 1;
        }
    }

    private static async Task<Dictionary<string, object?>> BuildComponentAsync(
        ComponentSource source,
        JsonDocument manifest,
        Options options)
    {
        if (!ComponentId.TryParse(source.Id, out var id))
        {
            throw new BuilderException($"Source id '{source.Id}' is invalid.");
        }

        var manifestRequirement = FindManifestRequirement(manifest, source.Id)
            ?? throw new BuilderException(
                $"The manifest does not declare component '{id}'; the catalog cannot add components the app does not know.");

        if (source.Artefacts is null || source.Artefacts.Count == 0)
        {
            throw new BuilderException($"Component '{id}' has no artefacts in the sources file.");
        }

        if (string.IsNullOrWhiteSpace(source.Version)
            || !ComponentVersion.TryParse(source.Version, out _))
        {
            throw new BuilderException($"Component '{id}' has an invalid version '{source.Version}'.");
        }

        var seenRids = new HashSet<string>(StringComparer.Ordinal);
        var artefacts = new List<Dictionary<string, object?>>();
        foreach (var artefact in source.Artefacts)
        {
            if (string.IsNullOrWhiteSpace(artefact.RuntimeId))
            {
                throw new BuilderException($"Component '{id}' has an artefact without a runtime id.");
            }

            if (!seenRids.Add(artefact.RuntimeId!))
            {
                throw new BuilderException($"Component '{id}' lists runtime '{artefact.RuntimeId}' twice.");
            }

            if (string.IsNullOrWhiteSpace(artefact.Url))
            {
                // Fail closed: an entry without a URL is an unfilled
                // placeholder and must never silently drop out of the
                // catalog.
                throw new BuilderException(
                    $"Component '{id}' artefact '{artefact.RuntimeId}' has no URL. Fill in a verified " +
                    "plain-archive URL in catalog-sources.json (see the notes in that file) or remove " +
                    "the artefact entry entirely.");
            }

            if (!Uri.TryCreate(artefact.Url, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new BuilderException($"Component '{id}' artefact '{artefact.RuntimeId}' has a malformed URL '{artefact.Url}'.");
            }

            if (string.IsNullOrWhiteSpace(artefact.EntryPoint))
            {
                throw new BuilderException(
                    $"Component '{id}' artefact '{artefact.RuntimeId}' declares no entry point; " +
                    "the archive layout differs per platform, so every artefact needs its own.");
            }

            var archiveType = ParseArchiveType(source.ArchiveType);
            var archivePath = await DownloadAsync(id, artefact.RuntimeId!, artefact.Url!, options).ConfigureAwait(false);
            var (size, sha256) = await HashAsync(archivePath).ConfigureAwait(false);
            VerifyEntryPoint(archivePath, archiveType, artefact.EntryPoint, id, artefact.RuntimeId!);

            var mirrors = new List<string>();
            if (!string.IsNullOrWhiteSpace(options.MirrorBase))
            {
                // Deterministic mirror names, so the publishing workflow
                // uploads exactly these files and every consumer can
                // re-derive the URL from the base.
                var mirrorName = $"{source.Id}-{source.Version}-{artefact.RuntimeId}{Path.GetExtension(new Uri(artefact.Url!).AbsolutePath)}";
                mirrors.Add($"{options.MirrorBase!.TrimEnd('/')}/{mirrorName}");
            }

            artefacts.Add(new Dictionary<string, object?>
            {
                ["runtimeId"] = artefact.RuntimeId,
                ["url"] = artefact.Url,
                ["mirrors"] = mirrors,
                ["sha256"] = sha256,
                ["size"] = size,
                ["archiveType"] = source.ArchiveType,
                ["entryPoint"] = artefact.EntryPoint,
            });

            Console.WriteLine($"  {id} {artefact.RuntimeId}: {size:N0} bytes, sha256 {sha256[..16]}...");
        }

        var version = new Dictionary<string, object?>
        {
            ["version"] = source.Version!.Trim(),
            ["licence"] = source.Licence,
            ["artefacts"] = artefacts,
        };

        // Detect rules and the health check are copied verbatim from the
        // manifest requirement, never re-authored here.
        if (manifestRequirement.TryGetProperty("detect", out var detect)
            && detect.ValueKind == JsonValueKind.Object)
        {
            version["detect"] = detect.Clone();
        }

        if (manifestRequirement.TryGetProperty("healthCheck", out var healthCheck)
            && healthCheck.ValueKind == JsonValueKind.Object)
        {
            version["healthCheck"] = healthCheck.Clone();
        }

        return new Dictionary<string, object?>
        {
            ["id"] = source.Id,
            ["kind"] = string.IsNullOrWhiteSpace(source.Kind)
                ? manifestRequirement.TryGetProperty("kind", out var kind) ? kind.GetString() : "service"
                : source.Kind,
            ["description"] = string.IsNullOrWhiteSpace(source.Description)
                ? manifestRequirement.TryGetProperty("description", out var description) ? description.GetString() : null
                : source.Description,
            ["versions"] = new List<object> { version },
        };
    }

    private static JsonDocument LoadManifest(string path)
    {
        if (!File.Exists(path))
        {
            throw new BuilderException($"The requirements manifest was not found at '{path}'.");
        }

        try
        {
            var parsed = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });

            // Structural validation happens through the real parser, so
            // the builder refuses to merge from a malformed manifest.
            RequirementsManifest.Parse(File.ReadAllText(path));
            return parsed;
        }
        catch (Exception ex) when (ex is JsonException or InvalidManifestException)
        {
            throw new BuilderException($"The requirements manifest at '{path}' is invalid: {ex.Message}");
        }
    }

    private static JsonElement? FindManifestRequirement(JsonDocument manifest, string id)
    {
        if (manifest.RootElement.TryGetProperty("requirements", out var requirements)
            && requirements.ValueKind == JsonValueKind.Array)
        {
            foreach (var requirement in requirements.EnumerateArray())
            {
                if (requirement.TryGetProperty("id", out var requirementId)
                    && requirementId.GetString() == id)
                {
                    return requirement;
                }
            }
        }

        return null;
    }

    private static async Task<string> DownloadAsync(
        ComponentId id,
        string runtimeId,
        string url,
        Options options)
    {
        var cacheName = Convert.ToHexString(
            SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(url)))[..16].ToLowerInvariant()
            + Path.GetExtension(new Uri(url).AbsolutePath);
        var cachePath = Path.Combine(options.CacheDirectory, cacheName);

        if (options.UseCache && File.Exists(cachePath) && new FileInfo(cachePath).Length > 0)
        {
            Console.WriteLine($"  {id} {runtimeId}: using cached archive {cachePath}");
            return cachePath;
        }

        Directory.CreateDirectory(options.CacheDirectory);
        Console.WriteLine($"  {id} {runtimeId}: downloading {url}");

        var temporary = cachePath + ".partial";
        try
        {
            using var transport = new HttpDownloadTransport();
            using var response = await transport.TryOpenAsync(url, 0, CancellationToken.None).ConfigureAwait(false)
                ?? throw new BuilderException($"'{url}' could not be opened (unreachable, redirect loop or HTTP error).");

            await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await response.Stream.CopyToAsync(file, CancellationToken.None).ConfigureAwait(false);
            }

            File.Move(temporary, cachePath, overwrite: true);
            return cachePath;
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    private static async Task<(long Size, string Sha256)> HashAsync(string archivePath)
    {
        await using var stream = File.OpenRead(archivePath);
        using var hasher = SHA256.Create();
        var hash = await hasher.ComputeHashAsync(stream).ConfigureAwait(false);
        return (new FileInfo(archivePath).Length, Convert.ToHexString(hash).ToLowerInvariant());
    }

    /// <summary>
    /// Verifies the declared entry point exists inside the archive, so a
    /// layout change upstream fails at build time instead of after a
    /// 400 MB download on a user machine.
    /// </summary>
    private static void VerifyEntryPoint(
        string archivePath,
        ArchiveType archiveType,
        string? entryPoint,
        ComponentId id,
        string runtimeId)
    {
        if (archiveType == ArchiveType.Raw)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(entryPoint))
        {
            throw new BuilderException($"Component '{id}' artefact '{runtimeId}' declares no entry point.");
        }

        var wanted = entryPoint!.Replace('\\', '/').TrimStart('/');
        var names = archiveType switch
        {
            ArchiveType.Zip => ListZipEntries(archivePath),
            ArchiveType.TarGz => ListTarEntries(archivePath),
            _ => throw new BuilderException($"Unsupported archive type {archiveType}."),
        };

        if (!names.Any(name => name.Replace('\\', '/').TrimStart('/') == wanted))
        {
            throw new BuilderException(
                $"Component '{id}' artefact '{runtimeId}': entry point '{entryPoint}' does not exist in the archive. " +
                "The archive layout changed; update the entry point in catalog-sources.json.");
        }
    }

    private static IEnumerable<string> ListZipEntries(string archivePath)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            yield return entry.FullName;
        }
    }

    private static IEnumerable<string> ListTarEntries(string archivePath)
    {
        using var raw = File.OpenRead(archivePath);
        using var gzip = new GZipStream(raw, CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            yield return entry.Name;
        }
    }

    private static ArchiveType ParseArchiveType(string? text)
    {
        return text?.Trim().ToLowerInvariant() switch
        {
            "zip" => ArchiveType.Zip,
            "tar.gz" or "targz" => ArchiveType.TarGz,
            "raw" => ArchiveType.Raw,
            _ => throw new BuilderException($"Unknown archive type '{text}' (expected zip, tar.gz or raw)."),
        };
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // A leftover partial file is replaced on the next attempt.
        }
    }

    private sealed class BuilderException(string message) : Exception(message);

    private sealed record Options(
        string SourcesPath,
        string ManifestPath,
        string OutputPath,
        string CacheDirectory,
        bool UseCache,
        string? MirrorBase,
        long? Sequence,
        int? ExpiresInDays,
        bool Development)
    {
        public static Options Parse(string[] args)
        {
            string? Value(string name, string? fallback = null)
            {
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (string.Equals(args[i], name, StringComparison.Ordinal))
                    {
                        return args[i + 1];
                    }
                }

                return fallback;
            }

            var sources = Value("--sources", "catalog-sources.json")!;
            var manifest = Value("--manifest", "src/GameStudio.Desktop/components.manifest.json")!;
            var output = Value("--output", "component-catalog.json")!;
            var cache = Value("--cache", ".catalog-cache")!;
            var useCache = !args.Contains("--no-cache", StringComparer.Ordinal);
            var mirrorBase = Value("--mirror-base");
            var sequence = long.TryParse(Value("--sequence"), out var parsedSequence) ? parsedSequence : (long?)null;
            var expiresInDays = int.TryParse(Value("--expires-in-days"), out var parsedDays) ? parsedDays : (int?)null;
            var development = args.Contains("--development", StringComparer.Ordinal);

            if (!File.Exists(sources))
            {
                throw new BuilderException($"The sources file was not found at '{sources}'.");
            }

            if (mirrorBase is not null
                && (!Uri.TryCreate(mirrorBase, UriKind.Absolute, out var uri)
                    || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)))
            {
                throw new BuilderException($"The mirror base '{mirrorBase}' is not a valid URL.");
            }

            return new Options(sources, manifest, output, cache, useCache, mirrorBase, sequence, expiresInDays, development);
        }
    }

    private sealed record SourcesFile(int SchemaVersion, List<ComponentSource> Sources)
    {
        public static SourcesFile Load(string path)
        {
            try
            {
                return JsonSerializer.Deserialize<SourcesFile>(File.ReadAllText(path), ReadOptions)
                    ?? throw new BuilderException("The sources file is empty.");
            }
            catch (JsonException ex)
            {
                throw new BuilderException($"The sources file is not valid JSON: {ex.Message}");
            }
        }
    }

    private sealed record ComponentSource(
        string Id,
        string? Kind,
        string? Version,
        string? Licence,
        string? Source,
        string? ArchiveType,
        string? Description,
        List<ArtefactSource>? Artefacts);

    private sealed record ArtefactSource(string RuntimeId, string? Url, string? EntryPoint);
}
