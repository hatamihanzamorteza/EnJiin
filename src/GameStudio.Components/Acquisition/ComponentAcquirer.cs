using System.Diagnostics;
using System.Security.Cryptography;
using GameStudio.Components.Catalog;
using GameStudio.Components.Model;
using GameStudio.Components.Store;
using GameStudio.Platform.IO;
using GameStudio.Platform.Locks;
using GameStudio.Platform.Processes;

namespace GameStudio.Components.Acquisition;

/// <summary>
/// How an install attempt ended.
/// </summary>
public enum InstallOutcome
{
    /// <summary>The component was downloaded, verified and installed.</summary>
    Installed,

    /// <summary>The exact version was already present; nothing was changed.</summary>
    AlreadyInstalled,

    /// <summary>Another process holds the install lock for this component.</summary>
    LockBusy,

    /// <summary>The volume does not have room for download plus extraction.</summary>
    InsufficientDisk,

    /// <summary>The downloaded bytes do not match the catalog SHA-256.</summary>
    HashMismatch,

    /// <summary>No URL delivered the artefact after retries and mirrors.</summary>
    DownloadFailed,

    /// <summary>The archive failed to extract or contained unsafe entries.</summary>
    ExtractionFailed,
}

/// <summary>
/// The result of an install attempt.
/// </summary>
/// <param name="Outcome">The outcome.</param>
/// <param name="InstallPath">The install directory on success.</param>
/// <param name="Message">A human-readable explanation for the failure paths.</param>
public sealed record InstallResult(InstallOutcome Outcome, string? InstallPath, string? Message)
{
    /// <summary>Gets a value indicating whether the component is usable after this attempt.</summary>
    public bool IsUsable => Outcome is InstallOutcome.Installed or InstallOutcome.AlreadyInstalled;

    /// <summary>Builds a success result.</summary>
    /// <param name="path">The install directory.</param>
    /// <returns>The result.</returns>
    internal static InstallResult Success(string path)
    {
        return new InstallResult(InstallOutcome.Installed, path, null);
    }

    /// <summary>Builds a failure result.</summary>
    /// <param name="outcome">The failure outcome.</param>
    /// <param name="message">The explanation.</param>
    /// <returns>The result.</returns>
    internal static InstallResult Failure(InstallOutcome outcome, string message)
    {
        return new InstallResult(outcome, null, message);
    }
}

/// <summary>
/// Tunables of the acquisition pipeline, injectable for tests.
/// </summary>
/// <param name="AttemptsPerUrl">How many times one URL is tried before failing over.</param>
/// <param name="RetryDelay">The base delay between attempts; jitter is added and the delay doubles per attempt.</param>
/// <param name="StallTimeout">How long a download may go without receiving any byte before it counts as failed.</param>
/// <param name="MirrorOverride">A machine-policy mirror tried before the catalog URLs.</param>
public sealed record AcquisitionOptions(
    int AttemptsPerUrl = 3,
    TimeSpan? RetryDelay = null,
    TimeSpan? StallTimeout = null,
    TimeSpan? OpenTimeout = null,
    string? MirrorOverride = null)
{
    /// <summary>Gets the default options: production timeouts and retries.</summary>
    public static AcquisitionOptions Default { get; } = new();

    internal TimeSpan BaseDelay => RetryDelay ?? TimeSpan.FromMilliseconds(500);

    internal TimeSpan Stall => StallTimeout ?? TimeSpan.FromSeconds(90);

    internal TimeSpan Open => OpenTimeout ?? TimeSpan.FromSeconds(30);
}

/// <summary>
/// Acquires components: resumable download with retries, backoff and
/// mirror failover, SHA-256 verification, traversal-safe extraction into
/// a staging directory, and an atomic rename into the managed store. The
/// whole install for one component is serialized across processes by a
/// file lock, and a crash at any point leaves nothing behind except
/// staging residue that the next attempt deletes.
/// </summary>
public sealed class ComponentAcquirer
{
    private const string PartFileName = "download.part";
    private const string LockFolderName = ".locks";
    private const string StagingFolderName = ".enjiin-download";

