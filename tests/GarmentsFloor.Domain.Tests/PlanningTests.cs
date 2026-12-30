using GarmentsFloor.Domain.Machines;
using GarmentsFloor.Domain.Orders;
using GarmentsFloor.Domain.Planning;
using GarmentsFloor.Domain.Sewing;
using Xunit;

namespace GarmentsFloor.Domain.Tests;

public class PlanningTests
{
    // 1 January 2027 is a Friday, the weekly holiday.
    private static readonly DateOnly Saturday = new(2027, 1, 2);
    private static readonly FactoryCalendar Calendar = new(DayOfWeek.Friday, new HashSet<DateOnly>());
    private static readonly LearnedCurve Steady = new(new(1, 1), 0.5);

    [Fact]
    public void A_curve_starts_low_and_never_passes_full_speed()
    {
        var curve = new LearningCurve(0.5, 3);
        Assert.Equal(0.5, curve.At(1));
        for (var day = 1; day < 30; day++) Assert.True(curve.At(day + 1) > curve.At(day) && curve.At(day) < 1);
    }

    [Fact]
    public void A_line_s_curve_is_found_again_from_its_own_figures()
    {
        var real = new LearningCurve(0.45, 2.5);
        var fit = LearnedCurve.Fit([.. Enumerable.Range(1, 9).Select(d => 0.64 * real.At(d))])!;
        Assert.True(Math.Abs(fit.Level - 0.64) < 0.005);
        Assert.True(Math.Abs(fit.Curve.Start - 0.45) < 0.03);
        Assert.Null(LearnedCurve.Fit([0.4, 0.5]));
    }

    [Fact]
    public void Jobs_follow_each_other_and_skip_the_weekly_holiday()
    {
        // 10 people x 480 minutes at 50% on 10 minutes a piece: 240 pieces a day.
        var plan = LineScheduler.Run([new(1, 1_500, 10, 0, Steady), new(2, 240, 10, 0, Steady)], 10, 480, Saturday, Calendar);
        Assert.Equal([240, 240, 240, 240, 240, 240, 60], plan[0].Daily);
        Assert.Equal(new DateOnly(2027, 1, 9), plan[0].End);
        Assert.Equal(new DateOnly(2027, 1, 10), plan[1].Start);
    }

    [Fact]
    public void A_new_style_takes_longer_than_a_practised_one()
    {
        var learning = new LearnedCurve(LearningCurve.Usual, 0.5);
        var fresh = LineScheduler.Run([new(1, 2_000, 10, 0, learning)], 10, 480, Saturday, Calendar)[0];
        var practised = LineScheduler.Run([new(1, 2_000, 10, 20, learning)], 10, 480, Saturday, Calendar)[0];
        Assert.True(fresh.End > practised.End);
        Assert.Equal(2_000, fresh.Daily.Sum());
    }

    [Fact]
    public void An_order_that_is_only_partly_planned_has_no_ready_date()
    {
        Assert.Null(LineScheduler.Outcome(Saturday, false, Saturday.AddDays(20), Calendar).ReadyOn);
        // Two finishing days after Wednesday: Thursday and, past the holiday, Saturday.
        var plan = LineScheduler.Outcome(new(2027, 1, 6), true, new(2027, 1, 9), Calendar);
        Assert.Equal(new DateOnly(2027, 1, 9), plan.ReadyOn!.Value);
        Assert.Equal(ShipmentRisk.Tight, plan.Risk!.Value);
    }
}

public class RebalancerTests
{
    private static readonly Operation[] Steps = [new(10, "Shoulder", "overlock", 1), new(20, "Collar", "lockstitch", 2), new(30, "Side", "overlock", 1)];
    private static Sewer Person(int id, double speed, params string[] machines) => new(id, speed, machines.ToHashSet());

    [Fact]
    public void Someone_who_can_help_is_moved_to_the_slowest_step()
    {
        Sewer[] people = [Person(1, 1, "overlock", "lockstitch"), Person(2, 1, "overlock"), Person(3, 1, "lockstitch"), Person(4, 1, "overlock")];
        var plan = Rebalancer.Suggest(Steps, people, new Dictionary<int, int> { [1] = 10, [2] = 10, [3] = 20, [4] = 30 });
        Assert.Equal(30.0, plan.Before);
        Assert.Equal(60.0, plan.After);
        Assert.Equal([new Move(1, 10, 20)], plan.Moves);
    }

    [Fact]
    public void A_gain_too_small_to_notice_moves_nobody()
    {
        Sewer[] people = [Person(1, 1.00, "overlock", "lockstitch"), Person(2, 1.02, "overlock", "lockstitch"), Person(3, 1, "overlock")];
        Assert.Equal(0, Rebalancer.Suggest(Steps, people, new Dictionary<int, int> { [1] = 20, [2] = 10, [3] = 30 }).Moves.Count);
    }

    [Fact]
    public void Nobody_is_sent_to_a_machine_they_cannot_use()
    {
        Sewer[] people = [Person(1, 1, "overlock"), Person(2, 1, "overlock"), Person(3, 1, "lockstitch"), Person(4, 1, "overlock")];
        Assert.Equal(0, Rebalancer.Suggest(Steps, people, new Dictionary<int, int> { [1] = 10, [2] = 10, [3] = 20, [4] = 30 }).Moves.Count);
    }

    [Fact]
    public void A_fast_person_swaps_with_a_slow_one_and_the_limit_on_moves_holds()
    {
        Sewer[] people = [Person(1, 1.2, "overlock", "lockstitch"), Person(2, 0.6, "overlock", "lockstitch"), Person(3, 1, "overlock")];
        var seats = new Dictionary<int, int> { [1] = 10, [2] = 20, [3] = 30 };
        Assert.Equal(2, Rebalancer.Suggest(Steps, people, seats).Moves.Count);
        Assert.Equal(0, Rebalancer.Suggest(Steps, people, seats, maxMoves: 1).Moves.Count);
    }
}

public class MachineTests
{
    private static readonly DateOnly Today = new(2027, 1, 31);

    [Theory]
    [InlineData(10, 0, MachineState.Good)]
    [InlineData(28, 0, MachineState.DueSoon)]
    [InlineData(30, 0, MachineState.Overdue)]
    [InlineData(10, 2, MachineState.Good)]
    [InlineData(10, 3, MachineState.Failing)]
    public void A_machine_is_due_by_the_calendar_or_by_its_breakdowns(int daysSinceService, int breakdowns, MachineState expected)
    {
        var health = MachineHealth.Assess(30, Today.AddDays(-daysSinceService), Enumerable.Range(0, breakdowns).Select(i => new Breakdown(Today.AddDays(-i), 12)), Today);
        Assert.Equal(expected, health.State);
        if (expected == MachineState.Failing) Assert.Equal(Today, health.ServiceOn);
        Assert.Equal(12 * breakdowns, health.LostMinutes);
    }

    [Fact]
    public void Breakdowns_before_the_last_service_no_longer_count_against_it() =>
        Assert.Equal(MachineState.Good, MachineHealth.Assess(60, Today.AddDays(-1), [new(Today.AddDays(-5), 9), new(Today.AddDays(-6), 9), new(Today.AddDays(-7), 9)], Today).State);
}
