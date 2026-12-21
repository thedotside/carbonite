using System.Collections.Concurrent;
using System.Reflection;

namespace TheDotSide.Carbonite.Naming;

/// <summary>
/// Finds the test source file on disk, including when a deterministic build rewrote its path
/// to <c>/_/…</c>: the path is then searched under the recorded project directories.
/// </summary>
internal sealed class SourcePathResolver
{
    internal const string ProjectDirectoryKey = "TheDotSide.Carbonite.ProjectDirectory";

    private static readonly char[] Separators = ['/', '\\'];

    private readonly Func<string, bool> _pathExists;
    private readonly Func<IEnumerable<string>> _projectDirectories;
    private readonly ConcurrentDictionary<string, string> _resolved = new(StringComparer.Ordinal);

    internal SourcePathResolver(
        Func<string, bool> pathExists,
        Func<IEnumerable<string>> projectDirectories
    )
    {
        _pathExists = pathExists;
        _projectDirectories = projectDirectories;
    }

    internal static SourcePathResolver Default { get; } =
        new(Path.Exists, LoadedProjectDirectories);

    internal string Resolve(string sourceFilePath, Assembly? testAssembly)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath))
        {
            throw new SnapshotException(
                "Carbonite needs the path of the test source file to find its __snapshots__ folder, and none was provided. Call Snapshot.Match directly from C# test code."
            );
        }

        if (_pathExists(sourceFilePath))
        {
            return sourceFilePath;
        }

        return _resolved.TryGetValue(sourceFilePath, out var known)
            ? known
            : _resolved.GetOrAdd(sourceFilePath, Search(sourceFilePath, testAssembly));
    }

    /// <summary>The project directories recorded in an assembly by the Carbonite build targets.</summary>
    internal static IEnumerable<string> ProjectDirectoriesOf(Assembly assembly)
    {
        try
        {
            return
            [
                .. assembly
                    .GetCustomAttributes<AssemblyMetadataAttribute>()
                    .Where(attribute =>
                        string.Equals(attribute.Key, ProjectDirectoryKey, StringComparison.Ordinal)
                        && !string.IsNullOrEmpty(attribute.Value)
                    )
                    .Select(attribute => attribute.Value!),
            ];
        }
        catch (Exception exception)
            when (exception is TypeLoadException or FileNotFoundException or FileLoadException)
        {
            return [];
        }
    }

    private static IEnumerable<string> LoadedProjectDirectories() =>
        AppDomain
            .CurrentDomain.GetAssemblies()
            .Where(assembly => !assembly.IsDynamic)
            .SelectMany(ProjectDirectoriesOf);

    private string Search(string sourceFilePath, Assembly? testAssembly)
    {
        var segments = sourceFilePath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var projects = (testAssembly is null ? [] : ProjectDirectoriesOf(testAssembly))
            .Concat(_projectDirectories())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var parents = projects.SelectMany(SelfAndParents);
        var file =
            segments is [var root, _, ..] && IsSourceRoot(root)
                ? FindUnderSourceRoot(parents, segments[1..])
                : FindUnderCustomRoot(projects, parents, segments);

        return file
            ?? throw new SnapshotException(
                $"Carbonite cannot find the test source file '{sourceFilePath}', which tells it where the __snapshots__ folder is.\n"
                    + "This happens when the tests were compiled with deterministic paths (ContinuousIntegrationBuild=true) and Carbonite does not know the project directory, or when compiled tests run on a machine without their sources.\n"
                    + "Run the tests from the source checkout, and make sure the test project references TheDotSide.Carbonite (directly or through TheDotSide.Carbonite.TUnit) so that its build records the project directory."
            );
    }

    // What follows /_/ is the exact path in the repository of the project: the nearest folder with
    // .git comes first (the sort is stable). Nothing shorter is the test file, only another file
    // with the same name and other snapshots.
    private string? FindUnderSourceRoot(IEnumerable<string> parents, string[] path) =>
        Find(
            parents.OrderByDescending(directory => _pathExists(Path.Combine(directory, ".git"))),
            path
        );

    // The root comes from a PathMap of the project and can have any depth: the longest end of the
    // path wins, because a shorter one can belong to another file with the same name.
    private string? FindUnderCustomRoot(
        IReadOnlyCollection<string> projects,
        IEnumerable<string> parents,
        string[] segments
    )
    {
        for (var length = segments.Length; length > 0; length--)
        {
            // A bare file name is too little to pick a file outside the project, unless it was
            // directly under the root.
            var isTooLittle = length == 1 && segments.Length != 2;
            if (Find(isTooLittle ? projects : parents, segments[^length..]) is { } file)
            {
                return file;
            }
        }

        return null;
    }

    private string? Find(IEnumerable<string> directories, string[] path) =>
        directories
            .Select(directory => Path.Combine([directory, .. path]))
            .FirstOrDefault(_pathExists);

    // The .NET SDK maps the repository (and its submodules) to /_/, and any other source root, such
    // as the folder of the NuGet packages, to /_1/, /_2/…
    private static bool IsSourceRoot(string segment) =>
        segment is ['_', .. var number] && number.All(char.IsAsciiDigit);

    private static IEnumerable<string> SelfAndParents(string directory)
    {
        for (
            var current = directory;
            !string.IsNullOrEmpty(current);
            current = Path.GetDirectoryName(current)
        )
        {
            yield return current;
        }
    }
}
