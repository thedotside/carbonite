using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using TheDotSide.Carbonite.Engine;
using TheDotSide.Carbonite.Tests.Support;
using TUnit.Core.Enums;

namespace TheDotSide.Carbonite.Tests.Engine;

public class SnapshotFileTests
{
    [Test]
    public async Task ReadNormalized_returns_null_for_a_missing_file()
    {
        using var temp = new TempDirectory();

        await Assert.That(SnapshotFile.ReadNormalized(temp.Combine("missing.txt"))).IsNull();
    }

    [Test]
    public async Task ReadNormalized_ignores_a_bom_and_windows_line_endings()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("windows.verified.txt");
        await File.WriteAllBytesAsync(
            path,
            [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("é\r\nb\r\n")]
        );

        await Assert.That(SnapshotFile.ReadNormalized(path)).IsEqualTo("é\nb");
    }

    [Test]
    public async Task ReadNormalized_waits_for_a_file_that_is_still_being_created()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("creating.verified.txt");
        await File.WriteAllTextAsync(path, "");
        var writer = AfterAMoment(() => File.WriteAllText(path, "done\n"));

        var content = SnapshotFile.ReadNormalized(path);

        await writer;
        await Assert.That(content).IsEqualTo("done");
    }

    [Test]
    public async Task ReadNormalized_waits_for_a_file_that_another_program_holds()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("held.verified.txt");
        await File.WriteAllTextAsync(path, "done\n");
        var release = HoldForAMoment(path);

        var content = SnapshotFile.ReadNormalized(path);

        await release;
        await Assert.That(content).IsEqualTo("done");
    }

    [Test]
    public async Task Explains_a_file_that_cannot_be_read()
    {
        // No system reads a directory as a file.
        using var temp = new TempDirectory();
        var path = temp.Combine("blocked.verified.txt");
        Directory.CreateDirectory(path);

        var exception = Assert.Throws<SnapshotException>(() => SnapshotFile.ReadNormalized(path));

        await Assert.That(exception.Message).Contains($"Carbonite cannot read {path}: ");
        await Assert.That(exception.Message).Contains("run the tests again");
        await Assert.That(exception.InnerException).IsNotNull();
    }

    [Test]
    public async Task WriteAtomic_writes_utf8_without_bom_with_one_final_line_feed()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("__snapshots__", "nested", "value.verified.txt");

        SnapshotFile.WriteAtomic(path, "café\nb");

        var bytes = await File.ReadAllBytesAsync(path);
        await Assert.That(bytes).IsEquivalentTo(Encoding.UTF8.GetBytes("café\nb\n"));
    }

    [Test]
    public async Task WriteAtomic_replaces_an_existing_file_and_leaves_no_temporary_file()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("value.verified.txt");
        SnapshotFile.WriteAtomic(path, "old");

        SnapshotFile.WriteAtomic(path, "new");

        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("new\n");
        await Assert.That(Directory.GetFiles(temp.Path)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task WriteAtomic_waits_for_a_program_that_reads_the_file()
    {
        // Two target frameworks update one snapshot. Only Windows refuses to replace an open file.
        using var temp = new TempDirectory();
        var path = temp.Combine("read.verified.txt");
        await File.WriteAllTextAsync(path, "old\n");
        var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = AfterAMoment(reader.Dispose);

        SnapshotFile.WriteAtomic(path, "new");

        await release;
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("new\n");
    }

    [Test]
    public async Task WriteAtomic_tries_again_while_something_blocks_the_file()
    {
        // A directory with the name of the file blocks the replacement on every system.
        using var temp = new TempDirectory();
        var path = temp.Combine("blocked.verified.txt");
        Directory.CreateDirectory(path);
        var release = AfterAMoment(() => Directory.Delete(path));

        SnapshotFile.WriteAtomic(path, "new");

        await release;
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("new\n");
        await Assert.That(Directory.GetFiles(temp.Path)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Explains_a_file_that_cannot_be_written()
    {
        using var temp = new TempDirectory();
        var folder = temp.Combine("__snapshots__");
        await File.WriteAllTextAsync(folder, "a file instead of the folder");
        var path = Path.Combine(folder, "value.verified.txt");

        var created = Assert.Throws<SnapshotException>(() => SnapshotFile.TryCreateNew(path, "x"));
        var written = Assert.Throws<SnapshotException>(() => SnapshotFile.WriteAtomic(path, "x"));

        foreach (var exception in new[] { created, written })
        {
            await Assert.That(exception.Message).Contains($"Carbonite cannot write {path}: ");
            await Assert.That(exception.Message).Contains("run the tests again");
            await Assert.That(exception.InnerException).IsAssignableTo<IOException>();
        }
    }

    [Test]
    [ExcludeOn(OS.Windows)]
    [UnsupportedOSPlatform("windows")]
    public async Task Never_mentions_the_temporary_file()
    {
        // The reader of the message looks for the snapshot, not for .carbonite-….tmp.
        Skip.When(Environment.IsPrivilegedProcess, "root writes in a read-only folder");
        using var temp = new TempDirectory();
        var path = temp.Combine("read-only.received.txt");
        var mode = File.GetUnixFileMode(temp.Path);
        File.SetUnixFileMode(temp.Path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var exception = Assert.Throws<SnapshotException>(() =>
                SnapshotFile.WriteAtomic(path, "x")
            );

            await Assert.That(exception.Message).Contains($"Access to the path '{path}' is denied");
            await Assert.That(exception.Message).DoesNotContain(".tmp");
            // A run killed at the wrong time leaves it behind: Git ignores *.received.* files.
            await Assert.That(exception.InnerException!.Message).Contains(".received.");
        }
        finally
        {
            File.SetUnixFileMode(temp.Path, mode);
        }
    }

    [Test]
    public async Task Leaves_no_temporary_file_behind_a_failure()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("blocked.verified.txt");
        Directory.CreateDirectory(path);

        Assert.Throws<SnapshotException>(() => SnapshotFile.WriteAtomic(path, "x"));

        await Assert.That(Directory.GetFiles(temp.Path)).IsEmpty();
    }

    [Test]
    public async Task TryCreateNew_keeps_the_existing_file()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("value.verified.txt");
        await Assert.That(SnapshotFile.TryCreateNew(path, "first")).IsTrue();

        var created = SnapshotFile.TryCreateNew(path, "second");

        await Assert.That(created).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("first\n");
        await Assert.That(Directory.GetFiles(temp.Path)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task TryCreateNew_leaves_no_empty_file_behind_a_failure()
    {
        // A full disk accepts a new file, then refuses its content. An empty snapshot would pass
        // for the file of another test, and the message would not tell the reason.
        using var temp = new TempDirectory();
        var path = temp.Combine("value.verified.txt");

        var exception = Assert.Throws<SnapshotException>(() =>
            SnapshotFile.TryCreateNew(path, _ => throw new IOException("The disk is full."))
        );

        await Assert.That(exception.Message).Contains("cannot write").And.Contains("disk is full");
        await Assert.That(File.Exists(path)).IsFalse();
    }

    [Test]
    public async Task TryCreateNew_from_many_threads_creates_exactly_one_file()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("race.verified.txt");

        var results = await Task.WhenAll(
            Enumerable
                .Range(0, 16)
                .Select(i => Task.Run(() => SnapshotFile.TryCreateNew(path, $"value {i}")))
        );

        await Assert.That(results.Count(created => created)).IsEqualTo(1);
        await Assert.That(Directory.GetFiles(temp.Path)).Count().IsEqualTo(1);
    }

    [Test]
    public async Task DeleteIfExists_accepts_a_missing_file()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("value.received.txt");
        SnapshotFile.DeleteIfExists(path);
        await File.WriteAllTextAsync(path, "x");

        SnapshotFile.DeleteIfExists(path);

        await Assert.That(File.Exists(path)).IsFalse();
    }

    [Test]
    public async Task DeleteIfExists_accepts_a_missing_folder()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("__snapshots__", "value.received.txt");
        var watch = Stopwatch.StartNew();

        SnapshotFile.DeleteIfExists(path);

        // Nothing to wait for: a missing file is not a file in use, tried again for one second.
        await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromMilliseconds(900));
    }

    [Test]
    public async Task Explains_a_file_that_cannot_be_deleted()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("blocked.verified.txt");
        Directory.CreateDirectory(path);

        var exception = Assert.Throws<SnapshotException>(() => SnapshotFile.DeleteIfExists(path));

        await Assert.That(exception.Message).Contains($"Carbonite cannot delete {path}: ");
        await Assert.That(exception.Message).Contains("delete it yourself");
        await Assert.That(exception.InnerException).IsNotNull();
    }

    [Test]
    public async Task DeleteIfExists_tries_again_while_something_blocks_the_file()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("blocked.received.txt");
        Directory.CreateDirectory(path);
        var release = AfterAMoment(() => Directory.Delete(path));

        SnapshotFile.DeleteIfExists(path);

        await release;
        await Assert.That(Path.Exists(path)).IsFalse();
    }

    // An antivirus, an editor or the same tests on another framework can hold a file for a moment.
    private static Task HoldForAMoment(string path) =>
        OperatingSystem.IsWindows() ? LockForAMoment(path) : ForbidForAMoment(path);

    private static Task LockForAMoment(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        return AfterAMoment(stream.Dispose);
    }

    // Other systems have no such lock: take the permissions of the file away instead.
    [UnsupportedOSPlatform("windows")]
    private static Task ForbidForAMoment(string path)
    {
        var mode = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
        return AfterAMoment(() => File.SetUnixFileMode(path, mode));
    }

    // On its own thread: tests that wait keep the threads of the pool busy, up to all of them.
    private static Task AfterAMoment(Action action) =>
        Task.Factory.StartNew(
            () =>
            {
                Thread.Sleep(100);
                action();
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );
}
