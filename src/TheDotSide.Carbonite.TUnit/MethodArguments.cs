using System.Reflection;
using TheDotSide.Carbonite.Extensibility;
using TUnit.Core;

namespace TheDotSide.Carbonite.TUnit;

/// <summary>Gives the arguments of a test case their parameters, which TUnit lists separately.</summary>
internal static class MethodArguments
{
    /// <summary>
    /// Pairs both lists in order. They do not always have the same length: TUnit injects a
    /// <see cref="CancellationToken"/> that is not an argument, a parameter can keep its default
    /// value, and a <c>params</c> array (or, with TUnit 1.40, a tuple) receives several arguments.
    /// </summary>
    internal static IReadOnlyList<TestArgument> Pair(
        IReadOnlyList<object?> arguments,
        IReadOnlyList<ParameterMetadata> parameters
    )
    {
        var paired = new TestArgument[arguments.Count];
        ParameterMetadata? parameter = null;
        var next = 0;
        for (var index = 0; index < paired.Length; index++)
        {
            while (next < parameters.Count && IsInjected(parameters[next], arguments[index]))
            {
                next++;
            }

            // Without a parameter left, the argument goes with the previous one.
            if (next < parameters.Count)
            {
                parameter = parameters[next++];
            }

            paired[index] = new TestArgument(
                arguments[index],
                parameter?.Name,
                parameter?.ReflectionInfo.IsDefined(typeof(IgnoreParametersAttribute)) == true
            );
        }

        return paired;
    }

    private static bool IsInjected(ParameterMetadata parameter, object? argument) =>
        parameter.Type == typeof(CancellationToken) && argument is not CancellationToken;
}
