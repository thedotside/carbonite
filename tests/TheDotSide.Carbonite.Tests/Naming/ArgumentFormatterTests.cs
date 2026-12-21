using System.Globalization;
using TheDotSide.Carbonite.Extensibility;
using TheDotSide.Carbonite.Naming;
using TUnit.Assertions.Enums;

namespace TheDotSide.Carbonite.Tests.Naming;

public class ArgumentFormatterTests
{
    public enum Access
    {
        Read,
    }

    private static string? Format(
        IReadOnlyList<object?> classArguments,
        IReadOnlyList<object?> methodArguments
    ) =>
        ArgumentFormatter.FormatCase(
            classArguments,
            [.. methodArguments.Select(value => new TestArgument(value))],
            new SnapshotOptions()
        );

    [Test]
    public async Task Returns_null_without_arguments()
    {
        await Assert.That(Format([], [])).IsNull();
    }

    [Test]
    public async Task Formats_simple_arguments_in_order()
    {
        await Assert.That(Format([], [1, "a b", null, Access.Read])).IsEqualTo("1_a_b_null_Read");
        await Assert
            .That(Format([], [1.5, new DateOnly(2026, 11, 18), true]))
            .IsEqualTo("1.5_2026-11-18_true");
        await Assert.That(Format([], [""])).IsEqualTo("empty");
    }

    [Test]
    public async Task Formats_collections_records_and_other_objects_as_their_content()
    {
        await Assert.That(Format([], [new[] { 1, 2, 3 }])).IsEqualTo("1_2_3");
        await Assert.That(Format([], [new Point(1, 2)])).IsEqualTo("X_1_Y_2");
        await Assert.That(Format([], [new object()])).IsEqualTo("empty");
    }

    [Test]
    public async Task Formats_objects_the_same_way_in_every_culture()
    {
        var price = new Price(
            9.99m,
            new DateOnly(2026, 11, 18),
            new DateTime(2026, 11, 18, 8, 30, 0, DateTimeKind.Utc)
        );
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var invariant = ArgumentFormatter.FormatCase(
            [],
            [new TestArgument(price)],
            new SnapshotOptions().DontScrubDates()
        );

        foreach (var culture in new[] { "fr-FR", "tr-TR", "ar-SA" })
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            await Assert
                .That(
                    ArgumentFormatter.FormatCase(
                        [],
                        [new TestArgument(price)],
                        new SnapshotOptions().DontScrubDates()
                    )
                )
                .IsEqualTo(invariant);
        }

        await Assert
            .That(invariant)
            .IsEqualTo("Amount_9.99_Day_2026-11-18_At_2026-11-18T08_30_00Z");
    }

    [Test]
    public async Task Replaces_unpredictable_values_like_the_snapshot_does()
    {
        await Assert
            .That(Format([], [new Order(Guid.NewGuid(), DateTime.Now), Guid.NewGuid()]))
            .IsEqualTo("Id_Guid_1_At_DateTime_1_Guid_2");
    }

    [Test]
    public async Task Different_arguments_can_share_a_name_and_are_caught_as_conflicts()
    {
        // The engine reports two different values checked against one snapshot.
        await Assert.That(Format([], ["a b"])).IsEqualTo(Format([], ["a_b"]));
    }

    [Test]
    public async Task Keeps_simple_class_arguments_and_skips_fixtures_and_tokens()
    {
        await Assert
            .That(Format(["fr-FR", new Fixture()], [CancellationToken.None, 2]))
            .IsEqualTo("fr-FR_2");
        await Assert.That(Format([new Fixture()], [])).IsNull();
    }

    [Test]
    public async Task Leaves_out_the_parameters_ignored_by_name()
    {
        TestArgument[] arguments = [new("FR", "country"), new(3, "attempts"), new(true, "cached")];

        await Assert
            .That(FormatCase(arguments, options => options.IgnoreParameters("attempts")))
            .IsEqualTo("FR_true");
        await Assert
            .That(FormatCase(arguments, options => options.IgnoreParameters("cached", "attempts")))
            .IsEqualTo("FR");
        await Assert
            .That(
                FormatCase(
                    arguments,
                    options => options.IgnoreParameters("cached").IgnoreParameters("country")
                )
            )
            .IsEqualTo("3");
    }

    [Test]
    public async Task Leaves_out_every_parameter_without_a_name()
    {
        TestArgument[] arguments = [new("FR", "country"), new(3)];

        await Assert.That(FormatCase(arguments, options => options.IgnoreParameters())).IsNull();
        // Class arguments are not parameters of the test method: they still name the case.
        await Assert
            .That(
                ArgumentFormatter.FormatCase(
                    ["fr-FR"],
                    arguments,
                    new SnapshotOptions().IgnoreParameters()
                )
            )
            .IsEqualTo("fr-FR");
    }

    [Test]
    public async Task Skips_an_ignored_name_that_matches_no_parameter()
    {
        TestArgument[] arguments = [new("FR", "country"), new(3, "attempts"), new(4)];

        await Assert
            .That(FormatCase(arguments, options => options.IgnoreParameters("Attempts", "missing")))
            .IsEqualTo("FR_3_4");
    }

    [Test]
    public async Task Leaves_out_the_parameters_marked_by_the_attribute()
    {
        TestArgument[] arguments = [new("FR", "country"), new(3, "attempts", IsIgnored: true)];

        await Assert.That(FormatCase(arguments, options => options)).IsEqualTo("FR");
        await Assert
            .That(FormatCase(arguments, options => options.IgnoreParameters("country")))
            .IsNull();
    }

    [Test]
    public async Task Numbers_placeholders_without_the_ignored_parameters()
    {
        TestArgument[] arguments = [new(Guid.NewGuid(), "id"), new(Guid.NewGuid(), "order")];

        await Assert
            .That(FormatCase(arguments, options => options.IgnoreParameters("id")))
            .IsEqualTo("Guid_1");
    }

    [Test]
    public async Task Lists_the_ignored_parameters_that_would_have_named_the_case()
    {
        TestArgument[] arguments =
        [
            new("FR", "country"),
            new(3, "attempts", IsIgnored: true),
            new(1, "values"),
            new(2, "values"),
            new(CancellationToken.None, "token"),
            new(5),
        ];

        await Assert
            .That(
                ArgumentFormatter.IgnoredParameters(
                    arguments,
                    new SnapshotOptions().IgnoreParameters()
                )
            )
            .IsEquivalentTo(["country", "attempts", "values"], CollectionOrdering.Matching);
        await Assert
            .That(ArgumentFormatter.IgnoredParameters(arguments, new SnapshotOptions()))
            .IsEquivalentTo(["attempts"]);
    }

    private static string? FormatCase(
        IReadOnlyList<TestArgument> arguments,
        Func<SnapshotOptions, SnapshotOptions> configure
    ) => ArgumentFormatter.FormatCase([], arguments, configure(new SnapshotOptions()));

    public sealed record Point(int X, int Y);

    public sealed record Price(decimal Amount, DateOnly Day, DateTime At);

    public sealed record Order(Guid Id, DateTime At);

    public sealed class Fixture
    {
        public string Connection { get; } = "Server=local";
    }
}
