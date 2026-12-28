using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Platform.Tests;

/// <summary>
/// The process runner against real child processes: the behaviour that
/// is easiest to get wrong is what happens when a grandchild outlives
/// the child and keeps the output pipes open - the run must finish with
/// a bounded drain instead of waiting forever for an end-of-stream a
/// leftover process keeps from ever arriving (the same trap the
/// Velopack updater taught the e2e proof about).
/// </summary>
public sealed class SystemProcessRunnerTests
{
    [Fact]
    public async Task RunAsync_returns_when_a_grandchild_still_holds_the_output_pipe()
    {
        var runner = new SystemProcessRunner();

        string fileName;
        string[] arguments;
        if (OperatingSystem.IsWindows())
        {
            // "start /b" runs the grandchild with the inherited handles
            // of the console, and it keeps them for about 20 seconds
            // after the child itself has exited.
            fileName = "cmd.exe";
            arguments = ["/c", "start /b ping -n 20 127.0.0.1 & echo started"];
        }
        else
        {
            // The background sleep inherits the shell's descriptors,
            // including the redirected output pipe, and keeps them open
            // after the shell exits.
            fileName = "/bin/sh";
            arguments = ["-c", "sleep 20 & echo started"];
        }

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = await runner.RunAsync(
            fileName,
            arguments,
            TimeSpan.FromSeconds(30),
            cancellation.Token);
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30),
            $"the run took {stopwatch.Elapsed}, a leftover grandchild held the pipes");
        Assert.Equal(0, result.ExitCode);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public async Task RunAsync_reports_the_exit_code_and_output_of_a_normal_child()
    {
        var runner = new SystemProcessRunner();

        var result = await runner.RunAsync(
            OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
            OperatingSystem.IsWindows() ? ["/c echo plain"] : ["-c", "echo plain"],
            TimeSpan.FromSeconds(15));

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.Contains("plain", result.StandardOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_kills_a_child_that_never_exits()
    {
        var runner = new SystemProcessRunner();

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = await runner.RunAsync(
            OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
            OperatingSystem.IsWindows() ? ["/c ping -n 60 127.0.0.1"] : ["-c", "sleep 60"],
            TimeSpan.FromSeconds(5),
            cancellation.Token);
        stopwatch.Stop();

        Assert.True(result.TimedOut, "the child was not reported as timed out");
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30),
            $"the kill took {stopwatch.Elapsed}");
    }
}
