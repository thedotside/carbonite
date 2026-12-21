using TheDotSide.Carbonite.Extensibility;
using TUnit.Assertions.Enums;

namespace TheDotSide.Carbonite.TUnit.Tests;

/// <summary>
/// TUnit does not say which parameter received an argument. These cases are the shapes seen with
/// the real framework: 1.40.0 (the floor of the adapter), the version that these tests use, and
/// 1.95.9, checked by hand.
/// </summary>
public class MethodArgumentsTests
{
    private static IReadOnlyList<TestArgument> Current() =>
        new TUnitTestContextProvider().GetCurrent()!.MethodArguments;

    private static ParameterMetadata[] Parameters() =>
        TestContext.Current!.Metadata.TestDetails.MethodMetadata.Parameters;

    [Test]
    [Arguments("FR", 3)]
    public async Task Gives_each_argument_its_parameter(
        string country,
        [IgnoreParameters] int attempts
    )
    {
        await Assert
            .That(Current())
            .IsEquivalentTo(
                [
                    new TestArgument(country, nameof(country)),
                    new TestArgument(attempts, nameof(attempts), IsIgnored: true),
                ],
                CollectionOrdering.Matching
            );
    }

    [Test]
    [Timeout(30_000)]
    [Arguments("FR", 3)]
    public async Task Skips_the_token_that_tunit_injects(
        string country,
        [IgnoreParameters] int attempts,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        TestArgument[] expected =
        [
            new TestArgument(country, nameof(country)),
            new TestArgument(attempts, nameof(attempts), IsIgnored: true),
        ];
        var parameters = Parameters();

        await Assert.That(Current()).IsEquivalentTo(expected, CollectionOrdering.Matching);
        // The analyzers of TUnit want the token last, but a project can turn them off.
        await Assert
            .That(
                MethodArguments.Pair(
                    [country, attempts],
                    [parameters[2], parameters[0], parameters[1]]
                )
            )
            .IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    [Timeout(30_000)]
    [Arguments(3)]
    public async Task Keeps_a_token_that_comes_from_a_data_source(
        [IgnoreParameters] int attempts,
        CancellationToken token
    )
    {
        // TUnit 1.40.0 takes a token from a data source; its analyzers refuse it since.
        var parameters = Parameters();

        await Assert
            .That(MethodArguments.Pair([token, attempts], [parameters[1], parameters[0]]))
            .IsEquivalentTo(
                [
                    new TestArgument(token, nameof(token)),
                    new TestArgument(attempts, nameof(attempts), IsIgnored: true),
                ],
                CollectionOrdering.Matching
            );
    }

    [Test]
    [Arguments("FR", 1, 2)]
    public async Task Gives_a_params_array_every_value_that_it_receives(
        string country,
        [IgnoreParameters] params int[] attempts
    )
    {
        await Assert
            .That(Current())
            .IsEquivalentTo(
                [
                    new TestArgument(country, nameof(country)),
                    new TestArgument(attempts[0], nameof(attempts), IsIgnored: true),
                    new TestArgument(attempts[1], nameof(attempts), IsIgnored: true),
                ],
                CollectionOrdering.Matching
            );
    }

    [Test]
    [Arguments("FR")]
    public async Task Accepts_a_parameter_that_keeps_its_default_value(
        string country,
        [IgnoreParameters] int attempts = 3
    )
    {
        await Assert.That(attempts).IsEqualTo(3);
        await Assert
            .That(Current())
            .IsEquivalentTo(
                [new TestArgument(country, nameof(country))],
                CollectionOrdering.Matching
            );
    }

    [Test]
    [Timeout(30_000)]
    [MethodDataSource(nameof(Prices))]
    public async Task Gives_a_tuple_the_values_that_tunit_1_40_unpacks(
        [IgnoreParameters] (decimal Amount, string Currency) price,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        // Later versions give the tuple as one argument; TUnit 1.40.0 gives its two values.
        await Assert
            .That(MethodArguments.Pair([price.Amount, price.Currency], Parameters()))
            .IsEquivalentTo(
                [
                    new TestArgument(price.Amount, nameof(price), IsIgnored: true),
                    new TestArgument(price.Currency, nameof(price), IsIgnored: true),
                ],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task Leaves_arguments_without_a_parameter_unnamed()
    {
        await Assert.That(MethodArguments.Pair([1], [])).IsEquivalentTo([new TestArgument(1)]);
        await Assert.That(MethodArguments.Pair([], [])).IsEmpty();
    }

    public static IEnumerable<(decimal, string)> Prices()
    {
        yield return (9.99m, "EUR");
    }
}
