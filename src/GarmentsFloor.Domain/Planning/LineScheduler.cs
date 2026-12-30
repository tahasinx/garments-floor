using GarmentsFloor.Domain.Orders;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Domain.Planning;

/// <summary>Pieces of one order given to one line. DaysOnStyle is how many days the line has already practised.</summary>
public sealed record Job(int OrderId, int PiecesLeft, decimal Smv, int DaysOnStyle, LearnedCurve Speed);
public sealed record ScheduledJob(int OrderId, DateOnly Start, DateOnly End, IReadOnlyList<int> Daily);
public sealed record OrderPlan(DateOnly? ReadyOn, ShipmentRisk? Risk);

public static class LineScheduler
{
    private const int TwoYears = 730;

    /// <summary>
    /// Works through a line's queue day by day. A new style starts on a new day, because machines are moved
    /// after the shift, and it starts slowly, because hands have to learn it.
    /// </summary>
    public static IReadOnlyList<ScheduledJob> Run(IReadOnlyList<Job> queue, int operators, int minutesPerDay, DateOnly from, FactoryCalendar calendar)
    {
        if (operators < 1) throw new RuleException("plan.noOperators");
        var result = new List<ScheduledJob>();
        var day = from;
        foreach (var job in queue)
        {
            if (job.Smv <= 0) throw new RuleException("line.smv");
            if (job.PiecesLeft <= 0) continue;
            var daily = new List<int>();
            var left = job.PiecesLeft;
            DateOnly? start = null;
            var end = day;
            for (var guard = 0; left > 0; day = day.AddDays(1), guard++)
            {
                if (guard > TwoYears) throw new RuleException("plan.tooLong");
                if (!calendar.IsWorkday(day)) continue;
                var share = job.Speed.Level * job.Speed.Curve.At(job.DaysOnStyle + daily.Count + 1);
                var made = Math.Clamp((int)(operators * minutesPerDay * share / (double)job.Smv), 1, left);
                start ??= day;
                end = day;
                daily.Add(made);
                left -= made;
            }
            result.Add(new(job.OrderId, start!.Value, end, daily));
        }
        return result;
    }

    /// <summary>An order is ready when its last line is done and the pieces have been ironed and packed.</summary>
    public static OrderPlan Outcome(DateOnly? sewnBy, bool everythingPlanned, DateOnly shipOn, FactoryCalendar calendar, int finishingDays = 2, int bufferDays = 2)
    {
        if (sewnBy is not { } ready || !everythingPlanned) return new(null, null);
        for (var left = finishingDays; left > 0;)
        {
            ready = ready.AddDays(1);
            if (calendar.IsWorkday(ready)) left--;
        }
        return new(ready, ready > shipOn ? ShipmentRisk.Late : ready.AddDays(bufferDays) > shipOn ? ShipmentRisk.Tight : ShipmentRisk.OnTime);
    }
}
