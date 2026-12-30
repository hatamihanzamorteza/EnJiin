using GameStudio.Platform.Crash;
using Xunit;

namespace GameStudio.Platform.Tests;

/// <summary>
/// The crash reporter's contract: an escaped exception becomes a
/// redacted report in the first usable directory of the fallback chain,
/// the native dialog is told about it, and the distinct exit code is
/// stable. Everything else about the reporter (the handlers' wiring in
/// the desktop entry point) is proven by the packaged-GUI smoke test
/// on the real installed app.
/// </summary>
public sealed class CrashReporterTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    private sealed class FakeClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(2026, 12, 28, 14, 25, 36, 117, TimeSpan.Zero);
    }

    private sealed class FakeDialog : INativeDialog
    {
        public string? Title { get; private set; }

        public string? Body { get; private set; }

        public int Shown { get; private set; }

        public void ShowError(string title, string body)
        {
            Title = title;
            Body = body;
            Shown++;
        }
    }

    private string Dir(params string[] segments)
    {
        var path = Path.Combine(_root, Path.Combine(segments));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void Report_writes_a_redacted_report_with_the_exception_details()
    {
        var dialog = new FakeDialog();
        var stateRoot = Dir("state");
        var reporter = new CrashReporter(
            "EnJiin",
            "0.2.1+build.5",
            [stateRoot],
            dialog,
            new FakeClock());

        var report = reporter.Report(
            new InvalidOperationException(
                "The connection string password=hunter2 was rejected",
                new ArgumentException("inner secret")),
            "App startup");

        Assert.NotNull(report);
        Assert.Equal("EnJiin", reporter.LastReport!.ProductName);
        Assert.Equal("0.2.1+build.5", report.ProductVersion);
        Assert.Equal("App startup", report.Source);
        Assert.Contains("InvalidOperationException", report.Render());
        Assert.Contains("password=[redacted]", report.Render());
        Assert.DoesNotContain("hunter2", report.Render(), StringComparison.Ordinal);
        Assert.Contains("System.ArgumentException", report.Render());
        Assert.EndsWith(
            "crash-reports" + Path.DirectorySeparatorChar + report.FileName,
            reporter.LastReportPath!,
            StringComparison.Ordinal);
        Assert.True(File.Exists(reporter.LastReportPath));
    }

    [Fact]
    public void Report_contains_no_personal_data()
    {
        var dialog = new FakeDialog();
        var reporter = new CrashReporter(
            "EnJiin",
            "0.2.1",
            [Dir("state")],
            dialog,
            new FakeClock());

        var report = reporter.Report(new InvalidOperationException("boom"), "App startup");

        Assert.NotNull(report);
        var rendered = report.Render();
        Assert.DoesNotContain(Environment.UserName, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain(
            Environment.MachineName,
            rendered,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Environment", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Report_falls_back_when_the_preferred_directory_is_unwritable()
    {
        Directory.CreateDirectory(_root);
        var preferred = Path.Combine(_root, "preferred");
        using var _ = File.Create(preferred); // a file where a directory is needed

        var fallback = Dir("fallback");
        var dialog = new FakeDialog();
        var reporter = new CrashReporter(
            "EnJiin",
            "0.2.1",
            [preferred, fallback],
            dialog,
            new FakeClock());

        var report = reporter.Report(new InvalidOperationException("boom"), "App startup");

        Assert.NotNull(report);
        Assert.Contains("fallback", reporter.LastReportPath!, StringComparison.Ordinal);
        Assert.True(File.Exists(reporter.LastReportPath));
    }

    [Fact]
    public void Report_creates_the_crash_reports_directory_when_missing()
    {
        var notYetExisting = Path.Combine(_root, "state", "crash-reports");
        Assert.False(Directory.Exists(notYetExisting));

        var dialog = new FakeDialog();
        var reporter = new CrashReporter(
            "EnJiin",
            "0.2.1",
            [Path.GetDirectoryName(notYetExisting)!],
            dialog,
            new FakeClock());

        Assert.NotNull(reporter.Report(new InvalidOperationException("boom"), "App startup"));

        Assert.Equal(notYetExisting, Path.GetDirectoryName(reporter.LastReportPath));
        Assert.True(File.Exists(reporter.LastReportPath));
    }

    [Fact]
    public void Report_never_throws_when_disk_fails_and_the_dialog_explains()
    {
        var blocked = Path.Combine(_root, "blocked");
        Directory.CreateDirectory(blocked);
        using var lockFile = File.Open(
            Path.Combine(blocked, "crash-reports"),
            FileMode.Create,
            FileAccess.Write,
            FileShare.None); // the crash-reports path becomes a locked file

        var dialog = new FakeDialog();
        var reporter = new CrashReporter(
            "EnJiin",
            "0.2.1",
            [blocked],
            dialog,
            new FakeClock());

        // No candidate directory was usable: no report on disk, but the
        // reporter returns the built report (the dialog then explains)
        // and never throws.
        var built = reporter.Report(new InvalidOperationException("boom"), "App startup");

        Assert.NotNull(built);
        Assert.Null(reporter.LastReportPath);
        Assert.Equal(1, dialog.Shown);
        Assert.Contains("no writable location", dialog.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Report_shows_the_native_dialog_with_the_report_path()
    {
        var dialog = new FakeDialog();
        var stateRoot = Dir("state");
        var reporter = new CrashReporter(
            "EnJiin",
            "0.2.1",
            [stateRoot],
            dialog,
            new FakeClock());

        Assert.NotNull(reporter.Report(new InvalidOperationException("boom"), "App startup"));

        Assert.Equal("EnJiin has stopped", dialog.Title);
        Assert.Contains("crash report was written", dialog.Body, StringComparison.Ordinal);
        Assert.Contains(reporter.LastReportPath!, dialog.Body, StringComparison.Ordinal);
        Assert.Contains("no personal data", dialog.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_crash_exit_code_is_distinct_from_every_documented_code()
    {
        // 0 = healthy, 1 = failed first run / CLI failure (ADR 0012),
        // 70 = crash; the BSD EX_SOFTWARE convention.
        Assert.Equal(70, CrashReporter.CrashExitCode);
    }

    [Fact]
    public void Report_names_the_report_file_after_the_utc_timestamp()
    {
        var dialog = new FakeDialog();
        var reporter = new CrashReporter(
            "EnJiin",
            "0.2.1",
            [Dir("state")],
            dialog,
            new FakeClock());

        Assert.NotNull(reporter.Report(new InvalidOperationException("boom"), "App startup"));

        Assert.Equal("enjiin-crash-20261228-142536-117.txt", reporter.LastReport!.FileName);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A locked file from the failure test outlives the run.
        }
    }
}
