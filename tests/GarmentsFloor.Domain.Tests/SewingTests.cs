using GarmentsFloor.Domain;
using GarmentsFloor.Domain.Sewing;
using Xunit;

namespace GarmentsFloor.Tests;

public sealed class SewingTests
{
    private static readonly Operation[] Shirt =
    [
        new(10, "Shoulder join", "Overlock", 0.5m), new(20, "Neck join", "Overlock", 0.6m), new(30, "Neck top stitch", "Flatlock", 0.9m),
        new(40, "Sleeve join", "Overlock", 1.0m), new(50, "Side seam", "Overlock", 1.4m), new(60, "Bottom hem", "Flatlock", 0.6m),
    ];

    [Fact]
    public void Spare_operators_go_to_the_slowest_step()
    {
        var plan = LineBalancer.Balance(Shirt, 10);
        Assert.Equal(10, plan.Operators);
        Assert.Equal(new[] { 1, 1, 2, 2, 3, 1 }, plan.Stations.Select(s => s.Operators));
        Assert.Equal("Neck join", plan.Bottleneck.Operations[0].Name);
        Assert.Equal(100m, plan.PiecesPerHour);
    }

    [Fact]
    public void No_other_seating_is_faster()
    {
        // Compare with every possible way to seat the same people.
        for (var operators = 6; operators <= 13; operators++)
        {
            var best = Seatings(Shirt.Length, operators).Min(seats => seats.Select((n, i) => Shirt[i].Smv / n).Max());
            Assert.Equal(best, LineBalancer.Balance(Shirt, operators).Bottleneck.Cycle);
        }
    }

    private static IEnumerable<int[]> Seatings(int steps, int people) => steps == 1 ? [[people]]
        : Enumerable.Range(1, people - steps + 1).SelectMany(n => Seatings(steps - 1, people - n).Select(rest => new[] { n }.Concat(rest).ToArray()));

    [Fact]
    public void A_short_line_joins_neighbouring_steps_on_one_machine()
    {
        var plan = LineBalancer.Balance(Shirt, 4);
        Assert.Equal(new[] { 2, 1, 2, 1 }, plan.Stations.Select(s => s.Operations.Count));
        Assert.Equal("line.tooFewOperators", Assert.Throws<RuleException>(() => LineBalancer.Balance(Shirt, 3)).Code);
    }

    [Fact]
    public void A_bundle_cannot_be_scanned_twice_or_ahead_of_the_step_before()
    {
        var route = new BundleRoute(20, [30, 10, 20]);
        var now = DateTimeOffset.UnixEpoch;
        Assert.Equal("scan.tooMany", Assert.Throws<RuleException>(() => route.Record(20, 1, 1, 0, now)).Code);
        route.Record(10, 1, 19, 1, now);
        Assert.Equal("scan.tooMany", Assert.Throws<RuleException>(() => route.Record(10, 1, 20, 0, now)).Code);
        route.Record(20, 2, 12, 0, now);
        Assert.Equal(7, route.WaitingAt(20));
        route.Record(20, 3, 7, 0, now);
        route.Record(30, 4, 19, 0, now);
        Assert.True(route.IsComplete);
        Assert.Equal(19, route.Finished);
    }

    [Fact]
    public void Efficiency_counts_standard_minutes_against_attended_minutes()
    {
        Assert.Equal(0.5m, LineEfficiency.Overall(600, 5m, 10, 600));
        Assert.Equal(0.625m, LineEfficiency.WithoutStoppages(600, 5m, 10, 600, 120));
        Assert.Equal(0m, LineEfficiency.WithoutStoppages(600, 5m, 10, 600, 900));
        Assert.Equal(83, LineEfficiency.TargetSoFar(5m, 10, 0.7m, 60 - 0.5m));
    }
}
