using System.Reflection;
using System.Reflection.Emit;
using TheDotSide.Carbonite.Naming;
using TheDotSide.Carbonite.Tests.Support;

namespace TheDotSide.Carbonite.Tests.Naming;

public class SourcePathResolverTests
{
    private static readonly string Work = Path.Combine(Path.GetTempPath(), "work", "repo");

    private static SourcePathResolver Resolver(string[] existingFiles, params string[] projects)
    {
        var files = new HashSet<string>(existingFiles, StringComparer.Ordinal);
        return new SourcePathResolver(files.Contains, () => projects);
    }

    [Test]
    public async Task Returns_an_existing_path_unchanged()
    {
        var file = Path.Combine(Work, "tests", "BarTests.cs");

        await Assert.That(Resolver([file]).Resolve(file, null)).IsEqualTo(file);
    }

    [Test]
    [Arguments("/_/tests/Foo/BarTests.cs")]
    [Arguments("/_/tests\\Foo\\BarTests.cs")]
    [Arguments("/_1/Foo/BarTests.cs")]
    public async Task Maps_a_deterministic_build_path_back_under_the_project_directory(
        string mapped
    )
    {
        var project = Path.Combine(Work, "tests", "Foo");
        var file = Path.Combine(project, "BarTests.cs");

        await Assert.That(Resolver([file], project).Resolve(mapped, null)).IsEqualTo(file);
    }

    [Test]
    public async Task Prefers_the_longest_matching_path()
    {
        var project = Path.Combine(Work, "tests", "Foo");
        var nested = Path.Combine(project, "Sub", "BarTests.cs");
        var other = Path.Combine(project, "BarTests.cs");

        await Assert
            .That(Resolver([nested, other], project).Resolve("/_/tests/Foo/Sub/BarTests.cs", null))
            .IsEqualTo(nested);
    }

    [Test]
    [Arguments("/_/tests/Shared/BarTests.cs")]
    [Arguments("/app/tests/Shared/BarTests.cs")]
    public async Task Prefers_the_linked_file_to_a_file_of_the_project_with_the_same_name(
        string mapped
    )
    {
        var project = Path.Combine(Work, "tests", "Foo");
        var linked = Path.Combine(Work, "tests", "Shared", "BarTests.cs");
        var sameName = Path.Combine(project, "BarTests.cs");

        await Assert
            .That(Resolver([sameName, linked], project).Resolve(mapped, null))
            .IsEqualTo(linked);
    }

    [Test]
    public async Task Refuses_another_file_with_the_same_name()
    {
        // The snapshots of another test class could match by accident: an error is better.
        var project = Path.Combine(Work, "tests", "Foo");
        string[] sameName =
        [
            Path.Combine(project, "BarTests.cs"),
            Path.Combine(project, "Shared", "BarTests.cs"),
            Path.Combine(Work, "BarTests.cs"),
        ];

        var exception = Assert.Throws<SnapshotException>(() =>
            Resolver(sameName, project).Resolve("/_/tests/Shared/BarTests.cs", null)
        );

        await Assert.That(exception.Message).Contains("/_/tests/Shared/BarTests.cs");
    }

    [Test]
    [Arguments("/_/BarTests.cs")]
    [Arguments("/app/BarTests.cs")]
    public async Task Finds_a_linked_file_at_the_root_of_the_repository(string mapped)
    {
        var project = Path.Combine(Work, "tests", "Foo");
        var file = Path.Combine(Work, "BarTests.cs");

        var resolved = Resolver([file], project).Resolve(mapped, null);

        await Assert.That(resolved).IsEqualTo(file);
    }

    [Test]
    [Arguments("/_/BarTests.cs")]
    [Arguments("/_/Sub/BarTests.cs")]
    public async Task Starts_at_the_root_of_the_repository(string mapped)
    {
        // The same relative path can also exist under the project and its other parents.
        var project = Path.Combine(Work, "tests", "Foo");
        var relative = Path.Combine(mapped.Split('/')[2..]);
        var file = Path.Combine(Work, relative);
        string[] existing =
        [
            Path.Combine(project, relative),
            Path.Combine(Work, "tests", relative),
            file,
            Path.Combine(Work, ".git"),
        ];

        await Assert.That(Resolver(existing, project).Resolve(mapped, null)).IsEqualTo(file);
    }

    [Test]
    public async Task Starts_at_the_nearest_repository_in_a_submodule()
    {
        var submodule = Path.Combine(Work, "external", "library");
        var file = Path.Combine(submodule, "tests", "BarTests.cs");
        string[] existing =
        [
            Path.Combine(Work, "tests", "BarTests.cs"),
            Path.Combine(Work, ".git"),
            file,
            Path.Combine(submodule, ".git"),
        ];

        var resolved = Resolver(existing, Path.Combine(submodule, "tests", "Foo"))
            .Resolve("/_/tests/BarTests.cs", null);

        await Assert.That(resolved).IsEqualTo(file);
    }

