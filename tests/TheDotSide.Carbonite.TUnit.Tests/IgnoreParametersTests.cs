using System.Globalization;

namespace TheDotSide.Carbonite.TUnit.Tests;

/// <summary>
/// Cases that share a snapshot because an argument does not change the value. CI never creates a
/// snapshot, so the committed files of __snapshots__ are the names that each test must get.
/// </summary>
public class IgnoreParametersTests
{
    private static int _attempts;

    [Test]
    [Arguments("FR", 3)]
    [Arguments("FR", 5)]
    [Arguments("DE", 3)]
    public void By_name(string country, int attempts)
    {
        _ = attempts;
        Snapshot.Match(new { country }, options => options.IgnoreParameters("attempts"));
    }

    [Test]
    [Arguments("2026-11-27")]
    [Arguments("27/11/2026")]
    [Arguments("27 Nov 2026")]
    public async Task Every_parameter(string text)
    {
        var date = DateOnly.ParseExact(
            text,
            ["yyyy-MM-dd", "dd/MM/yyyy", "dd MMM yyyy"],
            CultureInfo.InvariantCulture
        );

        await Assert.That(date).MatchesSnapshot(options => options.IgnoreParameters());
    }

    [Test]
    [Arguments("FR", 3)]
    [Arguments("FR", 5)]
    [Arguments("DE", 3)]
    public async Task By_attribute(string country, [IgnoreParameters] int attempts)
    {
        _ = attempts;
        await Assert.That(new { country }).MatchesSnapshot();
    }

    // SnapshotSetup ignores the parameter "ignoredByDefault" in every test.
    [Test]
    [Arguments("FR", 3, true)]
    [Arguments("FR", 5, false)]
    public void By_default_and_by_name(string country, int ignoredByDefault, bool cached)
    {
        _ = ignoredByDefault;
        _ = cached;
        Snapshot.Match(new { country }, options => options.IgnoreParameters("cached"));
    }

    [Test]
    [Arguments("FR", 3)]
    public void An_unknown_name_changes_nothing(string country, int attempts)
    {
        Snapshot.Match(
            new { country, attempts },
            options => options.IgnoreParameters("Attempts", "missing")
        );
    }

    [Test]
    [Timeout(30_000)]
    [Arguments("FR", 3)]
    [Arguments("FR", 5)]
    public void With_a_cancellation_token(
        string country,
        [IgnoreParameters] int attempts,
        CancellationToken token
    )
    {
        _ = attempts;
        token.ThrowIfCancellationRequested();
        Snapshot.Match(new { country });
    }

    [Test]
    [Arguments("FR", 1, 2)]
    [Arguments("FR", 3)]
    [Arguments("FR")]
    public void A_params_array_is_one_parameter(
        string country,
        [IgnoreParameters] params int[] attempts
    )
    {
        _ = attempts;
        Snapshot.Match(new { country });
    }

    [Test]
    [ClassDataSource<Catalog>(Shared = SharedType.PerTestSession)]
    public void A_fixture_given_to_the_test([IgnoreParameters] Catalog catalog)
    {
        Snapshot.Match(catalog.Items);
    }

    [Test]
    [Retry(2)]
    [Arguments("FR", 3)]
    public void A_retried_case_counts_from_one_again(
        string country,
        [IgnoreParameters] int attempts
    )
    {
        _ = attempts;
        Snapshot.Match(new { country, Step = 1 });
        Snapshot.Match(new { country, Step = 2 });
        if (Interlocked.Increment(ref _attempts) == 1)
        {
            throw new InvalidOperationException("The first attempt fails on purpose.");
        }
    }

    [Test]
    [Repeat(2)]
    [Arguments("FR", 3)]
    [Arguments("FR", 5)]
    public void A_repeated_case(string country, [IgnoreParameters] int attempts)
    {
        _ = attempts;
        Snapshot.Match(new { country });
    }

    [Test]
    [Arguments("FR", 3)]
    [Arguments("FR", 5)]
    public async Task Inside_assert_multiple(string country, int attempts)
    {
        using (Assert.Multiple())
        {
            await Assert
                .That(new { country })
                .MatchesSnapshot(options => options.IgnoreParameters("attempts"));
            await Assert.That(attempts).IsGreaterThan(0);
        }
    }

    [Test]
    [Arguments("FR", 3)]
    [Arguments("FR", 5)]
    public void From_a_helper_method(string country, [IgnoreParameters] int attempts)
    {
        _ = attempts;
        CheckFromHelper(new { country });
    }

    private static void CheckFromHelper(object value) => Snapshot.Match(value);
}
