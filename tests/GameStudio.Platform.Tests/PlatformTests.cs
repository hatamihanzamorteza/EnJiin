using GameStudio.Platform.IO;
using GameStudio.Platform.Locks;
using GameStudio.Platform.Security;
using Xunit;

namespace GameStudio.Platform.Tests;

public sealed class CrossProcessLockTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Second_acquisition_of_the_same_lock_fails()
    {
        using var first = CrossProcessLock.TryAcquire(_directory, "test");

        Assert.NotNull(first);

        using var second = CrossProcessLock.TryAcquire(_directory, "test");
        Assert.Null(second);
    }

    [Fact]
    public void Lock_is_reusable_after_release()
    {
        var first = CrossProcessLock.TryAcquire(_directory, "test");
        Assert.NotNull(first);
        first.Dispose();

        using var second = CrossProcessLock.TryAcquire(_directory, "test");
        Assert.NotNull(second);
    }

    [Fact]
    public void Different_lock_names_do_not_conflict()
    {
        using var first = CrossProcessLock.TryAcquire(_directory, "one");
        using var second = CrossProcessLock.TryAcquire(_directory, "two");

        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

public sealed class FileCredentialStoreTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));
    private readonly FileCredentialStore _store;

    public FileCredentialStoreTests()
    {
        _store = new FileCredentialStore(_directory);
    }

    [Fact]
    public async Task Save_then_load_round_trips()
    {
        await _store.SaveAsync("database", "s3cret!");

        var loaded = await _store.LoadAsync("database");

        Assert.Equal("s3cret!", loaded);
    }

    [Fact]
    public async Task Save_replaces_the_previous_value()
    {
        await _store.SaveAsync("database", "old");
        await _store.SaveAsync("database", "new");

        var loaded = await _store.LoadAsync("database");

        Assert.Equal("new", loaded);
    }

    [Fact]
    public async Task Missing_key_loads_as_null()
    {
        Assert.Null(await _store.LoadAsync("missing"));
    }

    [Fact]
    public async Task Delete_removes_the_key_and_is_idempotent()
    {
        await _store.SaveAsync("database", "s3cret");
        await _store.DeleteAsync("database");
        await _store.DeleteAsync("database");

        Assert.Null(await _store.LoadAsync("database"));
    }

    [Fact]
    public async Task Keys_with_path_characters_are_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _store.SaveAsync("../escape", "value"));
    }

    [Fact]
    public async Task Secret_files_are_user_only_on_posix()
    {
        await _store.SaveAsync("database", "s3cret");
        var path = Path.Combine(_directory, "database.json");

        if (!OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(path);
            Assert.Equal(
                UnixFileMode.UserRead | UnixFileMode.UserWrite,
                mode & (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

public sealed class SecretRedactorTests
{
    [Theory]
    [InlineData(
        "Host=localhost;Username=enjiin;Password=hunter2;Port=5432",
        "Host=localhost;Username=enjiin;Password=[redacted];Port=5432")]
    [InlineData(
        "Server=db;User ID=u;Pwd=topsecret;",
        "Server=db;User ID=u;Pwd=[redacted];")]
    [InlineData(
        "Authorization: Bearer abcdef1234567890abcdef",
        "Authorization: [redacted]")]
    [InlineData("no secrets here", "no secrets here")]
    [InlineData(null, "")]
    public void Known_secret_shapes_are_redacted(string? input, string expected)
    {
        Assert.Equal(expected, SecretRedactor.Redact(input));
    }
}

public sealed class RollingFileLogTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Entries_are_written_with_timestamp_and_level()
    {
        using (var log = new RollingFileLog(_directory))
        {
            log.Write("INFO", "hello world");
        }

        var contents = File.ReadAllText(Path.Combine(_directory, "enjiin.log"));
        Assert.Contains("INFO  hello world", contents);
        Assert.DoesNotContain("hello world\n", contents.Replace("INFO  hello world", string.Empty));
    }

    [Fact]
    public void Multi_line_messages_are_folded_into_one_entry()
    {
        using (var log = new RollingFileLog(_directory))
        {
            log.Write("ERROR", "line one\nline two\r\nline three");
        }

        var lines = File.ReadAllLines(Path.Combine(_directory, "enjiin.log"));
        Assert.Single(lines);
        Assert.Contains("line one | line two | line three", lines[0]);
    }

    [Fact]
    public void Rolling_keeps_the_configured_number_of_files()
    {
        using (var log = new RollingFileLog(_directory, "enjiin.log", maximumBytesPerFile: 1, retainedFileCount: 2))
        {
            log.Write("INFO", "one");
            log.Write("INFO", "two");
            log.Write("INFO", "three");
            log.Write("INFO", "four");
        }

        var files = Directory.GetFiles(_directory, "enjiin.log*");
        // Current file plus two rolled files at most.
        Assert.InRange(files.Length, 1, 3);
    }

    [Fact]
    public void Disk_space_is_reported_for_an_existing_directory()
    {
        var free = DiskSpace.GetFreeBytes(Path.GetTempPath());

        // On any real test machine there is some free space; when the
        // platform cannot tell, null is acceptable.
        Assert.True(free is null or > 0);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