    [Test]
    [Arguments("/app/BarTests.cs")]
    [Arguments("/build/agent/7/BarTests.cs")]
    [Arguments("C:\\build\\BarTests.cs")]
    public async Task Finds_a_file_of_the_project_under_a_custom_path_map(string mapped)
    {
        // <PathMap>$(MSBuildProjectDirectory)=/build/agent/7</PathMap>: the root can have any depth.
        var project = Path.Combine(Work, "tests", "Foo");
        var file = Path.Combine(project, "BarTests.cs");
        var parent = Path.Combine(Work, "tests", "BarTests.cs");

        await Assert.That(Resolver([file, parent], project).Resolve(mapped, null)).IsEqualTo(file);
    }

    [Test]
    public async Task Refuses_a_bare_file_name_outside_the_project()
    {
        // Under a deep custom root, only the project directory makes BarTests.cs the test file.
        var project = Path.Combine(Work, "tests", "Foo");
        var sameName = Path.Combine(Work, "tests", "BarTests.cs");

        var exception = Assert.Throws<SnapshotException>(() =>
            Resolver([sameName], project).Resolve("/build/agent/7/BarTests.cs", null)
        );

        await Assert.That(exception.Message).Contains("/build/agent/7/BarTests.cs");
    }

    [Test]
    public async Task Looks_into_every_project_before_it_shortens_the_path()
    {
        var library = Path.Combine(Work, "tests", "Library");
        var project = Path.Combine(Work, "tests", "Foo");
        var file = Path.Combine(project, "Sub", "BarTests.cs");
        var sameName = Path.Combine(library, "BarTests.cs");

        await Assert
            .That(
                Resolver([sameName, file], library, project).Resolve("/app/Sub/BarTests.cs", null)
            )
            .IsEqualTo(file);
    }

    [Test]
    public async Task Explains_how_to_fix_an_unresolvable_path()
    {
        var exception = Assert.Throws<SnapshotException>(() =>
            Resolver([], Path.Combine(Work, "tests")).Resolve("/_/tests/Missing.cs", null)
        );
        var empty = Assert.Throws<SnapshotException>(() => Resolver([]).Resolve("", null));

        await Assert.That(exception.Message).Contains("/_/tests/Missing.cs");
        await Assert.That(exception.Message).Contains("ContinuousIntegrationBuild");
        await Assert.That(empty.Message).Contains("source file");
    }

    [Test]
    public async Task The_build_targets_record_the_test_project_directory()
    {
        var directories = SourcePathResolver
            .ProjectDirectoriesOf(typeof(SourcePathResolverTests).Assembly)
            .ToList();

        await Assert.That(directories).Count().IsEqualTo(1);
        await Assert.That(Path.GetFileName(directories[0])).IsEqualTo("TheDotSide.Carbonite.Tests");
    }

    [Test]
    public async Task The_default_resolver_recognizes_a_cloned_repository()
    {
        // .git is a folder in a clone, and a file in a worktree or a submodule.
        using var temp = new TempDirectory();
        var name = $"{Guid.NewGuid():N}.cs";
        var project = temp.Combine("tests", "Foo");
        Directory.CreateDirectory(temp.Combine(".git"));
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(temp.Combine(name), "");
        await File.WriteAllTextAsync(Path.Combine(project, name), "");

        var resolved = SourcePathResolver.Default.Resolve($"/_/{name}", AssemblyBuiltIn(project));

        await Assert.That(resolved).IsEqualTo(temp.Combine(name));
    }

    [Test]
    public async Task The_default_resolver_finds_this_file_from_a_deterministic_path()
    {
        var mapped = "/_/tests/TheDotSide.Carbonite.Tests/Naming/SourcePathResolverTests.cs";

        var resolved = SourcePathResolver.Default.Resolve(mapped, null);

        await Assert.That(File.Exists(resolved)).IsTrue();
        await Assert.That(resolved).EndsWith(Path.Combine("Naming", "SourcePathResolverTests.cs"));
    }

    // What the build targets of the package write into a test assembly.
    private static AssemblyBuilder AssemblyBuiltIn(string projectDirectory)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("Tests"),
            AssemblyBuilderAccess.Run
        );
        assembly.SetCustomAttribute(
            new CustomAttributeBuilder(
                typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!,
                [SourcePathResolver.ProjectDirectoryKey, projectDirectory]
            )
        );
        return assembly;
    }
}
