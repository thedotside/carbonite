namespace TheDotSide.Carbonite.Extensibility;

/// <summary>One argument of a parameterized test case, with what is known of its parameter.</summary>
/// <param name="Value">The value given to the test method.</param>
/// <param name="ParameterName">
/// The name of the parameter that receives it, or <see langword="null"/> when the framework does
/// not tell.
/// </param>
/// <param name="IsIgnored">Whether the parameter carries <see cref="IgnoreParametersAttribute"/>.</param>
internal readonly record struct TestArgument(
    object? Value,
    string? ParameterName = null,
    bool IsIgnored = false
);