    private static readonly Random Jitter = Random.Shared;

    private readonly ManagedComponentStore _store;
    private readonly IDownloadTransport _transport;
    private readonly IProcessRunner _processRunner;
    private readonly AcquisitionOptions _options;

    /// <summary>
    /// Initializes the acquirer.
    /// </summary>
    /// <param name="store">The managed component store.</param>
    /// <param name="transport">The download transport.</param>
    /// <param name="processRunner">Runs health checks inside installed components.</param>
    /// <param name="options">The acquisition tunables.</param>
    public ComponentAcquirer(
        ManagedComponentStore store,
        IDownloadTransport transport,
        IProcessRunner processRunner,
        AcquisitionOptions? options = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _options = options ?? AcquisitionOptions.Default;
    }

    /// <summary>
    /// Downloads and installs one catalogue artefact.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version to install.</param>
    /// <param name="artefact">The platform artefact to download.</param>
    /// <param name="cancellationToken">Cancels the whole install.</param>
    /// <param name="progress">Receives the bytes received so far while the download runs; null for silent installs.</param>
    /// <returns>The install outcome.</returns>
    public async Task<InstallResult> InstallAsync(
        ComponentId id,
        ComponentVersion version,
        CatalogArtefact artefact,
        CancellationToken cancellationToken,
        IProgress<long>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(artefact);

        var lockDirectory = Path.Combine(_store.Root, LockFolderName);
        using var installLock = CrossProcessLock.TryAcquire(lockDirectory, $"install-{id.Value}");
        if (installLock is null)
        {
            return InstallResult.Failure(
                InstallOutcome.LockBusy,
                $"Another process is installing '{id}' right now.");
        }

        if (_store.IsInstalled(id, version))
        {
            return new InstallResult(InstallOutcome.AlreadyInstalled, _store.GetInstallDirectory(id, version), null);
        }

        // Space for the archive plus the extracted tree, both of which
        // exist at the same time during install.
        if (!DiskSpace.HasFreeSpace(_store.Root, artefact.Size * 2))
        {
            return InstallResult.Failure(
                InstallOutcome.InsufficientDisk,
                $"The volume needs at least {artefact.Size * 2 / 1_000_000} MB free for '{id}' {version}.");
        }

        _store.CleanStaging(id, version);
        var stagingDirectory = _store.GetStagingDirectory(id, version);
        var partPath = Path.Combine(stagingDirectory, PartFileName);

        var download = await DownloadWithFailoverAndHashResultAsync(artefact, partPath, cancellationToken, progress);
        if (download.Outcome != InstallOutcome.Installed)
        {
            return download;
        }

        return CompleteInstall(id, version, artefact, partPath, ComponentSource.Acquired, cancellationToken);
    }

    /// <summary>
    /// Downloads the same verified archive, but unpacks it into a folder
    /// the user chose instead of the managed store: the entry point must
    /// not exist there yet, nothing is registered in the store, and the
    /// only files EnJiin ever writes into that folder are this one
    /// download and the staging directory it cleans up afterwards. The
    /// install lock is the same one a store install takes, so the two
    /// paths can never race.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version to install.</param>
    /// <param name="artefact">The platform artefact to download.</param>
    /// <param name="targetDirectory">The user-chosen folder the archive is unpacked into.</param>
    /// <param name="cancellationToken">Cancels the whole install.</param>
    /// <param name="progress">Receives the bytes received so far while the download runs; null for silent installs.</param>
    /// <returns>The install outcome, with <see cref="InstallResult.InstallPath"/> set to the target folder on success.</returns>
    public async Task<InstallResult> InstallToDirectoryAsync(
        ComponentId id,
        ComponentVersion version,
        CatalogArtefact artefact,
        string targetDirectory,
        CancellationToken cancellationToken,
        IProgress<long>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(artefact);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);

