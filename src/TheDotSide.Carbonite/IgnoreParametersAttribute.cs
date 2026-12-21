namespace TheDotSide.Carbonite;

/// <summary>
/// Leaves the argument of this parameter out of the snapshot name, like
/// <see cref="SnapshotOptions.IgnoreParameters"/> does by name: the test cases that differ only by
/// this argument share one snapshot, and must give the same value.
/// </summary>
/// <remarks>
/// Goes on a parameter of the test method. It needs an adapter such as TheDotSide.Carbonite.TUnit:
/// with the core package alone, the arguments of a test never name its snapshots.
/// </remarks>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class IgnoreParametersAttribute : Attribute;
