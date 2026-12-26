namespace GameStudio.Platform.Processes;

/// <summary>The outcome of running an external executable.</summary>
/// <param name="ExitCode">The process exit code.</param>
/// <param name="StandardOutput">The captured standard output, without a trailing newline.</param>
/// <param name="StandardError">The captured standard error, without a trailing newline.</param>
/// <param name="TimedOut">A value indicating whether the process was killed for exceeding the timeout.</param>
public sealed record ProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut)
{
    /// <summary>Gets a value indicating whether the process exited successfully.</summary>
    public bool Succeeded => ExitCode == 0 && !TimedOut;
}

/// <summary>
/// Runs external executables. Arguments are always passed as a list,
/// never as a shell command string, so file names and user input can never
/// inject shell commands. The abstraction exists so tests can fake any
/// external program, including version probes of installed components.
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// Runs an executable and waits for it to exit.
    /// </summary>
    /// <param name="executablePath">The absolute path of the executable to run.</param>
    /// <param name="arguments">The argument list; each element is passed verbatim.</param>
    /// <param name="timeout">How long to wait before killing the process.</param>
    /// <param name="cancellationToken">Cancels the wait and kills the process.</param>
    /// <param name="environment">Extra environment variables for the child only, used for secrets that must not appear in argument lists.</param>
    /// <returns>The exit code and captured output.</returns>
    Task<ProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string>? environment = null);
}

/// <summary>
/// The default <see cref="IProcessRunner"/> using <see cref="System.Diagnostics.Process"/>.
/// </summary>
public sealed class SystemProcessRunner : IProcessRunner
{
    /// <inheritdoc />
    public async Task<ProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        using var process = new System.Diagnostics.Process();
        process.StartInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (var (name, value) in environment)
            {
                process.StartInfo.Environment[name] = value;
            }
        }

        if (!process.Start())
        {
            return new ProcessResult(-1, string.Empty, $"Failed to start '{executablePath}'.", false);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);

                var (timedOutStdout, timedOutStderr) = await DrainAsync(stdoutTask, stderrTask).ConfigureAwait(false);
                return new ProcessResult(-1, timedOutStdout, timedOutStderr, true);
            }

            var (stdout, stderr) = await DrainAsync(stdoutTask, stderrTask).ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, stdout, stderr, false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    /// <summary>
    /// Collects the output of a child that has exited. A grandchild can
    /// still hold the output pipes open (handle inheritance), so the
    /// drain is bounded: the run finishes with whatever output arrived
    /// instead of waiting forever for an end-of-stream that a leftover
    /// process keeps from ever coming.
    /// </summary>
    /// <param name="stdout">The pending stdout read.</param>
    /// <param name="stderr">The pending stderr read.</param>
    /// <returns>The output that completed within the bound.</returns>
    private static async Task<(string StdOut, string StdErr)> DrainAsync(
        Task<string> stdout,
        Task<string> stderr)
    {
        return (await ReadBoundedAsync(stdout).ConfigureAwait(false),
                await ReadBoundedAsync(stderr).ConfigureAwait(false));
    }

    private static async Task<string> ReadBoundedAsync(Task<string> read)
    {
        try
        {
            return await read.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // A grandchild holds the pipe; report no output rather than
            // hanging the caller.
            return string.Empty;
        }
    }
}