        var entryPointRelative = artefact.EntryPoint.Replace('/', Path.DirectorySeparatorChar);
        if (File.Exists(Path.Combine(targetDirectory, entryPointRelative)))
        {
            return new InstallResult(InstallOutcome.AlreadyInstalled, targetDirectory, null);
        }

        // The store root always exists and is machine-local, so the lock
        // namespace lives there even though the payload lands elsewhere.
        var lockDirectory = Path.Combine(_store.Root, LockFolderName);
        using var installLock = CrossProcessLock.TryAcquire(lockDirectory, $"install-{id.Value}");
        if (installLock is null)
        {
            return InstallResult.Failure(
                InstallOutcome.LockBusy,
                $"Another process is installing '{id}' right now.");
        }

        Directory.CreateDirectory(targetDirectory);

        if (!DiskSpace.HasFreeSpace(targetDirectory, artefact.Size * 2))
        {
            return InstallResult.Failure(
                InstallOutcome.InsufficientDisk,
                $"The volume needs at least {artefact.Size * 2 / 1_000_000} MB free for '{id}' {version}.");
        }

        var stagingDirectory = Path.Combine(targetDirectory, StagingFolderName);
        try
        {
            Directory.CreateDirectory(stagingDirectory);
            var partPath = Path.Combine(stagingDirectory, PartFileName);

            var download = await DownloadWithFailoverAndHashResultAsync(artefact, partPath, cancellationToken, progress);
            if (download.Outcome != InstallOutcome.Installed)
            {
                return download;
            }

            try
            {
                if (artefact.ArchiveType == ArchiveType.Raw)
                {
                    var destination = Path.Combine(targetDirectory, entryPointRelative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Move(partPath, destination);
                }
                else
                {
                    ArchiveExtractor.Extract(partPath, artefact.ArchiveType, targetDirectory);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                return InstallResult.Failure(InstallOutcome.ExtractionFailed, ex.Message);
            }

            var entryPointPath = Path.Combine(targetDirectory, entryPointRelative);
            if (!File.Exists(entryPointPath) && !Directory.Exists(entryPointPath))
            {
                return InstallResult.Failure(
                    InstallOutcome.ExtractionFailed,
                    $"'{artefact.EntryPoint}' does not exist inside the downloaded '{id}' archive.");
            }

            return InstallResult.Success(targetDirectory);
        }
        finally
        {
            // The staging tree - the part file and anything the extractor
            // could not finish - is the only residue, and it never
            // survives this method.
            TryDeleteDirectory(stagingDirectory);
        }
    }

    /// <summary>
    /// Imports a component from a local file or directory without network
    /// access, for offline machines.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version to import.</param>
    /// <param name="sourcePath">An archive file or an already-extracted directory.</param>
    /// <param name="archiveType">The archive type when the source is a file.</param>
    /// <param name="entryPoint">The entry point, required when importing.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The install outcome.</returns>
    public Task<InstallResult> ImportAsync(
        ComponentId id,
        ComponentVersion version,
        string sourcePath,
        ArchiveType archiveType,
        string entryPoint,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPoint);

        var lockDirectory = Path.Combine(_store.Root, LockFolderName);
        using var installLock = CrossProcessLock.TryAcquire(lockDirectory, $"install-{id.Value}");
        if (installLock is null)
        {
            return Task.FromResult(InstallResult.Failure(
                InstallOutcome.LockBusy,
                $"Another process is installing '{id}' right now."));
        }

        if (_store.IsInstalled(id, version))
        {
            return Task.FromResult(new InstallResult(
                InstallOutcome.AlreadyInstalled,
                _store.GetInstallDirectory(id, version),
                null));
        }

        _store.CleanStaging(id, version);

        return Task.Run(() => ImportCore(id, version, sourcePath, entryPoint, cancellationToken), cancellationToken);
    }

