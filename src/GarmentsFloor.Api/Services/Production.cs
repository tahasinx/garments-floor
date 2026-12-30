using GarmentsFloor.Api.Data;
using GarmentsFloor.Domain.Orders;
using GarmentsFloor.Domain.Planning;
using GarmentsFloor.Domain.Sewing;

namespace GarmentsFloor.Api.Services;

public sealed record Finished(int LineId, int OrderId, DateOnly Day, int Good);

/// <summary>Figures that several pages need, worked out from the scans in one place.</summary>
public static class Production
{
    /// <summary>Good pieces that left the last step, by line, order and day.</summary>
    public static IReadOnlyList<Finished> Daily(FloorData d)
    {
        var last = d.Orders.ToDictionary(o => o.Id, o => d.StyleOf(o).LastSequence);
        var sums = new Dictionary<(int, int, DateOnly), int>();
        foreach (var scan in d.Scans)
        {
            var bundle = d.Bundles[scan.BundleCode];
            if (scan.Sequence != last[bundle.OrderId]) continue;
            var key = (bundle.LineId!.Value, bundle.OrderId, scan.At.Day());
            sums[key] = sums.GetValueOrDefault(key) + scan.Good;
        }
        return [.. sums.Select(s => new Finished(s.Key.Item1, s.Key.Item2, s.Key.Item3, s.Value))];
    }

    public sealed record LearningDay(int Day, double Efficiency);

    /// <summary>How the line did on each finished day it sewed this order. Today is left out, because it is not over.</summary>
    public static IReadOnlyList<LearningDay> History(FloorData d, IReadOnlyList<Finished> daily, int lineId, int orderId, DateOnly today)
    {
        var smv = d.StyleOf(d.Order(orderId)).Smv;
        var crew = d.Operators.Where(o => o.LineId == lineId).Select(o => o.Id).ToList();
        return [.. daily.Where(f => f.LineId == lineId && f.OrderId == orderId && f.Day < today).OrderBy(f => f.Day).Select((f, i) =>
        {
            var present = crew.Count(id => d.Attendance.Contains((id, f.Day)));
            return new LearningDay(i + 1, (double)LineEfficiency.Overall(f.Good, smv, present, d.Shift.Minutes));
        })];
    }

    /// <summary>
    /// The speed to plan with. A line that has sewn the order for a few days is judged by what it did; for a new
    /// style it is expected to reach the level it reached before, learning as fast as it learned the last one.
    /// </summary>
    public static LearnedCurve Speed(FloorData d, IReadOnlyList<Finished> daily, Line line, int orderId, DateOnly today)
    {
        LearnedCurve? Fit(int order) => LearnedCurve.Fit([.. History(d, daily, line.Id, order, today).Select(h => h.Efficiency)]);
        var known = Fit(orderId);
        if (known is null && line.OrderId is { } current && current != orderId) known = Fit(current);
        return known ?? new(LearningCurve.Usual, (double)line.TargetEfficiency);
    }
}

public sealed record PlannedJob(int LineId, int OrderId, int Pieces, int Left, DateOnly? Start, DateOnly? End, IReadOnlyList<int> Daily);
public sealed record FloorPlan(IReadOnlyList<PlannedJob> Jobs, IReadOnlyDictionary<int, OrderPlan> Orders);
public sealed record JobInput(int OrderId, int Pieces);
public sealed record QueueInput(int LineId, IReadOnlyList<JobInput> Jobs);

public static class Planner
{
    public static IReadOnlyList<QueueInput> Queues(FloorData d) =>
        [.. d.Lines.Select(l => new QueueInput(l.Id, [.. d.Jobs.Where(j => j.LineId == l.Id).OrderBy(j => j.Position).Select(j => new JobInput(j.OrderId, j.Pieces))]))];

    public static FloorPlan Build(FloorData d, IReadOnlyList<QueueInput> queues, DateOnly today)
    {
        var daily = Production.Daily(d);
        var handled = daily.GroupBy(f => (f.LineId, f.OrderId)).ToDictionary(g => g.Key, g => (Pieces: g.Sum(f => f.Good), Days: g.Count(f => f.Day < today)));
        var sewnToday = daily.Where(f => f.Day == today).GroupBy(f => (f.LineId, f.OrderId)).ToDictionary(g => g.Key, g => g.Sum(f => f.Good));
        var jobs = new List<PlannedJob>();
        foreach (var queue in queues)
        {
            var line = d.Line(queue.LineId);
            var people = d.Crew(line.Id).Count();
            // Counted from this morning, so that today's output is planned once and not taken off twice.
            var input = queue.Jobs.Select(j =>
            {
                var done = handled.GetValueOrDefault((line.Id, j.OrderId));
                return new Job(j.OrderId, j.Pieces - done.Pieces + sewnToday.GetValueOrDefault((line.Id, j.OrderId)), d.StyleOf(d.Order(j.OrderId)).Smv, done.Days, Production.Speed(d, daily, line, j.OrderId, today));
            }).ToList();
            var dates = people == 0 ? [] : LineScheduler.Run(input, people, d.Shift.Minutes, today, d.Calendar);
            jobs.AddRange(queue.Jobs.Select(j =>
            {
                var at = dates.FirstOrDefault(s => s.OrderId == j.OrderId);
                return new PlannedJob(line.Id, j.OrderId, j.Pieces, Math.Max(0, j.Pieces - handled.GetValueOrDefault((line.Id, j.OrderId)).Pieces), at?.Start, at?.End, at?.Daily ?? []);
            }));
        }
        var orders = d.Orders.ToDictionary(o => o.Id, o =>
        {
            var mine = jobs.Where(j => j.OrderId == o.Id).ToList();
            var everything = mine.Sum(j => j.Pieces) >= o.Pieces && mine.All(j => j.Left == 0 || j.End is not null);
            return LineScheduler.Outcome(mine.Count == 0 ? null : mine.Max(j => j.End) ?? today, everything, o.ShipOn, d.Calendar);
        });
        return new(jobs, orders);
    }
}
