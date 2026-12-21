using System.Globalization;
using System.Text;
using TheDotSide.Carbonite.Text;

namespace TheDotSide.Carbonite.Engine;

/// <summary>Reads and writes snapshot files: UTF-8 without BOM, LF, one final line feed.</summary>
internal static class SnapshotFile
{
    private static readonly UTF8Encoding Utf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true
    );

    // Another program can hold a file for a moment: the same tests on another framework, an
    // antivirus, an editor. Windows then refuses to read, replace or delete it.
    private const int Attempts = 40;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(25);

    /// <summary>Returns the normalized content of a snapshot file, or <see langword="null"/> when it does not exist.</summary>
    /// <exception cref="SnapshotException">The file cannot be read, for example without permission.</exception>
    internal static string? ReadNormalized(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                // Every file Carbonite writes ends with a line feed: an empty file is still being
                // created by a parallel test (for example the same tests on another framework).
                if (bytes.Length == 0 && attempt < Attempts)
                {
                    Thread.Sleep(RetryDelay);
                    continue;
                }

                return TextNormalizer.Normalize(Utf8.GetString(bytes));
            }
            catch (Exception exception) when (IsNotFound(exception))
            {
                return null;
            }
            catch (Exception exception) when (IsFileError(exception))
            {
                if (attempt == Attempts)
                {
                    throw new SnapshotException(
                        SnapshotMessages.CannotRead(path, exception.Message),
                        exception
                    );
                }

                Thread.Sleep(RetryDelay);
            }
        }
    }

    /// <summary>Writes <paramref name="content"/> through a temporary file, replacing any existing file.</summary>
    /// <exception cref="SnapshotException">The file cannot be written, for example in a read-only folder.</exception>
    internal static void WriteAtomic(string path, string content)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        // A run killed at the wrong time leaves this file behind: with ".received.", the
        // .gitignore of the received files covers it.
        var temporary = Path.Combine(
            directory,
            string.Create(
                CultureInfo.InvariantCulture,
                $".carbonite-{Guid.NewGuid():N}.received.tmp"
            )
        );
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(temporary, TextNormalizer.Normalize(content) + "\n", Utf8);
            RetryWhileHeld(() => File.Move(temporary, path, overwrite: true));
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            DeleteQuietly(temporary);
            // The temporary name means nothing to the reader of the message.
            var reason = exception.Message.Replace(temporary, path, StringComparison.Ordinal);
            throw new SnapshotException(SnapshotMessages.CannotWrite(path, reason), exception);
        }
    }

    /// <summary>
    /// Creates the file only if it does not exist yet. Returns <see langword="false"/> and leaves
    /// the existing file untouched when another test created it first.
    /// </summary>
    /// <exception cref="SnapshotException">The file cannot be created, for example in a read-only folder.</exception>
    internal static bool TryCreateNew(string path, string content)
    {
        // FileMode.CreateNew is the only creation that is atomic everywhere (O_EXCL, CREATE_NEW).
        // File.Move(overwrite: false) checks then renames on macOS and Linux, so two tests could
        // both "create" the same snapshot. FileShare.None keeps readers out until it is complete.
        var bytes = Utf8.GetBytes(TextNormalizer.Normalize(content) + "\n");
        return TryCreateNew(path, stream => stream.Write(bytes));
    }

    // Takes the writing apart, so that a test can make it fail like a full disk.
    internal static bool TryCreateNew(string path, Action<Stream> write)
    {
        var created = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using var stream = new FileStream(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None
            );
            created = true;
            write(stream);
            return true;
        }
        catch (IOException) when (!created && File.Exists(path))
        {
            return false;
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            if (created)
            {
                // An incomplete file would pass for the snapshot of another test.
                DeleteQuietly(path);
            }

            throw new SnapshotException(
                SnapshotMessages.CannotWrite(path, exception.Message),
                exception
            );
        }
    }

    /// <summary>Deletes the file when it exists.</summary>
    /// <exception cref="SnapshotException">The file cannot be deleted, for example because it is open.</exception>
    internal static void DeleteIfExists(string path)
    {
        try
        {
            RetryWhileHeld(() => File.Delete(path));
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing to delete.
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            throw new SnapshotException(
                SnapshotMessages.CannotDelete(path, exception.Message),
                exception
            );
        }
    }

    /// <summary>Tidies up a file that no result depends on: a failure to delete it is ignored.</summary>
    internal static void DeleteQuietly(string path)
    {
        try
        {
            DeleteIfExists(path);
        }
        catch (SnapshotException)
        {
            // The result of the test matters more than a leftover file.
        }
    }

    private static void RetryWhileHeld(Action operation)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                operation();
                return;
            }
            catch (Exception exception)
                when (attempt < Attempts && IsFileError(exception) && !IsNotFound(exception))
            {
                Thread.Sleep(RetryDelay);
            }
        }
    }

    // Windows reports a file in use with either exception, depending on the operation.
    private static bool IsFileError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException;

    private static bool IsNotFound(Exception exception) =>
        exception is FileNotFoundException or DirectoryNotFoundException;
}