    private InstallResult ImportCore(
        ComponentId id,
        ComponentVersion version,
        string sourcePath,
        string entryPoint,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var extractionDirectory = _store.GetExtractionDirectory(id, version);
        Directory.CreateDirectory(extractionDirectory);

        try
        {
            if (File.Exists(sourcePath))
            {
                ArchiveExtractor.Extract(sourcePath, DetermineArchiveType(sourcePath), extractionDirectory);
            }
            else if (Directory.Exists(sourcePath))
            {
                CopyTree(sourcePath, extractionDirectory);
            }
            else
            {
                return InstallResult.Failure(
                    InstallOutcome.ExtractionFailed,
                    $"'{sourcePath}' does not exist.");
            }

            return FinalizeInstall(id, version, entryPoint, ComponentSource.Imported);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return InstallResult.Failure(InstallOutcome.ExtractionFailed, ex.Message);
        }
    }

    private static ArchiveType DetermineArchiveType(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".zip" => ArchiveType.Zip,
            ".gz" or ".tgz" => ArchiveType.TarGz,
            _ => ArchiveType.Raw,
        };
    }

    private async Task<InstallResult> DownloadWithFailoverAndHashResultAsync(
        CatalogArtefact artefact,
        string partPath,
        CancellationToken cancellationToken,
        IProgress<long>? progress = null)
    {
        try
        {
            return await DownloadWithFailoverAsync(artefact, partPath, cancellationToken, progress);
        }
        catch (HashMismatchException ex)
        {
            // The bytes are not what the publisher catalogued; no source
            // can be trusted to fix that, so fail without retrying.
            return InstallResult.Failure(InstallOutcome.HashMismatch, ex.Message);
        }
    }

    private async Task<InstallResult> DownloadWithFailoverAsync(
        CatalogArtefact artefact,
        string partPath,
        CancellationToken cancellationToken,
        IProgress<long>? progress = null)
    {
        var urls = new List<string>();
        if (!string.IsNullOrWhiteSpace(_options.MirrorOverride))
        {
            urls.Add(_options.MirrorOverride!);
        }

        urls.AddRange(artefact.AllUrls());

        Exception? lastFailure = null;

        foreach (var url in urls)
        {
            for (var attempt = 1; attempt <= _options.AttemptsPerUrl; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (attempt > 1)
                {
                    await DelayAsync(attempt, cancellationToken);
                }

                try
                {
                    await DownloadOnceAsync(artefact, url, partPath, cancellationToken, progress);
                    return InstallResult.Success(partPath);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TimeoutException)
                {
                    lastFailure = ex;
                }
            }
        }

        return InstallResult.Failure(
            InstallOutcome.DownloadFailed,
            $"No source delivered '{artefact.RuntimeId}': {urls.Count} URL(s) tried, " +
            $"{_options.AttemptsPerUrl} attempt(s) each. Last error: {lastFailure?.Message ?? "connection refused"}.");
    }

    private async Task DownloadOnceAsync(
        CatalogArtefact artefact,
        string url,
        string partPath,
        CancellationToken cancellationToken,
        IProgress<long>? progress = null)
    {
        var offset = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
        progress?.Report(offset);

        using var openTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var openTask = _transport.TryOpenAsync(url, offset, openTimeout.Token);
        var openWinner = await Task.WhenAny(openTask, Task.Delay(_options.Open, openTimeout.Token));
        if (openWinner != openTask)
        {
            openTimeout.Cancel();
            throw new TimeoutException($"'{url}' did not respond within {_options.Open.TotalSeconds:0}s.");
        }

        using var response = await openTask
            ?? throw new IOException($"'{url}' could not be opened.");

        long finalLength;
        using (var partFile = new FileStream(
            partPath,
            response.Resumed ? FileMode.Open : FileMode.Create,
            FileAccess.Write,
            FileShare.None))
        {
            partFile.Seek(response.Resumed ? offset : 0, SeekOrigin.Begin);

            await CopyWithStallWatchdogAsync(artefact, url, response.Stream, partFile, cancellationToken, progress, offset);

            await partFile.FlushAsync(cancellationToken);
            finalLength = partFile.Length;
        }

        // The part file handle is closed here, so the hash read below can
        // open it; verifying under the exclusive write handle is what
        // turned a good download into a spurious failure.
        if (finalLength != artefact.Size)
        {
            throw new IOException(
                $"'{url}' delivered {finalLength} bytes, expected {artefact.Size}. Retrying resumes the download.");
        }

        var actualHash = await Sha256HexAsync(partPath, cancellationToken);
        if (!string.Equals(actualHash, artefact.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            // A wrong hash means the bytes are not what the publisher
            // catalogued; delete them and never retry the same source.
            File.Delete(partPath);
            throw new HashMismatchException(
                $"'{url}' delivered a wrong SHA-256: got {actualHash}, catalog says {artefact.Sha256}.");
        }
    }

    /// <summary>
    /// Copies the response body into the part file, cancelling the read
    /// when no byte arrives for the configured stall timeout: a hung
    /// connection must count as a failed attempt, not a frozen installer.
    /// </summary>
    private async Task CopyWithStallWatchdogAsync(
        CatalogArtefact artefact,
        string url,
        Stream source,
        FileStream partFile,
        CancellationToken cancellationToken,
        IProgress<long>? progress = null,
        long startOffset = 0)
    {
        long transferred = startOffset;
        var stallWatch = Stopwatch.StartNew();

        using var stallCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var timer = new Timer(
            _ =>
            {
                if (stallWatch.Elapsed > _options.Stall)
                {
                    stallCancellation.Cancel();
                }
            });

        var timerPeriod = TimeSpan.FromMilliseconds(Math.Max(250, _options.Stall.TotalMilliseconds / 2));
        timer.Change(timerPeriod, timerPeriod);

        var buffer = new byte[64 * 1024];

        while (true)
        {
            int read;
            try
            {
                read = await source.ReadAsync(buffer, stallCancellation.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"'{url}' stalled without progress for {_options.Stall.TotalSeconds:0}s.");
            }

            if (read == 0)
            {
                break;
            }

            await partFile.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            stallWatch.Restart();
            transferred += read;
            progress?.Report(transferred);

            if (partFile.Length > artefact.Size)
            {
                // More bytes than the catalog promised: the source is
                // wrong or the connection is corrupt; restart elsewhere.
                throw new IOException($"'{url}' delivered more bytes than the catalog size.");
            }
        }
    }

    private InstallResult CompleteInstall(
        ComponentId id,
        ComponentVersion version,
        CatalogArtefact artefact,
        string partPath,
        ComponentSource source,
        CancellationToken cancellationToken)
    {
        var extractionDirectory = _store.GetExtractionDirectory(id, version);
        Directory.CreateDirectory(extractionDirectory);

        try
        {
            if (artefact.ArchiveType == ArchiveType.Raw)
            {
                var destination = Path.Combine(extractionDirectory, artefact.EntryPoint);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Move(partPath, destination);
            }
            else
            {
                ArchiveExtractor.Extract(partPath, artefact.ArchiveType, extractionDirectory);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _store.CleanStaging(id, version);
            return InstallResult.Failure(InstallOutcome.ExtractionFailed, ex.Message);
        }

        return FinalizeInstall(id, version, artefact.EntryPoint, source);
    }

    private InstallResult FinalizeInstall(
        ComponentId id,
        ComponentVersion version,
        string entryPoint,
        ComponentSource source)
    {
        var extractionDirectory = _store.GetExtractionDirectory(id, version);
        var entryPointPath = Path.Combine(extractionDirectory, entryPoint.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(entryPointPath) && !Directory.Exists(entryPointPath))
        {
            _store.CleanStaging(id, version);
            return InstallResult.Failure(
                InstallOutcome.ExtractionFailed,
                $"'{entryPoint}' does not exist inside the installed '{id}' archive.");
        }

        var installDirectory = _store.GetInstallDirectory(id, version);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(installDirectory)!);
            Directory.Move(extractionDirectory, installDirectory);
        }
        catch (IOException) when (Directory.Exists(installDirectory))
        {
            // Another process won the race between the lock check and the
            // move; the result on disk is what we wanted either way.
            _store.CleanStagingFully(id, version);
            return new InstallResult(InstallOutcome.AlreadyInstalled, installDirectory, null);
        }

        _store.Register(new StoredComponent(id, version, source, entryPoint, DateTimeOffset.UtcNow));

        // The install consumed the download: the part file goes with the
        // rest of the staging tree. Only failed installs keep a partial
        // download, so a later attempt can resume.
        _store.CleanStagingFully(id, version);

        return InstallResult.Success(installDirectory);
    }

    /// <summary>
    /// Runs the component's health check command inside an installed
    /// component. The executable is resolved against the install root
    /// first (the manifest declares paths like <c>bin/pg_ctl</c>) and the
    /// bin directory second (a discovered flat layout), each with the
    /// Windows extension fallback.
    /// </summary>
    /// <param name="root">The install root directory.</param>
    /// <param name="binDirectory">The directory containing the executables.</param>
    /// <param name="healthCheck">The health check from the requirements manifest or catalog.</param>
    /// <returns>True when the command exited successfully.</returns>
    public async Task<bool> RunHealthCheckAsync(string root, string binDirectory, HealthCheck healthCheck)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(binDirectory);
        ArgumentNullException.ThrowIfNull(healthCheck);

        var executable = ResolveExecutable(root, binDirectory, healthCheck.Path);
        if (executable is null)
        {
            return false;
        }

        var result = await _processRunner.RunAsync(
            executable,
            healthCheck.Arguments,
            TimeSpan.FromSeconds(30));
        return result.Succeeded;
    }

    /// <summary>
    /// Resolves a component-relative executable, adding the Windows
    /// extension when the manifest or catalog names the bare executable.
    /// </summary>
    /// <param name="root">The install root directory.</param>
    /// <param name="binDirectory">The directory containing the executables.</param>
    /// <param name="relativePath">The forward-slash relative path.</param>
    /// <returns>The absolute executable path, or null when it does not exist.</returns>
    private static string? ResolveExecutable(string root, string binDirectory, string relativePath)
    {
        var candidates = new List<string>
        {
            Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)),
            Path.Combine(binDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar)),
            Path.Combine(binDirectory, Path.GetFileName(relativePath.Replace('/', Path.DirectorySeparatorChar))),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (OperatingSystem.IsWindows() && !relativePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var withExtension = candidate + ".exe";
                if (File.Exists(withExtension))
                {
                    return withExtension;
                }
            }
        }

        return null;
    }

    private async Task DelayAsync(int attempt, CancellationToken cancellationToken)
    {
        var delay = _options.BaseDelay * Math.Pow(2, attempt - 2)
            + TimeSpan.FromMilliseconds(Jitter.Next(0, 250));

        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, cancellationToken);
        }
    }

    private static async Task<string> Sha256HexAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        using var hasher = SHA256.Create();
        var hash = await hasher.ComputeHashAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Deletes a directory tree, ignoring the failures a read-only or
    /// already-removed file would raise: staging cleanup is best effort,
    /// never a reason to fail an otherwise finished install.
    /// </summary>
    /// <param name="directory">The directory to remove.</param>
    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A locked file inside staging keeps the folder; the next
            // attempt cleans it before starting.
        }
    }

    private static void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyTree(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }
    }
}

/// <summary>
/// Thrown when a downloaded artefact fails SHA-256 verification.
/// </summary>
public sealed class HashMismatchException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">The mismatch details.</param>
    public HashMismatchException(string message)
        : base(message)
    {
    }
}
