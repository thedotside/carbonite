namespace TheDotSide.Carbonite.TUnit.Tests;

/// <summary>The defaults of the whole run, like a team writes them.</summary>
public static class SnapshotSetup
{
    // Only one test has a parameter with this name: the others keep the built-in defaults.
    [Before(Assembly)]
    public static void Configure() =>
        SnapshotDefaults.Configure(options => options.IgnoreParameters("ignoredByDefault"));
}
